# Run after the portable LearningExchange Release suite. All weights and token sequences are generated here.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Python, [switch]$CheckPanel)

$ErrorActionPreference = 'Stop'
$suite = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../LearningExchange/bin/Release/net10.0/LearningExchange.dll')).Path
$app = Join-Path $PSScriptRoot '../../src/LocalGPT/bin/Release/net10.0'
$panel = Join-Path $PSScriptRoot '../GraftMlx/bin/Release/net10.0/GraftMlx.dll'
if ($CheckPanel) {
    foreach ($worker in @('localgpt_text_trial.py', 'localgpt_peft_trial.py')) {
        $script = Join-Path $PSScriptRoot "../../src/LocalGPT/Runtime/Python/$worker"
        if ((Get-FileHash $script).Hash -ne (Get-FileHash (Join-Path $app "Runtime/Python/$worker")).Hash) {
            throw 'Rebuild LocalGPT before checking the packaged worker.'
        }
    }
    $panelAssembly = Join-Path (Split-Path -Parent $panel) 'LocalGPT.dll'
    if ((Get-FileHash (Join-Path $app 'LocalGPT.dll')).Hash -ne (Get-FileHash $panelAssembly).Hash) {
        throw 'Rebuild the panel test against the current Release application.'
    }
}
@'
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import uuid

os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1",
                  HF_HUB_DISABLE_PROGRESS_BARS="1", TOKENIZERS_PARALLELISM="false")
import peft
import torch
from safetensors.torch import load_file
from transformers import Qwen2Config, Qwen2ForCausalLM, Qwen2Tokenizer

if not __debug__:
    raise RuntimeError("Run the verification with assertions enabled.")
torch.set_num_threads(1)
torch.use_deterministic_algorithms(True)
FILES = ["adapter_config.json", "adapter_model.safetensors"]
TARGETS = {"q_proj", "k_proj", "v_proj", "o_proj", "gate_proj", "up_proj", "down_proj"}
# A deliberately conflicting pair of constant-label tasks. Probe tokens do not occur in the training rows.
TRAIN = list(range(5, 11))
PROBE = [11, 12, 15]
INPUT = torch.tensor([[prefix, token, 4] for prefix in (2, 3) for token in PROBE])
ANSWERS = torch.tensor([13] * len(PROBE) + [14] * len(PROBE))


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def inventory(folder):
    assert not folder.is_symlink()
    result = []
    for path in sorted(folder.iterdir()):
        assert not path.is_symlink() and path.is_file() and 0 < path.stat().st_size <= 65536
        data = path.read_bytes()
        result.append(dict(name=path.name, bytes=len(data), sha256=sha(data)))
    return result


def base_model(path):
    return Qwen2ForCausalLM.from_pretrained(str(path), local_files_only=True, use_safetensors=True).eval()


@torch.no_grad()
def logits(model):
    values = model.eval()(input_ids=INPUT, use_cache=False).logits[:, -1, :].clone()
    assert values.shape == (6, 16) and torch.isfinite(values).all()
    return values


def train_and_exchange(root, seed, prefix, answer, rank, alpha):
    case = root / uuid.uuid4().hex
    source = case / "original"
    shutil.copytree(root / "base", case / "base")
    torch.manual_seed(seed)
    spec = peft.LoraConfig(r=rank, lora_alpha=alpha, lora_dropout=0, bias="none", task_type="CAUSAL_LM",
                           target_modules="all-linear")
    model = peft.get_peft_model(base_model(case / "base"), spec)
    model.train()
    optimizer = torch.optim.AdamW([p for p in model.parameters() if p.requires_grad], lr=0.01)
    tokens = torch.tensor([[prefix, n, 4, answer] for n in TRAIN])
    labels = tokens.clone()
    labels[:, :-1] = -100
    for _ in range(12):
        optimizer.zero_grad(set_to_none=True)
        loss = model(input_ids=tokens, labels=labels, use_cache=False).loss
        assert torch.isfinite(loss)
        loss.backward()
        optimizer.step()
    expected = logits(model)
    model.save_pretrained(source, safe_serialization=True)
    subprocess.run(["dotnet", sys.argv[1], "--synthetic-peft", str(case)], timeout=60, check=True)
    received, = (case / "recipient/LearningExchange/library").iterdir()
    base = case / "recipient/base"
    assert inventory(root / "base") == inventory(base)
    assert sorted(p.name for p in received.iterdir()) == FILES + ["manifest.json"]
    manifest = (received / "manifest.json").read_bytes()
    receipt = json.loads(manifest)
    assert sha(manifest) == received.name and receipt["schema"] == 2 and receipt["source"]["format"] == "peft"
    assert receipt["model"] == "test/seeded-qwen2" and receipt["revision"] == "a" * 40
    assert receipt["checkpoint"] == sha(json.dumps(inventory(base), separators=(",", ":")).encode())
    assert receipt["files"] == [x for x in inventory(received) if x["name"] in FILES]
    assert all(str(root).encode() not in p.read_bytes() for p in received.iterdir())
    assert (source / FILES[1]).read_bytes() == (received / FILES[1]).read_bytes()
    config = json.loads((received / FILES[0]).read_bytes())
    assert config["r"] == rank and config["lora_alpha"] == alpha and config["inference_mode"]
    assert {name.split(".")[-1] for name in config["target_modules"]} == TARGETS
    return base, received, expected


@torch.no_grad()
def dense_reference(base, selection):
    # Apply each B @ A independently in float64. No PEFT loader, concatenation or merge API in this oracle.
    model = base_model(base)
    params = dict(model.named_parameters())
    deltas = {}
    for folder in selection:
        config = json.loads((folder / FILES[0]).read_bytes())
        weights = load_file(folder / FILES[1], device="cpu")
        assert len(weights) == 2 * len(TARGETS)
        for key in [n for n in params if n.endswith(".weight") and n.split(".")[-2] in TARGETS]:
            prefix = "base_model.model." + key.removesuffix(".weight")
            a = weights.pop(prefix + ".lora_A.weight").double()
            b = weights.pop(prefix + ".lora_B.weight").double()
            assert a.shape[0] == b.shape[1] == config["r"]
            delta = (b @ a) * (config["lora_alpha"] / config["r"])
            assert delta.shape == params[key].shape and torch.isfinite(delta).all()
            deltas[key] = deltas.get(key, 0) + delta
        assert not weights
    assert len(deltas) == len(TARGETS)
    for name, delta in deltas.items():
        params[name].copy_(params[name].double() + delta)
    return logits(model)


@torch.no_grad()
def answer(model, tokenizer):
    # Independent reference, recomputing the full prefix every step rather than using the worker cache.
    tokens = [2, 7, 8, 9, 1, 3]
    for _ in range(32):
        logits = model(input_ids=torch.tensor([tokens]), use_cache=False).logits[0, -1]
        token = logits.argmax().item()
        if token == 1:
            break
        tokens.append(token)
    return sha(tokenizer.decode(tokens[6:], skip_special_tokens=True).encode())


def check_worker(base, first, second, left, right, pair):
    script = Path(sys.argv[2]) / "Runtime/Python/localgpt_peft_trial.py"
    spec = importlib.util.spec_from_file_location("peft_trial", script)
    worker = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(worker)
    _, projections = worker.review_base(base)
    # Mutations live in a separate directory. Do not patch either recipient.
    with tempfile.TemporaryDirectory(prefix="peft-negative-") as directory:
        invalid = Path(directory) / "base"
        shutil.copytree(base, invalid)
        for file, changes, review in (
            ("config.json", {"quantization_config": {"bits": 4}}, worker.review_base),
            ("config.json", {"vocab_size": 18}, worker.review_base),
            ("tokenizer_config.json", {"tokenizer_file": "../other.json"}, worker.review_tokenizer),
            ("tokenizer_config.json", {"auto_map": {"AutoTokenizer": "other"}}, worker.review_tokenizer)
        ):
            original = json.loads((base / file).read_bytes())
            (invalid / file).write_text(json.dumps({**original, **changes}), encoding="utf-8")
            try:
                review(invalid)
            except ValueError:
                continue
            raise AssertionError("Incompatible checkpoint metadata reached generation.")

    def layer(folder):
        settings = json.loads((folder / FILES[0]).read_bytes())
        return dict(folder=str(folder), settings=settings, files=inventory(folder)[:2])
    a, b = layer(first), layer(second)
    for group, expected in (([a], left), ([b], right), ([a,b], pair), ([b,a], pair)):
        worker.review_layers(group, projections)
        # Compare live PEFT layer application to the separate native PEFT folder loader.
        torch.testing.assert_close(logits(worker.apply_adapters(base_model(base), group)), expected, rtol=0, atol=1e-6)
    for group in ([a,a], [a,dict(b, settings=dict(b["settings"], r=5))],
                  [a,dict(b, settings=dict(b["settings"], target_modules=["q_proj"]))],
                  [dict(a, settings=dict(a["settings"], lora_alpha=0))]):
        try:
            worker.review_layers(group, projections)
        except ValueError:
            continue
        raise AssertionError("Incompatible selection reached generation.")
    print("PASS packaged PEFT weights, shapes, scales, duplicates, targets, quantization and tokenizer guards.", flush=True)


def run(root):
    torch.manual_seed(123)
    config = Qwen2Config(vocab_size=16, hidden_size=16, num_attention_heads=2, num_key_value_heads=1,
                         num_hidden_layers=1, intermediate_size=32)
    config.eos_token_id = 1
    Qwen2ForCausalLM(config).save_pretrained(root / "base")
    words = "<|endoftext|> <end> U A r b g 1 2 3 4 5 6 7 8 9".split()
    tokenizer = Qwen2Tokenizer(
        vocab={word: i for i, word in enumerate(words)}, merges=[], eos_token="<end>",
        chat_template=("{% for m in messages %}{{ 'U' if m.role == 'user' else 'A' }}{{ m.content }}<end>{% endfor %}"
                       "{% if add_generation_prompt %}A{% endif %}"))
    tokenizer.save_pretrained(root / "base")
    base, first, left = train_and_exchange(root, 41, 2, 13, 2, 4)
    other, second, right = train_and_exchange(root, 73, 3, 14, 3, 3)
    assert inventory(base) == inventory(other) and first.name != second.name
    before = [inventory(path) for path in (base, other, first, second)]
    plain = logits(base_model(base))
    model = peft.PeftModel.from_pretrained(base_model(base), str(first), adapter_name="first",
        is_trainable=False, local_files_only=True)
    model.load_adapter(str(second), adapter_name="second", is_trainable=False,
                       local_files_only=True, strict_adapter_check="error")

    def select(names):
        model.base_model.set_adapter(names, inference_mode=True)
        state = model.get_model_status()
        assert state.active_adapters == names and state.enabled is True and not state.merged_adapters
        assert not any(p.requires_grad for p in model.parameters())
        return logits(model)

    assert torch.equal(left, select(["first"])) and torch.equal(right, select(["second"]))
    pair = select(["first", "second"])
    assert all(not torch.equal(x, pair) for x in [plain, left, right])
    reverse = select(["second", "first"])
    with model.disable_adapter():
        assert torch.equal(plain, logits(model))
    assert torch.equal(reverse, logits(model))
    scores = []
    errors = []
    for name, values, layers in [("base", plain, []), ("first", left, [first]), ("second", right, [second]),
                                  ("pair", pair, [first, second]), ("reverse", reverse, [second, first])]:
        if layers:
            ref = dense_reference(base, layers)
            torch.testing.assert_close(values, ref, rtol=0, atol=1e-6)
            errors.append((values - ref).abs().max().item())
        matches = (values.argmax(-1) == ANSWERS).reshape(2, len(PROBE)).sum(1).tolist()
        scores.append(f"{name}={matches[0]}/{matches[1]}")
    expected_answers = {"base": answer(base_model(base), tokenizer), "pair": answer(model, tokenizer)}
    select(["second"])
    expected_answers["second"] = answer(model, tokenizer)
    select(["first"])
    expected_answers["first"] = answer(model, tokenizer)
    model.delete_adapter("second")
    assert set(model.peft_config) == {"first"} and torch.equal(left, logits(model))
    assert torch.equal(plain, logits(model.base_model.unload()))
    # A fresh model and both recipients must reproduce the same selection after unload.
    cold = peft.PeftModel.from_pretrained(base_model(other), str(first), adapter_name="first",
                                          is_trainable=False, local_files_only=True)
    cold.load_adapter(str(second), adapter_name="second", is_trainable=False,
                      local_files_only=True, strict_adapter_check="error")
    cold.base_model.set_adapter(["first", "second"], inference_mode=True)
    assert torch.equal(pair, logits(cold))
    assert before == [inventory(path) for path in (base, other, first, second)]
    print(f"PASS PEFT {peft.__version__}, 4 x {plain.numel()} logits, maximum absolute error {max(errors):.9g}.")
    print("PASS exact disable, re-enable, removal, unload and fresh reapplication. Unchanged model and recipients.")
    print("Synthetic probe counts for tasks A/B (three each): " + ", ".join(scores))
    if sys.argv[4] == "True":
        check_worker(base, first, second, left, right, pair)
        scratch = base.parent.parent
        (scratch / "answers.json").write_text(json.dumps(expected_answers), encoding="utf-8")
        subprocess.run(["dotnet", sys.argv[3], str(scratch), sys.executable, sys.argv[2],
                        "--exchange", "--peft-pair", str(second)], check=True, timeout=300)
        assert before == [inventory(path) for path in (base, other, first, second)]


with tempfile.TemporaryDirectory(prefix="peft-pair-") as temp:
    run(Path(temp))
'@ | & $Python -I -B - $suite $app $panel $CheckPanel.IsPresent
if ($LASTEXITCODE -ne 0) { throw 'Synthetic PEFT composition verification failed.' }
