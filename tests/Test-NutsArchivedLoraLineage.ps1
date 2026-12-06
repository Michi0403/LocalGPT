param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Converted,
    [Parameter(Mandatory)][string]$Report,
    [string]$Python = 'python'
)
$ErrorActionPreference = 'Stop'
@'
"""Verify the all57 historical fixture from local files, without loading executable checkpoints."""

import argparse
import hashlib
import json
import subprocess
from pathlib import Path

import numpy as np
from safetensors.numpy import load_file


def digest(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def verify(archive, converted):
    adapter_dir = "gguf-lora/adapter"
    checkpoint_dir = "gguf-lora/checkpoints/checkpoint-6"
    merged_dir = "gguf-lora/merged"
    files = [
        "create-gguf-fixture.py", "gguf-base/config.json", "gguf-base/tokenizer.json",
        "gguf-base/tokenizer_config.json", "gguf-base/model.safetensors", "gguf-train.json",
        "train.jsonl", "eval.jsonl", "gguf-lora/metrics.json", f"{adapter_dir}/adapter_config.json",
        f"{adapter_dir}/adapter_model.safetensors", f"{checkpoint_dir}/adapter_model.safetensors",
        f"{checkpoint_dir}/trainer_state.json", f"{merged_dir}/config.json",
        f"{merged_dir}/tokenizer.json", f"{merged_dir}/model.safetensors",
        "llama.cpp/convert_hf_to_gguf.py", "base.gguf", "merged.gguf",
    ]
    hashes = {name: digest(archive / name) for name in files}
    if hashes[f"{adapter_dir}/adapter_model.safetensors"] != hashes[f"{checkpoint_dir}/adapter_model.safetensors"]:
        raise ValueError("Final adapter and last checkpoint differ")
    recipe = json.loads((archive / "gguf-train.json").read_text())
    metrics = json.loads((archive / "gguf-lora/metrics.json").read_text())
    config = json.loads((archive / adapter_dir / "adapter_config.json").read_text())
    base = load_file(archive / "gguf-base/model.safetensors")
    adapter = load_file(archive / adapter_dir / "adapter_model.safetensors")
    merged = load_file(archive / merged_dir / "model.safetensors")
    if set(base) != set(merged):
        raise ValueError("Merged tensor names differ from the base")
    consumed = set()
    max_error = 0.0
    changed = 0
    for name, original in base.items():
        stem = "base_model.model." + name.removesuffix(".weight")
        a, b = stem + ".lora_A.weight", stem + ".lora_B.weight"
        reconstructed = original
        if a in adapter:
            reconstructed = original + (config["lora_alpha"] / config["r"]) * (adapter[b] @ adapter[a])
            consumed.update([a, b])
        if reconstructed.shape != merged[name].shape or reconstructed.dtype != merged[name].dtype:
            raise ValueError(f"Shape or dtype mismatch in {name}")
        if not np.array_equal(reconstructed, merged[name]):
            raise ValueError(f"Reconstruction mismatch in {name}")
        max_error = max(max_error, float(np.max(np.abs(reconstructed - merged[name]))))
        changed += int(not np.array_equal(original, merged[name]))
    if consumed != set(adapter):
        raise ValueError("Unused adapter weights")
    revision = subprocess.check_output(["git", "-C", str(archive / "llama.cpp"), "rev-parse", "HEAD"], text=True).strip()
    layers = {name: digest(converted / name) for name in ("base.gguf", "merged.gguf")}
    if any(value != hashes[name] for name, value in layers.items()):
        raise ValueError("Fresh GGUF exports differ from historical layers")
    from tokenizers import Tokenizer
    tokenizer = Tokenizer.from_file(str(archive / "gguf-base/tokenizer.json"))
    special_ids = [index for index, token in tokenizer.get_added_tokens_decoder().items() if token.special]
    return {
        "schemaVersion": 1, "fixture": "all57 historical CPU LoRA", "sourceSha256": hashes,
        "recipe": {key: recipe[key] for key in ("backend", "seed", "max_steps", "lora_rank", "lora_alpha", "learning_rate")},
        "historicalMetrics": {key: metrics[key] for key in ("train_examples", "eval_examples", "precision",
            "train_loss", "baseline_eval_loss", "eval_loss")},
        "tokenizerIds": sorted(set(tokenizer.get_vocab().values())), "specialIds": sorted(special_ids),
        "reconstructedTensors": len(base), "lowRankMatrixPairs": len(consumed) // 2,
        "changedFromBase": changed, "maxAbsoluteReconstructionError": max_error,
        "converterCommit": revision, "reconvertedLayerSha256": layers,
        "freshExportOptions": ["--outtype", "f16"], "installedServingEvidence": "VALIDATION-20261206-NUTS-INSTALLED.md",
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", type=Path)
    parser.add_argument("converted", type=Path)
    parser.add_argument("report", type=Path)
    args = parser.parse_args()
    args.report.write_text(json.dumps(verify(args.archive, args.converted), indent=2) + "\n", encoding="utf-8")
'@ | & $Python -B - $Archive $Converted $Report
if ($LASTEXITCODE -ne 0) { throw 'Archived LoRA lineage verification failed.' }
