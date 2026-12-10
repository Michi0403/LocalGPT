"""Offline v1 CogVideoX LoRA for separately admitted text and image video checkpoints."""

import hashlib
from importlib.metadata import version
import json
import math
from pathlib import Path
import sys
import warnings


class VideoLoraError(Exception):
    """Bounded operator diagnostic from the offline video worker."""


_PIPELINES = {"text-to-video": "CogVideoXPipeline", "image-to-video": "CogVideoXImageToVideoPipeline"}
_EXPECTED_COMPONENTS = {
    "transformer": ["diffusers", "CogVideoXTransformer3DModel"],
    "vae": ["diffusers", "AutoencoderKLCogVideoX"],
    "text_encoder": ["transformers", "T5EncoderModel"],
    "tokenizer": ["transformers", "T5Tokenizer"],
}


def _ensure_training_memory(torch, model, cfg, device):
    import psutil

    weights = sum(path.stat().st_size for name in ("transformer", "vae", "text_encoder")
                  for path in (model / name).glob("*.safetensors"))
    # Loading may expand half-precision weights and hold CPU copies. Leave room for activations.
    estimated = weights * 3 + cfg["width"] * cfg["height"] * cfg["frames"] * 128 + 384 * 1024 * 1024
    available = psutil.virtual_memory().available
    if device == "cuda":
        if not torch.cuda.is_available():
            raise VideoLoraError("The selected CUDA or ROCm device is unavailable.")
        available = min(available, torch.cuda.mem_get_info()[0])
    elif device == "mps":
        if not torch.backends.mps.is_available():
            raise VideoLoraError("The selected MPS device is unavailable.")
        available = min(available, torch.mps.recommended_max_memory() - torch.mps.current_allocated_memory())
    if not weights or estimated > available:
        raise VideoLoraError("The exact local CogVideoX checkpoint exceeds this worker's estimated memory budget.")


def _load_pipeline(torch, cfg, device):
    import diffusers

    model = Path(cfg["base_model"])
    mode = cfg["mode"]
    manifest = json.loads((model / "model_index.json").read_text(encoding="utf-8"))
    schema = _PIPELINES[mode]
    if (manifest.get("_class_name") != schema
            or any(manifest.get(name) != expected for name, expected in _EXPECTED_COMPONENTS.items())
            or manifest.get("scheduler") not in (["diffusers", "CogVideoXDDIMScheduler"],
                                                  ["diffusers", "CogVideoXDPMScheduler"])):
        raise VideoLoraError("The checkpoint is outside the maintained CogVideoX video mode and component set.")
    _ensure_training_memory(torch, model, cfg, device)
    pipeline_type = getattr(diffusers, schema)
    pipe = pipeline_type.from_pretrained(
        model, local_files_only=True, use_safetensors=True, torch_dtype=torch.float32,
    ).to(device)
    denoiser = pipe.transformer.config
    latent_channels = pipe.vae.config.latent_channels
    expected_channels = latent_channels * (2 if mode == "image-to-video" else 1)
    if (denoiser.in_channels != expected_channels or denoiser.out_channels != latent_channels
            or denoiser.patch_size_t is not None or pipe.scheduler.config.prediction_type != "v_prediction"):
        raise VideoLoraError("The recipe requires the CogVideoX v1 channel layout and velocity schedule.")
    stride = pipe.vae_scale_factor_temporal
    spatial_grid = pipe.vae_scale_factor_spatial * denoiser.patch_size
    if (cfg["frames"] < stride + 1 or (cfg["frames"] - 1) % stride
            or cfg["width"] % spatial_grid or cfg["height"] % spatial_grid
            or (denoiser.use_learned_positional_embeddings and
                (cfg["height"] != pipe.vae_scale_factor_spatial * denoiser.sample_height or
                 cfg["width"] != pipe.vae_scale_factor_spatial * denoiser.sample_width))):
        raise VideoLoraError("Frame count and dimensions must follow the selected checkpoint's temporal and spatial grid.")
    pipe.vae.requires_grad_(False).eval()
    pipe.text_encoder.requires_grad_(False).eval()
    pipe.set_progress_bar_config(disable=True)
    return pipe


def _load_clip(value, cfg):
    import imageio_ffmpeg
    import numpy as np

    path = Path(value)
    with path.open("rb") as stream:
        if stream.read(8)[4:] != b"ftyp":
            raise VideoLoraError("An approved clip is not a local MP4.")
    width, height, count, fps = (cfg[key] for key in ("width", "height", "frames", "fps"))
    transform = f"fps={fps},scale={width}:{height}:force_original_aspect_ratio=increase,crop={width}:{height}"
    frames = imageio_ffmpeg.read_frames(str(path), pix_fmt="rgb24",
        input_params=["-protocol_whitelist", "file,pipe", "-format_whitelist", "mov,mp4,m4a,3gp,3g2,mj2",
                      "-max_pixels", str(cfg["maximum_decoded_pixels"]), "-threads", "1"],
        output_params=["-vf", transform, "-frames:v", str(count), "-threads", "1"])
    try:
        metadata = next(frames)
        input_width, input_height = metadata["source_size"]
        if input_width * input_height > cfg["maximum_decoded_pixels"] or metadata["size"] != (width, height):
            raise VideoLoraError("An approved clip exceeds the input bounds or returned an unexpected frame size.")
        decoded = list(frames)
    finally:
        frames.close()
    if len(decoded) != count:
        raise VideoLoraError("An approved clip does not cover the configured duration at the selected frame rate.")
    return np.frombuffer(b"".join(decoded), dtype=np.uint8).reshape((count, height, width, 3))


def _image(value, cfg):
    from PIL import Image, ImageOps

    with warnings.catch_warnings():
        warnings.simplefilter("error", Image.DecompressionBombWarning)
        with Image.open(value) as opened:
            if (opened.format not in {"PNG", "JPEG"} or getattr(opened, "n_frames", 1) != 1
                    or opened.width * opened.height > cfg["maximum_decoded_pixels"]):
                raise VideoLoraError("An approved conditioning image is not a bounded PNG or JPEG.")
            return ImageOps.fit(ImageOps.exif_transpose(opened).convert("RGB"),
                                (cfg["width"], cfg["height"]), Image.Resampling.BICUBIC)


def _encode(cfg, item, pipe, torch, device, generator):
    import numpy as np

    frames = _load_clip(item["clip"], cfg).astype(np.float32) / 127.5 - 1
    video = torch.from_numpy(frames).permute(3, 0, 1, 2).unsqueeze(0).to(device)
    conditioning = None
    with torch.no_grad():
        encoded = pipe.vae.encode(video).latent_dist.mode() * pipe.vae.config.scaling_factor
        latents = encoded.permute(0, 2, 1, 3, 4)
        if cfg["mode"] == "image-to-video":
            first = np.asarray(_image(item["condition"], cfg), dtype=np.float32) / 127.5 - 1
            image = torch.from_numpy(first).permute(2, 0, 1).unsqueeze(0).unsqueeze(2).to(device)
            sigma = torch.exp(-3.0 + 0.5 * torch.randn((), generator=generator)).to(device)
            pixels = image + torch.randn(image.shape, generator=generator).to(device) * sigma
            initial = pipe.vae.encode(pixels).latent_dist.mode() * pipe.vae.config.scaling_factor
            conditioning = torch.zeros_like(latents)
            conditioning[:, :1] = initial.permute(0, 2, 1, 3, 4)
        text, _ = pipe.encode_prompt(
            prompt=item["caption"], do_classifier_free_guidance=False, device=device,
            max_sequence_length=pipe.transformer.config.max_text_seq_length,
        )
    return latents, conditioning, text


def _objective(pipe, scheduler, torch, inputs, cfg, generator):
    target, condition, text = inputs
    device = target.device
    noise = torch.randn(target.shape, generator=generator).to(device)
    # The released trailing schedule may set terminal alpha to zero.
    timestep = torch.randint(0, scheduler.config.num_train_timesteps, (target.shape[0],),
                             generator=generator).to(device)
    noisy = scheduler.add_noise(target, noise, timestep)
    model_input = noisy if condition is None else torch.cat((noisy, condition), dim=2)
    rotary = (pipe._prepare_rotary_positional_embeddings(cfg["height"], cfg["width"], target.shape[1], device)
              if pipe.transformer.config.use_rotary_positional_embeddings else None)
    prediction = pipe.transformer(hidden_states=model_input, encoder_hidden_states=text, timestep=timestep,
                                  image_rotary_emb=rotary, return_dict=False)[0]
    predicted_clean = scheduler.get_velocity(prediction, noisy, timestep)
    alpha = scheduler.alphas_cumprod.to(device=device)[timestep].view(-1, 1, 1, 1, 1)
    return ((predicted_clean.float() - target.float()).square() / (1 - alpha).clamp_min(1e-8)).mean()


def _train(cfg, torch, pipe, scheduler, device, emit):
    from diffusers.utils import convert_state_dict_to_diffusers
    from peft import LoraConfig, get_peft_model_state_dict

    pipe.transformer.requires_grad_(False).train()
    rank = cfg["lora_rank"]
    pipe.transformer.add_adapter(LoraConfig(
        r=rank, lora_alpha=rank, init_lora_weights="gaussian",
        target_modules=["to_q", "to_k", "to_v", "to_out.0"],
    ))
    adapter = [parameter for parameter in pipe.transformer.parameters() if parameter.requires_grad]
    if not adapter:
        raise VideoLoraError("The selected video transformer exposes no maintained LoRA targets.")
    optimizer = torch.optim.AdamW(adapter, lr=cfg["learning_rate"])
    samples = [sample for sample in cfg["samples"] if not sample["evaluation"]]
    generator = torch.Generator(device="cpu").manual_seed(cfg["seed"])
    for step in range(cfg["max_steps"]):
        inputs = _encode(cfg, samples[step % len(samples)], pipe, torch, device, generator)
        optimizer.zero_grad(set_to_none=True)
        loss = _objective(pipe, scheduler, torch, inputs, cfg, generator)
        if not torch.isfinite(loss).item():
            raise VideoLoraError("The video training loss is not finite.")
        loss.backward()
        torch.nn.utils.clip_grad_norm_(adapter, 1, error_if_nonfinite=True)
        optimizer.step()
        emit("progress", step=step + 1, max_steps=cfg["max_steps"])
    layers = get_peft_model_state_dict(pipe.transformer)
    if (not all(torch.isfinite(value).all().item() for value in layers.values())
            or not any(torch.count_nonzero(value).item() for key, value in layers.items() if ".lora_B." in key)):
        raise VideoLoraError("The worker produced no finite, trained LoRA update.")
    pipe.save_lora_weights(cfg["output_dir"], transformer_lora_layers=convert_state_dict_to_diffusers(layers),
                           safe_serialization=True)
    return {"status": "media_adapter_saved", "last_loss": loss.item(), "observed_steps": cfg["max_steps"],
            "trainable_parameters": sum(parameter.numel() for parameter in adapter)}


def _verify(cfg, torch, pipe, scheduler, device):
    import numpy as np
    from diffusers.utils import export_to_video

    output = Path(cfg["output_dir"])
    adapter = output / "pytorch_lora_weights.safetensors"
    pipe.transformer.eval()
    held_out = [sample for sample in cfg["samples"] if sample["evaluation"]]
    comparisons = [{"seed": cfg["seed"] + index} for index, _ in enumerate(held_out)]
    for arm in ("base", "adapted"):
        if arm == "adapted":
            pipe.load_lora_weights(adapter.parent, weight_name=adapter.name, local_files_only=True, use_safetensors=True)
        for index, sample in enumerate(held_out):
            seed = comparisons[index]["seed"]
            generator = torch.Generator(device="cpu").manual_seed(seed)
            with torch.no_grad():
                inputs = _encode(cfg, sample, pipe, torch, device, generator)
                loss = _objective(pipe, scheduler, torch, inputs, cfg, generator).item()
            kwargs = {"image": _image(sample["condition"], cfg)} if cfg["mode"] == "image-to-video" else {}
            frames = pipe(prompt=sample["caption"], width=cfg["width"], height=cfg["height"], num_frames=cfg["frames"],
                          num_inference_steps=cfg["verification_steps"], guidance_scale=cfg["guidance_scale"],
                          max_sequence_length=pipe.transformer.config.max_text_seq_length,
                          generator=torch.Generator(device="cpu").manual_seed(seed), output_type="np", **kwargs).frames[0]
            if not math.isfinite(loss) or len(frames) != cfg["frames"] or not np.isfinite(frames).all():
                raise VideoLoraError("The reloaded video adapter did not produce bounded finite frames.")
            name = f"{arm}-{index + 1}.mp4"
            export_to_video(list(frames), str(output / name), fps=cfg["fps"])
            pixels = _load_clip(output / name, cfg)
            comparisons[index][arm] = {"video": name, "frame_count": len(pixels),
                                       "decoded_sha256": hashlib.sha256(pixels.tobytes()).hexdigest(),
                                       "denoising_mse": loss}
    if not any(row["base"]["decoded_sha256"] != row["adapted"]["decoded_sha256"] for row in comparisons):
        raise VideoLoraError("The saved adapter did not change any fixed-seed decoded video.")
    with adapter.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    return {"status": "media_adapter_render_verified", "comparisons": comparisons, "adapter_sha256": digest}


def run_video_lora(config_path, verify, emit):
    try:
        try:
            import torch
            import peft  # Probe before loading model weights.
            import imageio_ffmpeg
            import sentencepiece
            from diffusers import CogVideoXDPMScheduler
        except (ImportError, RuntimeError) as error:
            raise VideoLoraError("Install the managed CogVideoX video LoRA companion profile and a compatible PyTorch backend.") from error
        cfg = json.loads(Path(config_path).read_text(encoding="utf-8"))
        device = cfg["device"]
        if device == "auto":
            device = "cuda" if torch.cuda.is_available() else "mps" if torch.backends.mps.is_available() else "cpu"
        if device not in {"cpu", "cuda", "mps"}:
            raise VideoLoraError("The video trainer supports only CPU, CUDA/ROCm, or MPS.")
        torch.manual_seed(cfg["seed"])
        pipe = _load_pipeline(torch, cfg, device)
        caption_limit = pipe.transformer.config.max_text_seq_length
        if any(len(pipe.tokenizer(sample["caption"], truncation=False, verbose=False).input_ids) > caption_limit
               for sample in cfg["samples"]):
            raise VideoLoraError("An approved caption exceeds the exact CogVideoX checkpoint token limit.")
        scheduler = CogVideoXDPMScheduler.from_config(pipe.scheduler.config)
        emit("loading", stage=f"CogVideoX {cfg['mode']} LoRA")
        result = _verify(cfg, torch, pipe, scheduler, device) if verify else _train(cfg, torch, pipe, scheduler, device, emit)
        runtime = {name: version(name) for name in ("torch", "diffusers", "transformers", "peft",
                                                     "accelerate", "safetensors", "imageio-ffmpeg", "sentencepiece")}
        emit("result", **result, mode=cfg["mode"],
             runtime={"device": device, "python": sys.version.split()[0], "packages": runtime})
        return 0
    except VideoLoraError as error:
        emit("error", error=str(error), remedy="Review the approved CogVideoX model, inputs and runtime profile.")
    except Exception as error:
        emit("error", error=f"The offline CogVideoX worker stopped with {type(error).__name__}.",
             remedy="Check the supported model components, local media and managed runtime versions.")
    return 1
