[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PythonExecutable
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$bridge = Join-Path $root 'src/LocalGPT/Runtime/Python/localgpt_runtime_bridge.py'
$scratch = Join-Path (Join-Path $root 'artifacts') ('graft-instructpix2pix-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)

# Exercise the real managed Python dependencies, isolated from the installed application.
$fixture = @'
import hashlib
import importlib.util
import json
import math
import os
import sys
from importlib.metadata import version
from pathlib import Path

stage, folder, bridge_path = sys.argv[1:]
root = Path(folder)
os.environ.update(HF_HOME=str(root / "hub"), HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1",
                  TOKENIZERS_PARALLELISM="false", OMP_NUM_THREADS="1", MKL_NUM_THREADS="1")

import numpy as np
import torch
from diffusers import AutoencoderKL, DDPMScheduler, EulerAncestralDiscreteScheduler, UNet2DConditionModel
from diffusers import StableDiffusionInstructPix2PixPipeline
from diffusers.utils import convert_state_dict_to_diffusers
from peft import LoraConfig, get_peft_model_state_dict
from PIL import Image, ImageDraw
from transformers import CLIPTextConfig, CLIPTextModel, CLIPTokenizer

SEED, SIZE, STEPS = 981753, 32, 2
checkpoint = root / "checkpoint"
adapter = root / "edit-adapter"

def sha(data):
    return hashlib.sha256(data).hexdigest()


def inputs_digest(folder):
    return {path.relative_to(folder).as_posix(): sha(path.read_bytes())
            for path in sorted(folder.rglob("*")) if path.is_file()}


def seed(value):
    return torch.Generator(device="cpu").manual_seed(value)


def make_checkpoint():
    # Tiny seeded components use the same edit architecture without any copied or pretrained weights.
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
    unet = UNet2DConditionModel(sample_size=SIZE // 2, in_channels=8, out_channels=4, layers_per_block=1,
        block_out_channels=(16,), down_block_types=("CrossAttnDownBlock2D",), up_block_types=("CrossAttnUpBlock2D",),
        cross_attention_dim=16, attention_head_dim=4, norm_num_groups=4)
    scheduler = EulerAncestralDiscreteScheduler(num_train_timesteps=50, prediction_type="epsilon")
    pipe = StableDiffusionInstructPix2PixPipeline(vae=vae, text_encoder=text_encoder, tokenizer=tokenizer,
        unet=unet, scheduler=scheduler, safety_checker=None, feature_extractor=None, requires_safety_checker=False)
    pipe.save_pretrained(checkpoint, safe_serialization=True)


def load_checkpoint():
    pipe = StableDiffusionInstructPix2PixPipeline.from_pretrained(checkpoint, local_files_only=True,
        use_safetensors=True).to("cpu")
    pipe.set_progress_bar_config(disable=True)
    assert pipe.unet.config.in_channels == 8 and pipe.unet.config.out_channels == 4
    assert pipe.vae.config.latent_channels == 4
    pipe.vae.requires_grad_(False).eval()
    pipe.text_encoder.requires_grad_(False).eval()
    return pipe


def make_pairs():
    manifest = []
    for index, family in enumerate(("circle", "triangle", "square")):
        names = {"source": f"{family}-source.png", "target": f"{family}-target.png"}
        hashes = {}
        for role, name in names.items():
            image = Image.new("RGB", (SIZE, SIZE), (235, 231, 211))
            draw = ImageDraw.Draw(image)
            draw.line((2, 28, 29, 28), fill=(24, 48, 36), width=2)
            color = (211, 24, 34) if role == "source" else (15, 41, 231)
            if family == "circle":
                draw.ellipse((6, 6, 24, 24), fill=color)
            elif family == "triangle":
                draw.polygon(((15, 5), (5, 23), (25, 23)), fill=color)
            else:
                draw.rectangle((7, 7, 23, 23), fill=color)
            image.save(root / name)
            hashes[role] = sha((root / name).read_bytes())
        manifest.append({"family": family, "evaluation": index == 2, "instruction": f"paint the {family} blue",
                         "files": names, "sha256": hashes})
    return manifest


def read_image(pair, role):
    path = root / pair["files"][role]
    assert sha(path.read_bytes()) == pair["sha256"][role], "paired fixture bytes changed"
    with Image.open(path) as image:
        return image.convert("RGB")


def pixels(image):
    return torch.from_numpy(np.asarray(image, dtype=np.float32) / 127.5 - 1).permute(2, 0, 1).unsqueeze(0)


def objective(pipe, scheduler, pair, generator):
    with torch.no_grad():
        # Sample and scale the edited target, but use the clean unscaled source mode as conditioning.
        target = pipe.vae.encode(pixels(read_image(pair, "target"))).latent_dist.sample(generator)
        target = target * pipe.vae.config.scaling_factor
        source = pipe.vae.encode(pixels(read_image(pair, "source"))).latent_dist.mode()
        tokens = pipe.tokenizer(pair["instruction"], padding="max_length", max_length=pipe.tokenizer.model_max_length,
                                truncation=True, return_tensors="pt").input_ids
        hidden = pipe.text_encoder(tokens)[0]
    noise = torch.randn(target.shape, generator=generator, dtype=target.dtype)
    timestep = torch.randint(scheduler.config.num_train_timesteps, (1,), generator=generator)
    edited_with_noise = scheduler.add_noise(target, noise, timestep)
    concatenated = torch.cat((edited_with_noise, source), dim=1)
    assert source.shape[1] == target.shape[1] == 4 and concatenated.shape[1] == 8
    prediction = pipe.unet(concatenated, timestep, hidden).sample
    assert prediction.shape == noise.shape
    return torch.nn.functional.mse_loss(prediction, noise)


def train():
    pairs = make_pairs()
    make_checkpoint()
    pinned = inputs_digest(checkpoint)
    pipe = load_checkpoint()
    pipe.unet.requires_grad_(False).train()
    pipe.unet.add_adapter(LoraConfig(r=2, lora_alpha=2, target_modules=["to_q", "to_k", "to_v", "to_out.0"]))
    parameters = [item for item in pipe.unet.parameters() if item.requires_grad]
    optimizer = torch.optim.AdamW(parameters, lr=0.01)
    scheduler = DDPMScheduler.from_config(pipe.scheduler.config)
    assert scheduler.config.prediction_type == "epsilon"
    losses = []
    for pair in [pair for pair in pairs if not pair["evaluation"]]:
        optimizer.zero_grad(set_to_none=True)
        loss = objective(pipe, scheduler, pair, seed(SEED + len(losses)))
        assert torch.isfinite(loss).item()
        loss.backward()
        optimizer.step()
        losses.append(loss.item())
    assert len(losses) == STEPS
    state = get_peft_model_state_dict(pipe.unet)
    assert all(torch.isfinite(value).all().item() for value in state.values())
    assert any(torch.count_nonzero(value).item() for name, value in state.items() if ".lora_B." in name)
    pipe.save_lora_weights(adapter, unet_lora_layers=convert_state_dict_to_diffusers(state), safe_serialization=True)
    assert inputs_digest(checkpoint) == pinned
    receipt = {"checkpoint": pinned, "adapter": inputs_digest(adapter), "pairs": pairs, "steps": len(losses),
               "parameters": sum(item.numel() for item in parameters), "losses": losses}
    (root / "fixture.json").write_text(json.dumps(receipt), encoding="utf-8")
    print(json.dumps({"status": "trained", "steps": len(losses), "parameters": receipt["parameters"],
                      "checkpoint_bytes": sum(path.stat().st_size for path in checkpoint.rglob("*") if path.is_file()),
                      "checkpoint_sha256": sha(json.dumps(pinned, sort_keys=True).encode()), "adapter": receipt["adapter"]}))


def render(pipe, pair, image):
    return pipe(prompt=pair["instruction"], image=image, num_inference_steps=3, guidance_scale=5.0,
                image_guidance_scale=1.5, generator=seed(SEED + 99)).images[0].convert("RGB")


def verify():
    receipt = json.loads((root / "fixture.json").read_text(encoding="utf-8"))
    assert receipt["checkpoint"] == inputs_digest(checkpoint) and receipt["adapter"] == inputs_digest(adapter)
    assert receipt["steps"] == STEPS and all(math.isfinite(item) for item in receipt["losses"])
    train_families = {pair["family"] for pair in receipt["pairs"] if not pair["evaluation"]}
    pair, = (pair for pair in receipt["pairs"] if pair["evaluation"])
    assert pair["family"] not in train_families
    original = read_image(pair, "source")
    baseline = load_checkpoint()
    scheduler = DDPMScheduler.from_config(baseline.scheduler.config)
    with torch.no_grad():
        base_loss = objective(baseline, scheduler, pair, seed(SEED + 7)).item()
    before = render(baseline, pair, original)
    changed_source = render(baseline, pair, Image.new("RGB", original.size, "navy"))
    adapted = load_checkpoint()
    adapted.load_lora_weights(adapter, weight_name="pytorch_lora_weights.safetensors", local_files_only=True, use_safetensors=True)
    after = render(adapted, pair, original)
    with torch.no_grad():
        after_loss = objective(adapted, scheduler, pair, seed(SEED + 7)).item()
    assert before.size == after.size == original.size
    assert before.tobytes() != changed_source.tobytes(), "source condition did not influence decoded output"
    assert before.tobytes() != after.tobytes(), "independently reloaded adapter did not affect decoded output"
    assert before.tobytes() == render(baseline, pair, original).tobytes(), "base changed after loading the adapter"
    assert math.isfinite(base_loss) and math.isfinite(after_loss)

    spec = importlib.util.spec_from_file_location("localgpt_runtime_bridge", bridge_path)
    bridge = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(bridge)
    output = root / "native-base-edit.png"
    native = bridge._image_edit({"model_path": str(checkpoint), "input_path": str(root / pair["files"]["source"]),
        "output_path": str(output), "prompt": pair["instruction"], "width": SIZE, "height": SIZE, "steps": 3,
        "guidance_scale": 5.0, "seed": SEED + 99, "device": "cpu", "cache_models": False}, "")
    assert native["status"] == "Completed"
    with Image.open(output) as image:
        assert image.size == original.size and image.format == "PNG"
    versions = {name: version(name) for name in ("torch", "diffusers", "transformers", "peft", "pillow", "safetensors")}
    print(json.dumps({"status": "reloaded", "base": sha(before.tobytes()), "source_control": sha(changed_source.tobytes()),
                      "edited": sha(after.tobytes()), "base_mse": base_loss, "adapter_mse": after_loss,
                      "native_base_edit": "Completed", "threads": torch.get_num_threads(), "versions": versions}))


torch.manual_seed(SEED)
torch.set_num_threads(1)
torch.set_num_interop_threads(1)
assert torch.get_num_threads() == 1
if stage == "train":
    train()
elif stage == "verify":
    verify()
else:
    raise ValueError("Unknown InstructPix2Pix fixture stage")
'@

try {
    foreach ($phase in @('train', 'verify')) {
        $fixture | & $PythonExecutable -B - $phase $scratch $bridge
        if ($LASTEXITCODE -ne 0) {
            throw "InstructPix2Pix fixture failed during $phase with exit code $LASTEXITCODE."
        }
    }
}
finally {
    Remove-Item -LiteralPath $scratch -Recurse -Force
}
