[CmdletBinding()]
param([Parameter(Mandatory)][string]$Python)

$ErrorActionPreference = 'Stop'
$suite = (Resolve-Path "$PSScriptRoot/bin/Release/net10.0/LearningExchange.dll").Path
@'
"""Run after the portable Release suite. Use a Python environment with CPU Torch, Transformers and PEFT."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import uuid

os.environ.update(HF_HUB_OFFLINE="1", HF_HUB_DISABLE_TELEMETRY="1", TRANSFORMERS_OFFLINE="1",
                  HF_HUB_DISABLE_PROGRESS_BARS="1", TOKENIZERS_PARALLELISM="false")
import peft
import torch
from transformers import AutoModelForCausalLM, Qwen2Config, Qwen2ForCausalLM


def load(base):
    return AutoModelForCausalLM.from_pretrained(str(base), local_files_only=True, trust_remote_code=False)


def check(root):
    torch.manual_seed(123)
    torch.set_num_threads(1)
    base = root / "base"
    original = root / "original"
    config = Qwen2Config(vocab_size=16, hidden_size=16, num_attention_heads=2, num_key_value_heads=1,
                         num_hidden_layers=1, intermediate_size=32)
    Qwen2ForCausalLM(config).save_pretrained(base)
    tokens = torch.tensor([[2, 11, 1, 3, 4, 1]])

    @torch.no_grad()
    def logits(model):
        return model.eval()(input_ids=tokens).logits

    plain = logits(load(base))
    settings = peft.LoraConfig(r=2, lora_alpha=4, lora_dropout=0, bias="none", task_type="CAUSAL_LM",
                               target_modules="all-linear")
    adapter = peft.get_peft_model(load(base), settings)
    optimizer = torch.optim.AdamW([p for p in adapter.parameters() if p.requires_grad], lr=0.01)
    adapter.train()
    adapter(input_ids=tokens, labels=tokens).loss.backward()
    optimizer.step()
    expected = logits(adapter)
    assert not torch.equal(expected, plain)
    adapter.save_pretrained(original, safe_serialization=True)
    source = (original / "adapter_config.json").read_bytes()
    assert json.loads(source)["base_model_name_or_path"] == str(base)

    suite = Path(sys.argv[1])
    subprocess.run(["dotnet", str(suite), "--synthetic-peft", str(root)], check=True, timeout=60)
    received, = (root / "recipient/LearningExchange/library").iterdir()
    assert {f.name for f in received.iterdir()} == {"manifest.json", "adapter_model.safetensors", "adapter_config.json"}
    assert hashlib.sha256((received / "manifest.json").read_bytes()).hexdigest().upper() == received.name
    assert (original / "adapter_config.json").read_bytes() == source
    assert (original / "adapter_model.safetensors").read_bytes() == (received / "adapter_model.safetensors").read_bytes()
    assert all(str(root).encode() not in p.read_bytes() for p in received.iterdir())
    reduced = json.loads((received / "adapter_config.json").read_bytes())
    assert set(reduced) == {"peft_type", "task_type", "r", "lora_alpha", "lora_dropout",
                            "bias", "inference_mode", "target_modules"}
    assert all(value == json.loads(source)[key] for key, value in reduced.items())

    relocated = root / "recipient/base"
    for path in (original, received, None, received):
        model = load(base if path == original else relocated)
        if path is not None:
            model = peft.PeftModel.from_pretrained(model, str(path), is_trainable=False, local_files_only=True)
        torch.testing.assert_close(logits(model), plain if path is None else expected, atol=0, rtol=0)
    print(f"PASS PEFT {peft.__version__}, {len(reduced['target_modules'])} targets, "
          f"maximum logit change {(expected - plain).abs().max().item():.8f}. "
          "Original, recipient, base and reapplication reproduced exactly.")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Run the verification with assertions enabled.")
    with tempfile.TemporaryDirectory(prefix="peft-exchange-") as directory:
        check(Path(directory) / uuid.uuid4().hex)
'@ | & $Python -I -B - $suite
if ($LASTEXITCODE -ne 0) { throw 'Synthetic PEFT exchange verification failed.' }
