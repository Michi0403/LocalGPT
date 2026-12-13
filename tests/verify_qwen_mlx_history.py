"""Audit the two December 5 MLX fixtures offline. No inference, adapter import or dataset output."""
import argparse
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
                                      cwd=Path(__file__).resolve().parents[1])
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


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("profile", type=Path, help="LocalGPT data root containing ModelTraining and LocalAiRuntime")
    audit(parser.parse_args().profile)
