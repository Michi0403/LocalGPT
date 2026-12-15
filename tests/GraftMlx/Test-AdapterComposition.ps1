# Offline numerical reference for two generated GraftMlx recipients. No application profile is opened.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Python,
    [Parameter(Mandatory)][string]$First,
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$FirstPackage,
    [Parameter(Mandatory)][string]$Second,
    [Parameter(Mandatory)][ValidatePattern('^[0-9A-F]{64}$')][string]$SecondPackage
)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../src/LocalGPT'
$worker = Join-Path $root 'bin/Release/net10.0/Runtime/Python/localgpt_mlx_trial.py'
if ((Get-FileHash $worker).Hash -ne (Get-FileHash (Join-Path $root 'Runtime/Python/localgpt_mlx_trial.py')).Hash) {
    throw 'Build the current Release application first.'
}
@'
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import re
import sys

os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1")
import mlx.core as mx
from mlx.utils import tree_flatten
from mlx_lm.tuner.utils import linear_to_lora_layers, load_adapters
from mlx_lm.utils import load_model
import numpy as np
from transformers import Qwen2Tokenizer

if not __debug__:
    raise RuntimeError("Run the verification with assertions enabled.")
mx.set_default_device(mx.cpu)
BASE = ["chat_template.jinja", "config.json", "model.safetensors", "tokenizer.json", "tokenizer_config.json"]
FILES = ["adapter_config.json", "adapters.safetensors"]
PROMPTS = [[2, 11, 1, 3], [2, 12, 13, 1, 3], [2, 7, 8, 9, 1, 3]]


def sha(data):
    return hashlib.sha256(data).hexdigest().upper()


def read(file):
    assert file.is_file() and not file.is_symlink() and file.stat().st_size <= 65536
    return file.read_bytes()


def inventory(folder, names):
    return [dict(name=name, bytes=len(raw), sha256=sha(raw)) for name in names for raw in [read(folder / name)]]


def select(scratch, package, rank, scale):
    assert re.fullmatch("[0-9A-F]{64}", package)
    root = Path(scratch).resolve() / "recipient"
    base = root / "base"
    layer = root / "LearningExchange/library" / package
    assert layer.resolve() == layer and base.resolve() == base
    assert sorted(p.name for p in base.iterdir()) == BASE
    assert sorted(p.name for p in layer.iterdir()) == FILES + ["manifest.json"]
    manifest = read(layer / "manifest.json")
    assert sha(manifest) == package
    receipt = json.loads(manifest)
    assert receipt["schema"] == 2 and receipt["model"] == "test/seeded-qwen2" and receipt["revision"] == "a" * 40
    assert receipt["source"]["format"] == "mlx" and receipt["files"] == inventory(layer, FILES)
    assert receipt["checkpoint"] == sha(json.dumps(inventory(base, BASE), separators=(",", ":")).encode())
    assert json.loads(read(base / "config.json")) == dict(
        model_type="qwen2", hidden_size=16, num_hidden_layers=1, intermediate_size=32, num_attention_heads=2,
        num_key_value_heads=1, rms_norm_eps=1e-6, vocab_size=16, eos_token_id=1)
    assert json.loads(read(layer / FILES[0])) == dict(
        num_layers=1, fine_tune_type="lora", lora_parameters=dict(rank=rank, scale=scale, dropout=0))
    return base, layer, receipt["checkpoint"]


def fresh():
    model, _ = load_model(base, trust_remote_code=False)
    model.eval()
    return model


def scores(model):
    model.eval()
    values = np.stack([np.asarray(model(mx.array([tokens]))[0, -1]) for tokens in PROMPTS])
    assert values.shape == (3, 16) and np.isfinite(values).all()
    return values


def combined(order):
    # Concatenating the input factors horizontally and the scaled output factors vertically
    # applies independent deltas. Adding factors instead would introduce cross terms.
    model = fresh()
    linear_to_lora_layers(model, 1, dict(rank=5, scale=1, dropout=0), use_dora=False)
    shapes = {k: v.shape for k, v in tree_flatten(model.parameters()) if k.endswith((".lora_a", ".lora_b"))}
    assert len(shapes) == 14 and all(weights.keys() == shapes.keys() for weights, _ in order)
    combined_weights = {}
    for key, shape in shapes.items():
        if key.endswith(".lora_a"):
            value = mx.concatenate([weights[key] for weights, _ in order], axis=1)
        else:
            value = mx.concatenate([scale * weights[key] for weights, scale in order], axis=0)
        assert value.shape == shape and mx.all(mx.isfinite(value)).item()
        combined_weights[key] = value
    model.load_weights(list(combined_weights.items()), strict=False)
    return scores(model)


def dense_model(layers):
    # Independent reference, materialized only for the tiny synthetic model in memory.
    model = fresh()
    original = dict(tree_flatten(model.parameters()))
    updates = []
    for key in layers[0][0]:
        if not key.endswith(".lora_a"):
            continue
        target = key.removesuffix(".lora_a")
        name = target + ".weight"
        weight = np.asarray(original[name]).astype(np.float64)
        for tensors, scale in layers:
            left = np.asarray(tensors[key]).astype(np.float64)
            right = np.asarray(tensors[target + ".lora_b"]).astype(np.float64)
            weight += scale * (left @ right).T
        updates.append((name, mx.array(weight.astype(np.float32))))
    assert len(updates) == 7
    model.load_weights(updates, strict=False)
    return model


def answer(model, tokenizer):
    # Explicit fixture tokens for the panel prompt. Recompute the full prefix without a cache.
    tokens = [2, 7, 8, 9, 1, 3]
    for _ in range(32):
        logits = model(mx.array([tokens]))[0, -1]
        assert mx.all(mx.isfinite(logits)).item()
        token = mx.argmax(logits).item()
        if token == 1:
            break
        tokens.append(token)
    return tokenizer.decode(tokens[6:], skip_special_tokens=True)


first, first_id, second, second_id, worker_path = sys.argv[1:]
base, a, checkpoint = select(first, first_id, 2, 2)
_, b, second_checkpoint = select(second, second_id, 3, 1)
assert first_id != second_id and checkpoint == second_checkpoint
layers = [(mx.load(str(path / FILES[1])), scale) for path, scale in [(a, 2), (b, 1)]]
plain = scores(fresh())
single = [scores(load_adapters(fresh(), str(path))) for path in (a, b)]
both = combined(layers)
reference = scores(dense_model(layers))
comparisons = [(single[i], scores(dense_model([layers[i]]))) for i in range(2)]
comparisons += [(both, reference), (combined(layers[::-1]), reference)]
spec = importlib.util.spec_from_file_location("mlx_trial", worker_path)
worker = importlib.util.module_from_spec(spec)
spec.loader.exec_module(worker)
sources = [dict(id=path.name, folder=str(path), settings=json.loads(read(path / FILES[0])), files=inventory(path, FILES))
           for path in (a, b)]
config = json.loads(read(base / "config.json"))
for group, expected in [([sources[0]], single[0]), ([sources[1]], single[1]),
                        (sources, reference), (sources[::-1], reference)]:
    if len(group) == 2:
        worker.check_pair(base, group, config)
    model = fresh()
    worker.apply_adapters(model, group, mx)
    comparisons.append((scores(model), expected))

tokenizer = Qwen2Tokenizer.from_pretrained(str(base), local_files_only=True)
request = dict(installation="recipient-only", source=dict(basePath=str(base), checkpoint=checkpoint, layers=sources),
               prompt="123", expected=None)
review = worker.trial(request)
assert set(review) == {"signature", "count"} and review["count"] == 6
result = worker.trial(dict(request, expected=review["signature"], count=review["count"]))
assert result == dict(review, original=answer(fresh(), tokenizer),
                      firstOnly=answer(dense_model([layers[0]]), tokenizer),
                      secondOnly=answer(dense_model([layers[1]]), tokenizer),
                      withAdapter=answer(dense_model(layers), tokenizer))
print("PASS all four MLX answers matched independent full-prefix generation with dense weights.")


def refuse(group, model_config):
    try:
        worker.check_pair(base, group, model_config)
    except ValueError:
        return
    raise AssertionError("Incompatible pair accepted.")


refuse([sources[0], sources[0]], config)
refuse(sources, dict(config, quantization={"bits": 4}))
for change in [dict(rank=4), dict(scale=float("inf")), dict(keys=["self_attn.q_proj"])]:
    altered = json.loads(json.dumps(sources))
    altered[1]["settings"]["lora_parameters"].update(change)
    refuse(altered, config)
print("PASS packaged worker singles, pair and reverse, incompatible targets, shape, scale, duplicate and quantized refusal.")
worst = max(float(np.max(np.abs(actual - expected))) for actual, expected in comparisons)
assert worst < 2e-5, worst
for previous in (plain, *single):
    assert np.all(np.max(np.abs(both - previous), axis=1) > 1e-4)
unscaled = combined([(tensors, 1) for tensors, _ in layers])
assert np.max(np.abs(unscaled - reference)) > 1e-4
for path, expected in zip((a, b), single):
    np.testing.assert_array_equal(scores(load_adapters(fresh(), str(path))), expected)
np.testing.assert_array_equal(scores(fresh()), plain)
np.testing.assert_array_equal(combined(layers), both)
select(first, first_id, 2, 2)
select(second, second_id, 3, 1)
print(f"PASS two MLX ranks, seven projections, 48 logits per selection, max absolute error {worst:.9g}.")
print("PASS reversed order, missing scale detected, removal of either adapter, base rollback and reapplication.")
'@ | & $Python -I -B - $First $FirstPackage $Second $SecondPackage $worker
if ($LASTEXITCODE -ne 0) { throw 'Synthetic MLX adapter composition check failed.' }
