[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PythonExecutable,
    [string]$FixtureDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$temporary = [string]::IsNullOrWhiteSpace($FixtureDirectory)
$scratch = if ($temporary) {
    Join-Path (Join-Path $root 'artifacts') ('graft-cogvideox-' + [Guid]::NewGuid().ToString('N'))
} else {
    [IO.Path]::GetFullPath($FixtureDirectory)
}
if ((Test-Path -LiteralPath $scratch) -and @(Get-ChildItem -LiteralPath $scratch -Force).Count -gt 0) {
    throw 'The CogVideoX fixture directory must be empty.'
}
[void][IO.Directory]::CreateDirectory($scratch)
$trainer = Join-Path $root 'src/LocalGPT/Runtime/Python/localgpt_lora_trainer.py'
$fixture = @'
"""Small seeded checkpoints of the actual CogVideoX v1 architectures, with held-out clips."""

import json
from pathlib import Path
import sys

import sentencepiece as spm
import torch
from diffusers import AutoencoderKLCogVideoX, CogVideoXDDIMScheduler, CogVideoXImageToVideoPipeline
from diffusers import CogVideoXPipeline, CogVideoXTransformer3DModel
from diffusers.utils import export_to_video
from PIL import Image, ImageDraw
from transformers import T5Config, T5EncoderModel, T5Tokenizer


def checkpoint(mode, root, tokenizer):
    torch.manual_seed(77)
    image_to_video = mode == "image-to-video"
    transformer = CogVideoXTransformer3DModel(
        num_attention_heads=2, attention_head_dim=16, in_channels=8 if image_to_video else 4,
        out_channels=4, time_embed_dim=2, text_embed_dim=32, num_layers=1,
        sample_width=2, sample_height=2, sample_frames=9, patch_size=2, temporal_compression_ratio=4,
        max_text_seq_length=32, use_rotary_positional_embeddings=image_to_video,
        use_learned_positional_embeddings=image_to_video,
    )
    vae = AutoencoderKLCogVideoX(
        in_channels=3, out_channels=3, down_block_types=("CogVideoXDownBlock3D",) * 4,
        up_block_types=("CogVideoXUpBlock3D",) * 4, block_out_channels=(8, 8, 8, 8),
        latent_channels=4, layers_per_block=1, norm_num_groups=2, temporal_compression_ratio=4,
    )
    text_encoder = T5EncoderModel(T5Config(vocab_size=len(tokenizer), d_model=32, d_kv=8, d_ff=64,
                                           num_layers=1, num_heads=4, pad_token_id=0, eos_token_id=1))
    pipeline_type = CogVideoXImageToVideoPipeline if image_to_video else CogVideoXPipeline
    pipe = pipeline_type(tokenizer=tokenizer, text_encoder=text_encoder, transformer=transformer,
                         vae=vae, scheduler=CogVideoXDDIMScheduler(num_train_timesteps=40,
                             prediction_type="v_prediction", clip_sample=False))
    path = root / mode
    pipe.save_pretrained(path, safe_serialization=True)
    return path


def prepare(root):
    root.mkdir(parents=True, exist_ok=True)
    corpus = root / "sentences.txt"
    sentences = ("orange square moves right", "green frame moves down", "blue ball moves left")
    corpus.write_text("\n".join(sentences), encoding="utf-8")
    spm.SentencePieceTrainer.train(input=str(corpus), model_prefix=str(root / "spm"), vocab_size=32,
                                   pad_id=0, eos_id=1, unk_id=2, bos_id=-1, hard_vocab_limit=False, num_threads=1)
    tokenizer_path = root / "tokenizer"
    tokenizer_path.mkdir()
    (root / "spm.model").replace(tokenizer_path / "spiece.model")
    tokenizer = T5Tokenizer.from_pretrained(tokenizer_path, local_files_only=True, model_max_length=32, extra_ids=0)
    samples = []
    for index, caption in enumerate(sentences):
        clip, source = root / f"clip-{index}.mp4", root / f"source-{index}.png"
        frames = []
        for tick in range(9):
            image = Image.new("RGB", (16, 16), (20, 30, 55))
            draw = ImageDraw.Draw(image)
            if index == 0:
                draw.rectangle((tick, 5, tick + 4, 9), fill="orange")
            elif index == 1:
                draw.rectangle((4, tick, 10, tick + 4), outline="lime")
            else:
                draw.ellipse((9 - tick, 5, 14 - tick, 10), fill="skyblue")
            frames.append(image)
        frames[0].save(source)
        export_to_video(frames, str(clip), fps=4)
        samples.append({"clip": str(clip), "condition": str(source), "caption": caption, "evaluation": index == 2})
    for mode in ("text-to-video", "image-to-video"):
        model = checkpoint(mode, root, tokenizer)
        output = root / f"{mode}-output"
        output.mkdir(exist_ok=True)
        config = {
            "mode": mode, "base_model": str(model), "output_dir": str(output), "samples": samples,
            "device": "cpu", "seed": 1234, "frames": 9, "width": 16, "height": 16, "fps": 4,
            "lora_rank": 4, "learning_rate": 0.01, "max_steps": 4, "maximum_decoded_pixels": 16777216,
            "guidance_scale": 2.0, "verification_steps": 3,
        }
        (root / f"{mode}.json").write_text(json.dumps(config), encoding="utf-8")


if __name__ == "__main__":
    torch.set_num_threads(1)
    prepare(Path(sys.argv[1]))
'@
$fixtureFile = Join-Path $scratch 'qualification.py'
$temporaryEnvironment = @{
    PYTHONDONTWRITEBYTECODE = '1'
    HF_HUB_OFFLINE = '1'
    TRANSFORMERS_OFFLINE = '1'
    HF_HOME = (Join-Path $scratch 'hub')
    OMP_NUM_THREADS = '1'
    MKL_NUM_THREADS = '1'
}
$previous = @{}
try {
    foreach ($name in $temporaryEnvironment.Keys) {
        $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $temporaryEnvironment[$name], 'Process')
    }
    [IO.File]::WriteAllText($fixtureFile, $fixture, [Text.UTF8Encoding]::new($false))
    & $PythonExecutable $fixtureFile $scratch
    if ($LASTEXITCODE -ne 0) { throw 'CogVideoX fixture setup failed.' }
    foreach ($mode in @('text-to-video', 'image-to-video')) {
        $config = Join-Path $scratch ($mode + '.json')
        & $PythonExecutable $trainer train-video-lora $config
        if ($LASTEXITCODE -ne 0) { throw "CogVideoX training failed for $mode." }
        & $PythonExecutable $trainer verify-video-lora $config
        if ($LASTEXITCODE -ne 0) { throw "CogVideoX independent reload failed for $mode." }
    }
}
finally {
    foreach ($name in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
    }
    if ($temporary -and (Test-Path -LiteralPath $scratch)) { Remove-Item -LiteralPath $scratch -Recurse -Force }
}
