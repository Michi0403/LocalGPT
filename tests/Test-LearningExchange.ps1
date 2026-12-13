[CmdletBinding()]
param([Parameter(Mandatory)][string]$PythonExecutable)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$suite = Join-Path $PSScriptRoot 'NutsCaseAccounting/bin/Release/net10.0/NutsCaseAccounting.dll'
$compiled = Join-Path $root 'src/LocalGPT/bin/Release/net10.0'
if ((Get-FileHash (Join-Path (Split-Path $suite) 'LocalGPT.dll')).Hash -ne (Get-FileHash (Join-Path $compiled 'LocalGPT.dll')).Hash) {
    throw 'Build the current Release application and NutsCaseAccounting harness first.'
}
$bridge = Join-Path $root 'src/LocalGPT/Runtime/Python/localgpt_runtime_bridge.py'
$scratch = [IO.Directory]::CreateTempSubdirectory('learning-exchange-').FullName
$fixture = @'
import hashlib
import importlib.util
import json
import os
import sys
from pathlib import Path

stage, folder, bridge_path = sys.argv[1:]
root = Path(folder)
os.environ.update(HF_HOME=str(root / "hub"), HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1",
                  TOKENIZERS_PARALLELISM="false", OMP_NUM_THREADS="1", MKL_NUM_THREADS="1")

import torch
from diffusers import AutoencoderKL, EulerAncestralDiscreteScheduler, UNet2DConditionModel
from diffusers import StableDiffusionPipeline
from PIL import Image
from transformers import CLIPTextConfig, CLIPTextModel, CLIPTokenizer

SEED, SIZE, STEPS = 981753, 32, 2
checkpoint = root / "checkpoint"
def make_checkpoint():
    # Tiny seeded components use the same image architecture without any copied or pretrained weights.
    tokens = ["<|startoftext|>", "<|endoftext|>"] + list("abcdefghijklmnopqrstuvwxyz")
    tokens += [token + "</w>" for token in "abcdefghijklmnopqrstuvwxyz"]
    vocab, merges = root / "vocab.json", root / "merges.txt"
    vocab.write_text(json.dumps({token: index for index, token in enumerate(tokens)}), encoding="utf-8")
    merges.write_text("#version: 0.2\n", encoding="utf-8")
    tokenizer = CLIPTokenizer(str(vocab), str(merges), model_max_length=32)
    text_encoder = CLIPTextModel(CLIPTextConfig(vocab_size=len(tokens), hidden_size=16, intermediate_size=32,
        num_hidden_layers=1, num_attention_heads=4, max_position_embeddings=32, pad_token_id=1,
        bos_token_id=0, eos_token_id=1))
    vae = AutoencoderKL(in_channels=3, out_channels=3, latent_channels=4, block_out_channels=(8, 16),
        down_block_types=("DownEncoderBlock2D", "DownEncoderBlock2D"),
        up_block_types=("UpDecoderBlock2D", "UpDecoderBlock2D"), layers_per_block=1, norm_num_groups=4, sample_size=SIZE)
    unet = UNet2DConditionModel(sample_size=SIZE // 2, in_channels=4, out_channels=4, layers_per_block=1,
        block_out_channels=(16,), down_block_types=("CrossAttnDownBlock2D",), up_block_types=("CrossAttnUpBlock2D",),
        cross_attention_dim=16, attention_head_dim=4, norm_num_groups=4)
    scheduler = EulerAncestralDiscreteScheduler(num_train_timesteps=50, steps_offset=1, prediction_type="epsilon")
    pipe = StableDiffusionPipeline(vae=vae, text_encoder=text_encoder, tokenizer=tokenizer,
        unet=unet, scheduler=scheduler, safety_checker=None, feature_extractor=None, requires_safety_checker=False)
    pipe.save_pretrained(checkpoint, safe_serialization=True)
    return pipe


if stage == "create":
    from peft import LoraConfig, get_peft_model_state_dict
    from diffusers.utils import convert_state_dict_to_diffusers
    torch.manual_seed(SEED)
    pipe = make_checkpoint()
    for name in ("first", "second"):
        pipe.unet.add_adapter(LoraConfig(r=4, lora_alpha=4, init_lora_weights=False,
                              target_modules=["to_q", "to_k", "to_v", "to_out.0"]), adapter_name=name)
        state = get_peft_model_state_dict(pipe.unet, adapter_name=name)
        tensors = convert_state_dict_to_diffusers(state)
        pipe.save_lora_weights(root / name, unet_lora_layers=tensors, safe_serialization=True)
        print(name, len(tensors), next(iter(tensors)))
    sys.exit(0)

spec = importlib.util.spec_from_file_location("exchange_bridge", bridge_path)
bridge = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bridge)

def render(count, label):
    output = root / (label + ".png")
    args = dict(model_path=str(checkpoint), device="cpu", prompt="test pattern", seed=SEED, steps=STEPS,
                width=SIZE, height=SIZE, guidance_scale=2.0, cache_models=(count == 0), output_path=str(output))
    if count:
        args["learning_exchange"] = json.loads((root / f"stack-{count}.json").read_bytes())
    result = bridge._image_generate(args, str(root / "cancel"))
    assert result["status"] == "Completed"
    if count:
        assert result["metadata"]["exchange_stack_sha256"] == args["learning_exchange"]["stack_sha256"]
        assert result["metadata"]["exchange_checkpoint_sha256"] == args["learning_exchange"]["checkpoint_sha256"]
    with Image.open(output) as image:
        return hashlib.sha256(image.convert("RGB").tobytes()).hexdigest()

base = render(0, "base")
one = render(1, "one")
two = render(2, "two")
assert len({base, one, two}) == 3, (base, one, two)
assert render(1, "remove-second") == one
assert render(0, "rollback") == base
assert len(bridge._MODEL_CACHE) == 1
assert bridge._model_evict({"model_path": str(checkpoint)}, "")["metadata"]["evicted"] == "1"
assert not bridge._MODEL_CACHE
assert bridge._cache_clear({}, "")["status"] == "Completed"
print("PASS single, paired, removed and original CPU image pixels", base, one, two)
'@
$fixture | & $PythonExecutable -I -B -X faulthandler - create $scratch $bridge
if ($LASTEXITCODE -ne 0) { throw 'Synthetic checkpoint creation failed.' }
& dotnet $suite --learning-exchange $scratch
if ($LASTEXITCODE -ne 0) { throw 'Repository controls failed.' }
$fixture | & $PythonExecutable -I -B -X faulthandler - render $scratch $bridge
if ($LASTEXITCODE -ne 0) { throw 'Isolated CPU adapter comparison failed.' }
