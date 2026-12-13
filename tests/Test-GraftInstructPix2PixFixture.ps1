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

import torch
from diffusers import AutoencoderKL, EulerAncestralDiscreteScheduler, UNet2DConditionModel
from diffusers import StableDiffusionInstructPix2PixPipeline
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


def load_worker():
    path = Path(bridge_path).with_name("localgpt_image_lora.py")
    spec = importlib.util.spec_from_file_location("localgpt_image_lora", path)
    worker = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(worker)
    return worker


def run_packaged_worker(worker, verify):
    records = []
    code = worker.run_image_lora(str(root / "training.json"), verify, lambda event, **fields: records.append((event, fields)))
    assert code == 0 and records[-1][0] == "result", records[-1]
    return records[-1][1]


def train():
    pairs = make_pairs()
    make_checkpoint()
    pinned = inputs_digest(checkpoint)
    config = {"recipe": "instruct-pix2pix-unet-lora-v1", "base_model": str(checkpoint), "output_dir": str(adapter),
              "max_steps": STEPS, "resolution": SIZE, "lora_rank": 2, "learning_rate": 0.01, "device": "cpu",
              "seed": SEED, "cpu_threads": 1, "maximum_decoded_pixels": SIZE * SIZE, "verification_steps": 3,
              "guidance_scale": 5.0, "image_guidance_scale": 1.5,
              "samples": [{"image": str(root / pair["files"]["source"]), "target": str(root / pair["files"]["target"]),
                           "caption": pair["instruction"], "evaluation": pair["evaluation"]} for pair in pairs]}
    (root / "training.json").write_text(json.dumps(config), encoding="utf-8")
    trained = run_packaged_worker(load_worker(), verify=False)
    assert trained["status"] == "media_adapter_saved" and trained["observed_steps"] == STEPS
    assert inputs_digest(checkpoint) == pinned
    receipt = {"checkpoint": pinned, "adapter": inputs_digest(adapter), "pairs": pairs, "training": trained}
    (root / "fixture.json").write_text(json.dumps(receipt), encoding="utf-8")
    print(json.dumps({"status": "trained", "steps": trained["observed_steps"], "parameters": trained["trainable_parameters"],
                      "checkpoint_bytes": sum(path.stat().st_size for path in checkpoint.rglob("*") if path.is_file()),
                      "checkpoint_sha256": sha(json.dumps(pinned, sort_keys=True).encode()), "adapter": receipt["adapter"]}))


def render(pipe, pair, image, render_seed=SEED + 99):
    return pipe(prompt=pair["instruction"], image=image, num_inference_steps=3, guidance_scale=5.0,
                image_guidance_scale=1.5, generator=seed(render_seed)).images[0].convert("RGB")


def measure_square_edit(source, target, images):
    """Score only the held-out square fixture. Never use denoising loss or the adapter identity."""
    red, blue, paper, line = (211, 24, 34), (15, 41, 231), (235, 231, 211), (24, 48, 36)

    def pixels(image):
        if image.mode != "RGB" or image.size != (32, 32):
            raise ValueError("Unexpected edit dimensions or color mode.")
        return list(image.getdata())

    original, expected = pixels(source), pixels(target)
    square = {i for i in range(1024) if 7 <= i % 32 <= 23 and 7 <= i // 32 <= 23}
    rule = {i for i in range(1024) if 2 <= i % 32 <= 29 and 28 <= i // 32 <= 29}
    background = set(range(1024)) - square - rule
    for region, initial, final in ((square, red, blue), (rule, line, line), (background, paper, paper)):
        if any(original[i] != initial or expected[i] != final for i in region):
            raise ValueError("This verifier requires the original held-out square and unchanged reference line.")

    def close(pixel, color):
        return max(abs(a - b) for a, b in zip(pixel, color)) <= 40

    def score(values):
        if len(values) != 1024:
            raise ValueError("Incomplete RGB measurement.")
        found = {i for i, pixel in enumerate(values) if close(pixel, blue)}
        overlap = len(found & square)
        iou = overlap / len(found | square)
        kept_line = sum(close(values[i], line) for i in rule)
        kept_paper = sum(close(values[i], paper) for i in background)
        passed = (iou >= .85 and overlap >= .90 * len(square) and kept_line >= .90 * len(rule)
                  and kept_paper >= .95 * len(background))
        return {"blue": overlap, "iou": round(iou, 6), "line": kept_line, "background": kept_paper, "passed": passed}

    # Boundary controls use numeric samples only. Losing the thin line can hide in an aggregate background score.
    def probe(region, count, value):
        changed = set(sorted(region)[:count])
        return score([value if i in changed else pixel for i, pixel in enumerate(expected)])["passed"]

    if not (score(expected)["passed"] and not score(original)["passed"] and not score([blue] * 1024)["passed"]
            and probe(square, 28, red) and not probe(square, 29, red)
            and probe(rule, 5, paper) and not probe(rule, 6, paper)
            and probe(background, 33, red) and not probe(background, 34, red)
            and probe(square, 289, (55, 41, 231)) and not probe(square, 289, (56, 41, 231))):
        raise ValueError("Square edit controls failed.")
    # Isolate overlap from coverage. Both probes satisfy the three per-region thresholds.
    partial = expected.copy()
    for i in sorted(square)[:28]:
        partial[i] = red
    for outside, valid in ((18, True), (19, False)):
        for i in sorted(background)[:outside]:
            partial[i] = blue
        if score(partial)["passed"] != valid:
            raise ValueError("The overlap boundary lies between 261/307 and 261/308.")
    return {name: score(pixels(image)) for name, image in images.items()}


def verify():
    receipt = json.loads((root / "fixture.json").read_text(encoding="utf-8"))
    assert receipt["checkpoint"] == inputs_digest(checkpoint) and receipt["adapter"] == inputs_digest(adapter)
    trained = receipt["training"]
    assert trained["observed_steps"] == STEPS and math.isfinite(trained["last_loss"])
    verified = run_packaged_worker(load_worker(), verify=True)
    assert verified["status"] == "media_adapter_edit_verified"
    assert verified["adapter_sha256"] == receipt["adapter"]["pytorch_lora_weights.safetensors"]
    comparison, = verified["comparisons"]
    train_families = {pair["family"] for pair in receipt["pairs"] if not pair["evaluation"]}
    pair, = (pair for pair in receipt["pairs"] if pair["evaluation"])
    assert pair["family"] not in train_families
    original = read_image(pair, "source")
    baseline = load_checkpoint()
    base_loss = comparison["base"]["denoising_mse"]
    before = render(baseline, pair, original)
    changed_source = render(baseline, pair, Image.new("RGB", original.size, "navy"))
    adapted = load_checkpoint()
    adapted.load_lora_weights(adapter, weight_name="pytorch_lora_weights.safetensors", local_files_only=True, use_safetensors=True)
    after = render(adapted, pair, original)
    after_loss = comparison["adapted"]["denoising_mse"]
    assert before.size == after.size == original.size
    assert before.tobytes() != changed_source.tobytes(), "source condition did not influence decoded output"
    assert before.tobytes() != after.tobytes(), "independently reloaded adapter did not affect decoded output"
    assert before.tobytes() == render(baseline, pair, original).tobytes(), "base changed after loading the adapter"
    assert math.isfinite(base_loss) and math.isfinite(after_loss)
    if comparison["seed"] != SEED or pair["family"] != "square" or pair["instruction"] != "paint the square blue":
        raise ValueError("Unexpected held-out contract.")
    measured = {"reload_base": before, "reload_adapted": after}
    for arm, pipeline in (("base", baseline), ("adapted", adapted)):
        name = f"{arm}-1.png"
        path = adapter / name
        if comparison[arm]["image"] != name or path.is_symlink():
            raise ValueError("Wrong render identity.")
        with Image.open(path) as output:
            if output.format != "PNG" or output.mode != "RGB" or output.size != (SIZE, SIZE) or output.n_frames != 1:
                raise ValueError("Unexpected verification image.")
            if sha(output.tobytes()) != comparison[arm]["pixel_sha256"]:
                raise ValueError("Render does not match the recorded pixels.")
            if output.tobytes() != render(pipeline, pair, original, SEED).tobytes():
                raise ValueError("Independent reload did not reproduce the worker output.")
            measured["worker_" + arm] = output.copy()
    scores = measure_square_edit(original, read_image(pair, "target"), measured)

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
                      "worker_seed": SEED, "worker_reproduced": True, "reload_seed": SEED + 99, "edit_task": scores,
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
