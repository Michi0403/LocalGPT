"""Offline Stable Diffusion UNet LoRA training and independent render verification."""

import hashlib
from importlib.metadata import version
import json
from pathlib import Path
import sys
import warnings


class ImageLoraError(Exception):
    """The image training worker may disclose this bounded diagnostic."""


def _device(torch, requested):
    if requested == "auto":
        requested = "cuda" if torch.cuda.is_available() else "mps" if torch.backends.mps.is_available() else "cpu"
    if requested not in {"cpu", "cuda", "mps"}:
        raise ImageLoraError("The image trainer supports CPU, CUDA/ROCm, or MPS.")
    if (requested == "cuda" and not torch.cuda.is_available()
            or requested == "mps" and not torch.backends.mps.is_available()):
        raise ImageLoraError("The selected PyTorch training device is not available.")
    return requested


def _load_pipeline(torch, cfg, device):
    from diffusers import StableDiffusionPipeline, UNet2DConditionModel

    root = Path(cfg["base_model"])
    metadata = json.loads((root / "model_index.json").read_text(encoding="utf-8"))
    required = {
        "unet": ["diffusers", "UNet2DConditionModel"],
        "vae": ["diffusers", "AutoencoderKL"],
        "text_encoder": ["transformers", "CLIPTextModel"],
        "tokenizer": ["transformers", "CLIPTokenizer"],
    }
    optional = {
        "safety_checker": (["stable_diffusion", "StableDiffusionSafetyChecker"], [None, None]),
        "feature_extractor": (["transformers", "CLIPImageProcessor"], ["transformers", "CLIPFeatureExtractor"], [None, None]),
        "image_encoder": ([None, None],),
    }
    supported_schedulers = {"PNDMScheduler", "DDIMScheduler", "LMSDiscreteScheduler", "EulerDiscreteScheduler",
                            "EulerAncestralDiscreteScheduler", "DPMSolverMultistepScheduler"}
    scheduler = metadata.get("scheduler")
    if (metadata.get("_class_name") != "StableDiffusionPipeline"
            or any(metadata.get(name) != expected for name, expected in required.items())
            or any(name in metadata and metadata[name] not in choices for name, choices in optional.items())
            or not isinstance(scheduler, list) or len(scheduler) != 2 or scheduler[0] != "diffusers"
            or scheduler[1] not in supported_schedulers):
        raise ImageLoraError("Only the maintained local StableDiffusionPipeline configuration with a Diffusers conditional UNet is supported.")
    pipe = StableDiffusionPipeline.from_pretrained(
        root, torch_dtype=torch.float32, local_files_only=True, use_safetensors=True,
    ).to(device)
    if type(pipe.unet) is not UNet2DConditionModel:
        raise ImageLoraError("The loaded denoiser is outside the maintained image training architecture.")
    return pipe


def _sample_inputs(cfg, sample, pipe, torch, device):
    import numpy as np
    from PIL import Image, ImageOps

    with warnings.catch_warnings():
        warnings.simplefilter("error", Image.DecompressionBombWarning)
        with Image.open(sample["image"]) as opened:
            if (opened.format not in {"PNG", "JPEG"} or getattr(opened, "n_frames", 1) != 1
                    or opened.width * opened.height > cfg["maximum_decoded_pixels"]):
                raise ImageLoraError("An approved image is not a bounded single-frame PNG or JPEG.")
            image = ImageOps.fit(ImageOps.exif_transpose(opened).convert("RGB"),
                                 (cfg["resolution"], cfg["resolution"]), Image.Resampling.BICUBIC)
        pixels = torch.from_numpy(np.asarray(image, dtype=np.float32) / 127.5 - 1)
    pixels = pixels.permute(2, 0, 1).unsqueeze(0).to(device)
    tokens = pipe.tokenizer(
        sample["caption"], padding="max_length", max_length=pipe.tokenizer.model_max_length,
        truncation=True, return_tensors="pt",
    ).input_ids.to(device)
    with torch.no_grad():
        encoded = pipe.vae.encode(pixels).latent_dist.mode() * pipe.vae.config.scaling_factor
        conditioning = pipe.text_encoder(tokens)[0]
    return encoded, conditioning


def _objective(pipe, scheduler, torch, inputs, generator):
    latent, conditioning = inputs
    noise = torch.randn(latent.shape, generator=generator, dtype=latent.dtype).to(latent.device)
    timestep = torch.randint(scheduler.config.num_train_timesteps, (latent.shape[0],),
                             generator=generator).to(latent.device)
    noisy = scheduler.add_noise(latent, noise, timestep)
    target = noise if scheduler.config.prediction_type == "epsilon" else scheduler.get_velocity(latent, noise, timestep)
    predicted = pipe.unet(noisy, timestep, conditioning).sample
    return torch.nn.functional.mse_loss(predicted.float(), target.float())


def _train(cfg, torch, pipe, scheduler, device, emit):
    from diffusers.utils import convert_state_dict_to_diffusers
    from peft import LoraConfig, get_peft_model_state_dict

    pipe.vae.requires_grad_(False).eval()
    pipe.text_encoder.requires_grad_(False).eval()
    pipe.unet.requires_grad_(False).train()
    rank = cfg["lora_rank"]
    pipe.unet.add_adapter(LoraConfig(
        r=rank, lora_alpha=rank, init_lora_weights="gaussian",
        target_modules=["to_q", "to_k", "to_v", "to_out.0"],
    ))
    adapter_parameters = [parameter for parameter in pipe.unet.parameters() if parameter.requires_grad]
    if not adapter_parameters:
        raise ImageLoraError("The selected UNet exposes no compatible LoRA modules.")
    optimizer = torch.optim.AdamW(adapter_parameters, lr=cfg["learning_rate"])
    samples = [sample for sample in cfg["samples"] if not sample["evaluation"]]
    generator = torch.Generator(device="cpu").manual_seed(cfg["seed"])
    for step in range(cfg["max_steps"]):
        inputs = _sample_inputs(cfg, samples[step % len(samples)], pipe, torch, device)
        optimizer.zero_grad(set_to_none=True)
        loss = _objective(pipe, scheduler, torch, inputs, generator)
        if not torch.isfinite(loss).item():
            raise ImageLoraError("The training loss is not finite.")
        loss.backward()
        optimizer.step()
        emit("progress", step=step + 1, max_steps=cfg["max_steps"])
    state = get_peft_model_state_dict(pipe.unet)
    trained = [value for name, value in state.items() if ".lora_B." in name]
    if not trained or not all(torch.isfinite(value).all().item() for value in state.values()) or not any(
            torch.count_nonzero(value).item() for value in trained):
        raise ImageLoraError("Training did not produce finite, nonzero LoRA updates.")
    pipe.save_lora_weights(
        cfg["output_dir"], unet_lora_layers=convert_state_dict_to_diffusers(state),
        safe_serialization=True,
    )
    return {"status": "media_adapter_saved", "last_loss": loss.item(),
            "observed_steps": cfg["max_steps"], "trainable_parameters": sum(p.numel() for p in adapter_parameters)}


def _verify(cfg, torch, pipe, scheduler, device):
    import math

    output = Path(cfg["output_dir"])
    adapter = output / "pytorch_lora_weights.safetensors"
    if not adapter.is_file():
        raise ImageLoraError("The trained safetensors adapter is missing.")
    pipe.vae.eval()
    pipe.text_encoder.eval()
    pipe.unet.eval()
    cases = [sample for sample in cfg["samples"] if sample["evaluation"]]
    comparisons = [{"seed": cfg["seed"] + index} for index, _ in enumerate(cases)]
    # Keep baseline and reloaded-adapter arms separate on the same freshly loaded checkpoint.
    for arm in ("base", "adapted"):
        if arm == "adapted":
            pipe.load_lora_weights(output, weight_name=adapter.name, local_files_only=True, use_safetensors=True)
        for index, sample in enumerate(cases):
            seed = comparisons[index]["seed"]
            generator = torch.Generator(device="cpu").manual_seed(seed)
            with torch.no_grad():
                inputs = _sample_inputs(cfg, sample, pipe, torch, device)
                loss = _objective(pipe, scheduler, torch, inputs, generator).item()
                if not math.isfinite(loss):
                    raise ImageLoraError("The held-out denoising score is not finite.")
            result = pipe(
                prompt=sample["caption"], width=cfg["resolution"], height=cfg["resolution"],
                guidance_scale=cfg["guidance_scale"], num_inference_steps=cfg["verification_steps"],
                generator=torch.Generator(device="cpu").manual_seed(seed),
            )
            if result.nsfw_content_detected and any(result.nsfw_content_detected):
                raise ImageLoraError("The inference safety checker withheld a verification image.")
            image = result.images[0].convert("RGB")
            name = f"{arm}-{index + 1}.png"
            image.save(output / name, format="PNG")
            comparisons[index][arm] = {"image": name, "pixel_sha256": hashlib.sha256(image.tobytes()).hexdigest(),
                                       "denoising_mse": loss}
    if not any(row["base"]["pixel_sha256"] != row["adapted"]["pixel_sha256"] for row in comparisons):
        raise ImageLoraError("The reloaded adapter did not change any fixed-seed verification image.")
    with adapter.open("rb") as stream:
        adapter_sha256 = hashlib.file_digest(stream, "sha256").hexdigest()
    return {"status": "media_adapter_render_verified", "comparisons": comparisons,
            "adapter_sha256": adapter_sha256}


def run_image_lora(config_path, verify, emit):
    try:
        try:
            import torch
            from diffusers import DDPMScheduler
            import peft  # Probe before loading model weights.
        except (ImportError, RuntimeError) as error:
            raise ImageLoraError(
                "Install compatible PyTorch, Diffusers, Transformers, PEFT, Accelerate, safetensors and Pillow "
                "in the managed Python environment, then retry image LoRA."
            ) from error
        cfg = json.loads(Path(config_path).read_text(encoding="utf-8"))
        device = _device(torch, cfg["device"])
        torch.manual_seed(cfg["seed"])
        pipe = _load_pipeline(torch, cfg, device)
        pipe.set_progress_bar_config(disable=True)
        scheduler = DDPMScheduler.from_config(pipe.scheduler.config)
        if scheduler.config.prediction_type not in {"epsilon", "v_prediction"}:
            raise ImageLoraError("The checkpoint's prediction objective is outside the supported epsilon and velocity modes.")
        emit("loading", stage="Stable Diffusion UNet LoRA")
        result = _verify(cfg, torch, pipe, scheduler, device) if verify else _train(cfg, torch, pipe, scheduler, device, emit)
        runtime = {name: version(name) for name in ("torch", "diffusers", "transformers", "peft",
                                                     "accelerate", "safetensors", "pillow")}
        emit("result", **result, runtime={"device": device, "python": sys.version.split()[0], "packages": runtime})
        return 0
    except ImageLoraError as error:
        emit("error", kind="image_lora_refused", error=str(error), remedy="Review the approved request and managed runtime.")
    except Exception as error:
        emit("error", kind=type(error).__name__, error=f"The offline Stable Diffusion worker stopped with {type(error).__name__}.",
             remedy="Check the supported checkpoint architecture, local safetensors and managed dependency versions.")
    return 1
