[CmdletBinding()]
param(
    [string]$Python = 'python',
    [ValidateSet('Controls', 'Verify', 'Score', 'Tokenization', 'Generate')][string]$Mode = 'Controls',
    [string]$ProfileRoot
)

$ErrorActionPreference = 'Stop'
if ($Mode -ne 'Controls' -and -not (Test-Path -LiteralPath $ProfileRoot -PathType Container)) {
    throw 'Supply the archived LocalGPT profile directory with -ProfileRoot.'
}
$repository = Split-Path -Parent $PSScriptRoot
@'
"""Audit two December 5 MLX fixtures locally. Emit only aggregate measurements and digests."""
import sys
import hashlib
import json
import math
from pathlib import Path
import struct
import subprocess
import unicodedata
import uuid


COMMIT = "1006d72586ab30bc049969cab6a2999b085d7256"
REVISION = "7ae557604adf67be50417f59c2c2f167def9a775"
TUNER = "0b6027fdb11803e951ceee52c83a81f82daa922ea8c6b7ca6888953461064e8e"
BASE = {"config.json", "generation_config.json", "model.safetensors", "merges.txt",
        "tokenizer.json", "tokenizer_config.json", "vocab.json"}
FIRST, LAST, FINAL = "0000030_adapters.safetensors", "0000060_adapters.safetensors", "adapters.safetensors"
# The provenance binds the data, base, recipe and adapter files. Metrics are a separate historical observation.
ATTEMPTS = (
    ("identity", "2028a476a41943ad965cf2a5cbd9f36e",
     "88460cde6375f79eeb326c598a35004fb2d47fdd45361fe51fd5dffc058651d7",
     "434c63660f1e21c3593c1d440f9bb8b892228039712a436b35564874e62e1cec"),
    ("reviewed-knowledge", "5e35efecb04642caa0f6b1a03f0761e9",
     "5b9c09d398275df43aa0cf14ae8fd29446595da3b6f7b1cafa6c1d1c10ac6ede",
     "a56c1e17d18312cde8c36d991ac6f3084660d0a439816cae1d233c6dadf48fee"),
)


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def read_json(path, pin=None):
    raw = path.read_bytes()
    require(pin is None or hashlib.sha256(raw).hexdigest() == pin, "record fingerprint changed")
    return json.loads(raw)


def inventory(root, records, required):
    names = {r["FileName"] for r in records}
    require(names == required and len(records) == len(required), "incomplete or duplicate file inventory")
    for record in records:
        require(digest(root / record["FileName"]) == record["Sha256"].lower(), "inventory digest mismatch")


def inspect_adapter(path):
    # Qwen2.5 0.5B with rank eight in the last eight transformer blocks.
    projections = {"mlp.down": (4864, 896), "mlp.gate": (896, 4864), "mlp.up": (896, 4864),
                   "self_attn.q": (896, 896), "self_attn.o": (896, 896),
                   "self_attn.k": (896, 128), "self_attn.v": (896, 128)}
    expected = {}
    for layer in range(16, 24):
        for projection, (inputs, outputs) in projections.items():
            name = f"model.layers.{layer}.{projection}_proj."
            expected[name + "lora_a"] = [inputs, 8]
            expected[name + "lora_b"] = [8, outputs]
    with path.open("rb") as stream:
        length = int.from_bytes(stream.read(8), "little")
        require(0 < length < 65536, "bad tensor header size")
        header = json.loads(stream.read(length))
        header.pop("__metadata__", None)
        require(header.keys() == expected.keys(), "wrong layer or projection set")
        offset = 0
        for key, tensor in sorted(header.items(), key=lambda item: item[1]["data_offsets"][0]):
            require(tensor["dtype"] == "F32" and tensor["shape"] == expected[key], "wrong tensor layout")
            size = 4 * math.prod(expected[key])
            require(tensor["data_offsets"] == [offset, offset + size], "gap or overlap in tensor payload")
            data = stream.read(size)
            require(len(data) == size and all(math.isfinite(x) for x, in struct.iter_unpack("<f", data)),
                    "truncated or nonfinite weights")
            offset += size
        require(not stream.read(1), "unexpected trailing tensor bytes")
    return offset // 4


def prompts(path, copied, pin, count):
    require(digest(path) == digest(copied) == pin.lower(), "dataset or trainer copy changed")
    rows = [json.loads(line) for line in path.read_bytes().splitlines() if line.strip()]
    require(len(rows) == count and all(row["completion"].strip() for row in rows), "invalid split")
    keys = {" ".join(unicodedata.normalize("NFKC", row["prompt"]).casefold().split()) for row in rows}
    require("" not in keys and len(keys) == count, "empty or duplicate prompt")
    return keys


def audit(root):
    runtime = root / "LocalAiRuntime"
    model = runtime / "Models/5f2612cdbdc0b0d84d05"
    trainer = subprocess.check_output(["git", "show", f"{COMMIT}:src/LocalGPT/Runtime/Python/localgpt_lora_trainer.py"],
                                      cwd=Path(sys.argv[1]))
    tuner = runtime / "PythonEnv/lib/python3.14/site-packages/mlx_lm/tuner/trainer.py"
    require(digest(tuner) == TUNER, "inspect the changed MLX-LM evaluation order before interpreting losses")
    for name in BASE:
        metadata = model / ".cache/huggingface/download" / (name + ".metadata")
        require(metadata.read_text().splitlines()[0] == REVISION, "different local base revision")
    base_manifest = None
    all_train, all_validation = set(), set()
    for kind, attempt, provenance_hash, metrics_hash in ATTEMPTS:
        matches = list((root / "ModelTraining").glob("qa-qwen25-05b-r3-*/attempts/" + attempt))
        require(len(matches) == 1, "expected exactly one matching attempt")
        folder, = matches
        outcome = read_json(folder / "attempt.json")
        proof = read_json(folder / "provenance.json", provenance_hash)
        stats = read_json(folder / "output/metrics.json", metrics_hash)
        require(uuid.UUID(outcome["attemptId"]).hex == uuid.UUID(proof["attemptId"]).hex == attempt and
                outcome["status"] == "completed" and outcome["trainerExitCode"] == proof["trainerExitCode"] == 0,
                "inconsistent attempt")
        require(proof["applicationRevision"] == "8.2.9+" + COMMIT and
                proof["trainerSha256"].lower() == hashlib.sha256(trainer).hexdigest(), "different application or trainer")
        if base_manifest is None:
            base_manifest = proof["BaseFiles"]
            inventory(model, base_manifest, BASE)
        require(proof["BaseFiles"] == base_manifest, "different base checkpoint")
        cfg = read_json(folder / "train-config.json", proof["ConfigurationSha256"].lower())
        adapter = folder / "output/adapter"
        inventory(adapter, proof["AdapterFiles"], {FIRST, LAST, FINAL, "adapter_config.json"})
        require(digest(adapter / FIRST) != digest(adapter / LAST) == digest(adapter / FINAL), "wrong final checkpoint")
        size = inspect_adapter(adapter / FINAL)
        require(inspect_adapter(adapter / FIRST) == size, "intermediate tensor layout changed")
        params = read_json(adapter / "adapter_config.json")
        require(params["mask_prompt"] and params["num_layers"] == 8 and
                params["lora_parameters"]["rank"] == cfg["lora_rank"] == 8, "wrong LoRA objective")
        require(proof["Runtime"] == stats["runtime"] and proof["Runtime"]["packages"]["mlx-lm"] == "0.32.2" and
                proof["Schedule"] == stats["schedule"] and proof["ObservedSchedule"] == stats["schedule_observed"] and
                proof["AdapterVerification"] == stats["adapter_verification"] ==
                {"method": "mlx_reload_and_forward", "device": "mlx"} and stats["requires_independent_benchmark"] is True,
                "training and verification records disagree")
        steps = stats["schedule_observed"]["last_reported_step"]
        accumulation = params["grad_accumulation_steps"]
        require(steps == params["iters"] == cfg["max_steps"] == 60 and
                accumulation == cfg["gradient_accumulation_steps"] == 4, "changed training schedule")
        data = proof["Dataset"]
        require(data["Kind"] == kind, "different training scope")
        copies = folder / "output/mlx_data"
        train = prompts(folder / "train.jsonl", copies / "train.jsonl", data["TrainSha256"], stats["train_examples"])
        valid = prompts(folder / "eval.jsonl", copies / "valid.jsonl", data["EvaluationSha256"], stats["eval_examples"])
        all_train.update(train)
        all_validation.update(valid)
        print(f"{kind}, {len(train)} training, {len(valid)} validation, {size} adapter parameters")
        print(f"Recorded loss {stats['baseline_eval_loss']} to {stats['eval_loss']} before update {steps // accumulation}")
        print(f"Final SHA-256 {digest(adapter / FINAL)}")
    require(all_train.isdisjoint(all_validation), "prompt overlap between training and validation")
    print("Both archives verified. Their historical loss reports precede the final adapter update.")


import io
from importlib.util import find_spec
import tempfile
import unittest

HAS_SCORER = find_spec("numpy") is not None and find_spec("tokenizers") is not None
if HAS_SCORER and sys.argv[2] != "Verify":
    import numpy as np
    from tokenizers import Tokenizer


class Tensors:
    """Read one matrix at a time from the audited BF16 base or FP32 adapter."""

    def __init__(self, stream, dtype):
        self.stream = stream
        self.dtype = dtype
        length, = struct.unpack("<Q", stream.read(8))
        require(0 < length < 65536, "bad header length")
        self.header = json.loads(stream.read(length))
        self.start = stream.tell()

    def read(self, key, rows=None):
        spec = self.header[key]
        require(spec["dtype"] == self.dtype, "unexpected precision")
        shape = spec["shape"]
        first, end = spec["data_offsets"]
        size = 2 if self.dtype == "BF16" else 4
        require(end - first == size * np.prod(shape), "inconsistent tensor extent")
        if rows is not None:
            lo, hi = rows
            require(0 <= lo < hi <= shape[0] and len(shape) == 2, "invalid embedding range")
            first += size * shape[1] * lo
            end = first + size * shape[1] * (hi - lo)
            shape = (hi - lo, shape[1])
        self.stream.seek(self.start + first)
        raw = self.stream.read(end - first)
        if self.dtype == "BF16":
            return (np.frombuffer(raw, "<u2").astype("<u4") << 16).view("<f4").reshape(shape)
        return np.frombuffer(raw, "<f4").reshape(shape)


def encode(tokenizer, row):
    # The pinned tokenizer's no-tools branch, without executing a template from disk.
    prefix = ("<|im_start|>system\nYou are Qwen, created by Alibaba Cloud. You are a helpful assistant."
              "<|im_end|>\n<|im_start|>user\n" + row["prompt"] + "<|im_end|>\n<|im_start|>assistant\n")
    prompt = tokenizer.encode(prefix, add_special_tokens=False).ids
    sequence = tokenizer.encode(prefix + row["completion"] + "<|im_end|>\n", add_special_tokens=False).ids
    require(sequence[:len(prompt)] == prompt and len(prompt) + 2 < len(sequence) < 512 and
            sequence[-2:] == [151645, 198], "ambiguous or truncated mask")
    return sequence, len(prompt)


def norm(x, weight):
    return x * (1 / np.sqrt(np.mean(x * x, axis=-1, keepdims=True) + np.float32(1e-6))) * weight


def layers(base, adapter, x, indices, cache=None):
    length = x.shape[0]
    offset = cache[indices[0]][0].shape[1] if cache is not None and indices[0] in cache else 0
    phase = np.outer(np.arange(offset, offset + length), 1_000_000.0 ** (-np.arange(32) / 32))
    cos, sin = np.cos(phase).astype(np.float32), np.sin(phase).astype(np.float32)
    future = np.triu(np.ones((length, length + offset), dtype=bool), 1 + offset)

    def rotate(t):
        a, b = np.split(t, 2, axis=-1)
        return np.concatenate([a * cos - b * sin, b * cos + a * sin], axis=-1)

    def project(values, key, bias=False):
        name = f"model.layers.{index}.{key}_proj"
        result = values @ base.read(name + ".weight").T
        if bias:
            result += base.read(name + ".bias")
        if adapter is not None:
            result += 2 * ((values @ adapter.read(name + ".lora_a")) @ adapter.read(name + ".lora_b"))
        return result

    for index in indices:
        prefix = f"model.layers.{index}."
        z = norm(x, base.read(prefix + "input_layernorm.weight"))
        q, k, v = (project(z, "self_attn." + key, True).reshape(length, -1, 64).transpose(1, 0, 2)
                   for key in ("q", "k", "v"))
        k = rotate(k)
        if cache is not None:
            if offset:
                previous_k, previous_v = cache[index]
                k = np.concatenate((previous_k, k), axis=1)
                v = np.concatenate((previous_v, v), axis=1)
            cache[index] = k, v
        logits = rotate(q) @ np.repeat(k, 7, axis=0).transpose(0, 2, 1) / 8
        logits[:, future] = -np.inf
        weights = np.exp(logits - logits.max(axis=-1, keepdims=True))
        weights /= weights.sum(axis=-1, keepdims=True)
        attention = weights @ np.repeat(v, 7, axis=0)
        x = x + project(attention.transpose(1, 0, 2).reshape(length, -1), "self_attn.o")
        z = norm(x, base.read(prefix + "post_attention_layernorm.weight"))
        gate = project(z, "mlp.gate")
        x = x + project(project(z, "mlp.up") * (gate / (1 + np.exp(-gate))), "mlp.down")
    return x


def score_head(base, hidden, targets):
    # The embedding table is tied to the output head. Stream vocab blocks to bound memory.
    z = norm(hidden, base.read("model.norm.weight"))
    log_sum = np.full(len(z), -np.inf)
    correct = np.full(len(z), np.nan)
    maximum = np.full(len(z), -np.inf)
    predicted = np.zeros(len(z), dtype=np.int64)
    for start in range(0, 151936, 2048):
        end = min(start + 2048, 151936)
        logits = z @ base.read("model.embed_tokens.weight", (start, end)).T
        found = (targets >= start) & (targets < end)
        correct[found] = logits[found, targets[found] - start]
        peak = logits.max(axis=1)
        improved = peak > maximum
        predicted[improved] = start + logits[improved].argmax(axis=1)
        maximum = np.maximum(peak, maximum)
        block = peak + np.log(np.exp(logits - peak[:, None]).sum(axis=1, dtype=np.float64))
        log_sum = np.logaddexp(log_sum, block)
    result = log_sum - correct
    require(np.isfinite(result).all() and (result >= -1e-5).all(), "nonfinite or unscored targets")
    return result, predicted == targets


def compare(model, folder):
    tokenizer = Tokenizer.from_file(str(model / "tokenizer.json"))
    values, matches = [[], [], []], [[], [], []]
    directory = folder / "output/adapter"
    with ((model / "model.safetensors").open("rb") as weights,
          (directory / FIRST).open("rb") as early,
          (directory / FINAL).open("rb") as final):
        base = Tensors(weights, "BF16")
        versions = (None, Tensors(early, "F32"), Tensors(final, "F32"))
        for line in (folder / "eval.jsonl").read_bytes().splitlines():
            ids, offset = encode(tokenizer, json.loads(line))
            embedding = np.vstack([base.read("model.embed_tokens.weight", (i, i + 1)) for i in ids])
            shared = layers(base, None, embedding, range(16))
            # MLX-LM 0.32.2 counts a zero-padded target at index len(ids). Keep it separate.
            targets = np.asarray(ids[offset:] + [0])
            for i, active in enumerate(versions):
                hidden = layers(base, active, shared, range(16, 24))
                loss, hit = score_head(base, hidden[offset - 1:], targets)
                values[i].append(loss)
                matches[i].append(hit[:-1])
    for label, rows, hits in zip(("base", "iteration 30", "final"), values, matches):
        real = np.concatenate([r[:-1] for r in rows])
        content = np.concatenate([row[:-2] for row in hits])
        print(f"{label}, {np.concatenate(hits).sum()}/{len(real)} top-1 tokens, "
              f"{sum(bool(row.all()) for row in hits)}/{len(hits)} all-token matches, "
              f"mean loss {real.mean():.6f}, with MLX padding convention {np.concatenate(rows).mean():.6f}")
        print(f"Excluding the end marker and newline, {content.sum()}/{len(content)} top-1 tokens, "
              f"{sum(bool(row[:-2].all()) for row in hits)}/{len(hits)} all-token matches")
    print("Final rows with lower unpadded loss than base",
          sum(b[:-1].mean() < a[:-1].mean() for a, b in zip(values[0], values[-1])), "of", len(values[0]))


def generate(next_token, prefix, stop, limit):
    generated = []
    step = prefix
    for _ in range(limit):
        token = next_token(step)
        if token in stop:
            return generated, True
        generated.append(token)
        step = [token]
    return generated, False


def distance(actual, expected):
    costs = list(range(len(expected) + 1))
    for i, a in enumerate(actual, 1):
        previous, costs = costs, [i]
        for j, b in enumerate(expected, 1):
            costs.append(min(previous[j] + 1, costs[-1] + 1, previous[j - 1] + int(a != b)))
    return costs[-1]


class ResidentTensors(Tensors):
    # Reuse the expanded FP32 matrices across steps instead of rereading the model per token.
    def __init__(self, stream, dtype):
        super().__init__(stream, dtype)
        self.matrices = {}

    def read(self, key):
        if key not in self.matrices:
            self.matrices[key] = super().read(key)
        return self.matrices[key]


def greedy(base, adapter, prefix, stop):
    memory = {}
    seen = []
    embedding = base.read("model.embed_tokens.weight")

    def forward(tokens, cache):
        x = embedding[tokens]
        x = layers(base, None, x, range(16), cache)
        x = layers(base, adapter, x, range(16, 24), cache)
        logits = norm(x[-1], base.read("model.norm.weight")) @ embedding.T
        require(np.isfinite(logits).all(), "nonfinite token scores")
        return logits

    def next_token(step):
        seen.extend(step)
        logits = forward(step, memory)
        if len(seen) == len(prefix) + 1:
            # Compare incremental attention with the full causal computation on the same generated prefix.
            reference = forward(seen, None)
            require(np.max(np.abs(logits - reference)) < .01 and logits.argmax() == reference.argmax(),
                    "incremental and full-prefix scores disagree")
        return int(logits.argmax())

    return generate(next_token, prefix, stop, 64)


def free_response(root):
    import psutil
    model = root / "LocalAiRuntime/Models/5f2612cdbdc0b0d84d05"
    stop = set(read_json(model / "generation_config.json")["eos_token_id"])
    require(stop == {151645, 151643}, "unexpected stop contract")
    tokenizer = Tokenizer.from_file(str(model / "tokenizer.json"))
    require(psutil.virtual_memory().available >= 6 * 1024**3, "insufficient memory for the offline CPU check")
    with (model / "model.safetensors").open("rb") as weights:
        base = ResidentTensors(weights, "BF16")
        for kind, attempt, *_ in ATTEMPTS:
            folder, = (root / "ModelTraining").glob("qa-qwen25-05b-r3-*/attempts/" + attempt)
            rows = [encode(tokenizer, json.loads(line)) for line in (folder / "eval.jsonl").read_bytes().splitlines()]
            directory = folder / "output/adapter"
            with (directory / FIRST).open("rb") as early, (directory / FINAL).open("rb") as final:
                for label, adapter in (("base", None), ("iteration 30", ResidentTensors(early, "F32")),
                                       ("final", ResidentTensors(final, "F32"))):
                    exact = same_text = ended = emitted = edits = targets = 0
                    for ids, offset in rows:
                        require(psutil.virtual_memory().available >= 3 * 1024**3, "memory pressure during CPU check")
                        require(offset + 64 <= 512 and len(ids) - offset - 2 < 64, "task exceeds decode budget")
                        actual, closed = greedy(base, adapter, ids[:offset], stop)
                        expected = ids[offset:-2]
                        ended += int(closed)
                        exact += int(closed and actual == expected)
                        same_text += int(closed and tokenizer.decode(actual, skip_special_tokens=False) ==
                                         tokenizer.decode(expected, skip_special_tokens=False))
                        emitted += len(actual)
                        edits += distance(actual, expected)
                        targets += len(expected)
                    print(f"{kind}, {label}, {exact}/{len(rows)} exact token sequences, "
                          f"{same_text}/{len(rows)} exact texts, {ended}/{len(rows)} stopped, "
                          f"{emitted} output tokens, {edits} edits for {targets} reference tokens", flush=True)


class AuditControls(unittest.TestCase):
    def test_free_response(self):
        seen = []
        def next_token(step):
            seen.append(step)
            return {3: 4, 4: 5, 5: 9}[step[-1]]
        self.assertEqual(generate(next_token, [2, 3], {8, 9}, 4), ([4, 5], True))
        self.assertEqual(seen, [[2, 3], [4], [5]])
        self.assertEqual(generate(lambda _: 8, [2, 3], {8, 9}, 4), ([], True))
        self.assertEqual(generate(lambda _: 1, [2, 3], {8, 9}, 3), ([1, 1, 1], False))
        self.assertEqual(distance([1, 2, 3], [1, 2, 3]), 0)
        self.assertEqual(distance([], [1, 2, 3]), 3)
        self.assertEqual(distance([1, 2, 3], []), 3)
        self.assertEqual(distance([1, 3, 5], [1, 2, 3, 4]), 2)

    def test_inventory(self):
        with tempfile.TemporaryDirectory() as work:
            folder = Path(work)
            item = folder / "data"
            item.write_bytes(b"fixture")
            record = {"FileName": item.name, "Sha256": digest(item)}
            inventory(folder, [record], {"data"})
            with self.assertRaises(ValueError):
                inventory(folder, [record, record], {"data"})
            with self.assertRaises(ValueError):
                inventory(folder, [dict(record, FileName="../data")], {"data"})
            item.write_bytes(b"different")
            with self.assertRaises(ValueError):
                inventory(folder, [record], {"data"})

    def test_prompt_overlap(self):
        with tempfile.TemporaryDirectory() as work:
            item = Path(work) / "data"
            rows = [{"prompt": text, "completion": "ok"} for text in ("One test", " ONE   TEST ")]
            item.write_text("\n".join(map(json.dumps, rows)), encoding="utf-8")
            with self.assertRaises(ValueError):
                prompts(item, item, digest(item), 2)

    @unittest.skipUnless(HAS_SCORER, "Use the managed environment with NumPy and tokenizers.")
    def test_tensor_slice(self):
        header = json.dumps({"a": {"dtype": "BF16", "shape": [2, 2], "data_offsets": [0, 8]}}).encode()
        raw = bytes.fromhex("803f00c0003f4040")
        matrix = Tensors(io.BytesIO(len(header).to_bytes(8, "little") + header + raw), "BF16")
        np.testing.assert_array_equal(matrix.read("a"), [[1, -2], [0.5, 3]])
        np.testing.assert_array_equal(matrix.read("a", (1, 2)), [[0.5, 3]])
        with self.assertRaises(ValueError):
            matrix.read("a", (0, 3))

    @unittest.skipUnless(HAS_SCORER, "Use the managed environment with NumPy and tokenizers.")
    def test_streamed_softmax(self):
        # Include the partial last vocab block and logits large enough to overflow a naive softmax.
        vectors = np.zeros((151936, 2), dtype=np.float32)
        vectors[0, 0] = 100
        vectors[-1, 1] = 110

        class Table:
            def read(self, key, rows=None):
                if key == "model.norm.weight":
                    return np.ones(2, dtype=np.float32)
                start, end = rows
                return vectors[start:end]

        hidden = np.array([[1, 0], [0, 1], [1, 1]], dtype=np.float32)
        targets = np.array([0, len(vectors) - 1, 2048])
        loss, hits = score_head(Table(), hidden, targets)
        scaled = hidden.astype(np.float64) / np.sqrt((hidden ** 2).mean(axis=1, keepdims=True, dtype=np.float64) + 1e-6)
        logits = scaled @ vectors.T
        reference = np.log(np.exp(logits).sum(axis=1)) - logits[np.arange(3), targets]
        np.testing.assert_allclose(loss, reference, atol=2e-5)
        np.testing.assert_array_equal(hits, [True, True, False])


if sys.argv[2] == "Controls":
    unittest.main(argv=[sys.argv[0]])
else:
    root = Path(sys.argv[3])
    audit(root)
    if sys.argv[2] == "Tokenization":
        import importlib.util
        import os
        os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1")
        from mlx_lm.utils import load_tokenizer
        spec = importlib.util.spec_from_file_location("trainer", Path(sys.argv[1]) / "src/LocalGPT/Runtime/Python/localgpt_lora_trainer.py")
        trainer = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(trainer)
        model = root / "LocalAiRuntime/Models/5f2612cdbdc0b0d84d05"
        raw = Tokenizer.from_file(str(model / "tokenizer.json"))
        tokenizer = load_tokenizer(model, {"trust_remote_code": False, "local_files_only": True})
        for kind, attempt, *_ in ATTEMPTS:
            folder, = (root / "ModelTraining").glob("qa-qwen25-05b-r3-*/attempts/" + attempt)
            rows = targets = 0
            for line in (folder / "eval.jsonl").read_bytes().splitlines():
                row = json.loads(line)
                reference = encode(raw, row)
                require(trainer._mlx_completion(row, tokenizer, 512) == reference, "different chat sequence or completion boundary")
                rows += 1
                targets += len(reference[0]) - reference[1]
            print(f"{kind}: {rows} rows and {targets} targets agree with the independent encoding")
    if sys.argv[2] == "Generate":
        require(HAS_SCORER, "Generation needs NumPy and tokenizers.")
        free_response(root)
    if sys.argv[2] == "Score":
        require(HAS_SCORER, "Scoring needs NumPy and tokenizers.")
        for kind, attempt, *_ in ATTEMPTS:
            print(kind)
            folder, = (root / "ModelTraining").glob("qa-qwen25-05b-r3-*/attempts/" + attempt)
            compare(root / "LocalAiRuntime/Models/5f2612cdbdc0b0d84d05", folder)
'@ | & $Python -I -B - $repository $Mode $ProfileRoot
if ($LASTEXITCODE -ne 0) { throw "MLX history $Mode failed." }
