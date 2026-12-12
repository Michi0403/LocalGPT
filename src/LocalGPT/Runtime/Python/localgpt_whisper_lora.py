"""Offline CPU LoRA training and independent reload for the pinned multilingual Whisper Tiny checkpoint."""

from __future__ import annotations

import hashlib
import io
import json
import math
import re
import sys
import unicodedata
import wave
from importlib.metadata import version
from pathlib import Path


class WhisperLoraError(Exception):
    pass


def _sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def _load_base(cfg):
    from transformers import WhisperForConditionalGeneration, WhisperProcessor

    base = Path(cfg["base_model"])
    if _sha256(base / "model.safetensors") != cfg["base_weights_sha256"].lower():
        raise WhisperLoraError("The local safetensors bytes differ from the approved Whisper checkpoint.")
    model = WhisperForConditionalGeneration.from_pretrained(base, use_safetensors=True, local_files_only=True)
    if model.config.model_type != "whisper" or not getattr(model.generation_config, "is_multilingual", False):
        raise WhisperLoraError("This recipe requires the maintained multilingual Whisper checkpoint.")
    processor = WhisperProcessor.from_pretrained(base, local_files_only=True)
    processor.tokenizer.set_prefix_tokens(language=cfg["language"], task="transcribe")
    return model, processor


def _build_inputs(cfg, sample, model, processor):
    import numpy as np

    path = Path(sample["audio"])
    with path.open("rb") as stream:
        data = stream.read(cfg["maximum_audio_bytes"] + 1)
    if len(data) > cfg["maximum_audio_bytes"] or hashlib.sha256(data).hexdigest() != sample["sha256"].lower():
        raise WhisperLoraError("An approved audio file changed before processing.")
    with wave.open(io.BytesIO(data), "rb") as stream:
        sample_rate = stream.getframerate()
        frames = stream.getnframes()
        if (sample_rate, stream.getnchannels(), stream.getsampwidth()) != (16000, 1, 2):
            raise WhisperLoraError("Approved audio files must be 16 kHz mono 16-bit PCM WAV.")
        if frames <= 0 or frames > sample_rate * cfg["maximum_clip_seconds"]:
            raise WhisperLoraError("An approved audio file is outside the configured duration limit.")
        pcm = stream.readframes(frames)
    if len(pcm) != frames * 2:
        raise WhisperLoraError("An approved audio file contains truncated PCM data.")
    waveform = np.frombuffer(pcm, dtype=np.int16).astype(np.float32)
    waveform /= 32768
    features = processor.feature_extractor(waveform, sampling_rate=sample_rate, return_tensors="pt",
                                           return_attention_mask=True)
    labels = processor.tokenizer(sample["transcript"], return_tensors="pt").input_ids
    if labels[0, 0].item() == model.config.decoder_start_token_id:
        labels = labels[:, 1:]
    if labels.size(1) < 1 or labels.size(1) >= model.config.max_target_positions:
        raise WhisperLoraError("An approved transcript is outside the model's target sequence bounds.")
    return features, labels


def _train(cfg, model, processor, train, torch, emit):
    from peft import LoraConfig, get_peft_model, get_peft_model_state_dict

    model.requires_grad_(False)
    rank = cfg["lora_rank"]
    model = get_peft_model(model, LoraConfig(r=rank, lora_alpha=rank, target_modules=["q_proj", "v_proj"]))
    model.peft_config["default"].base_model_name_or_path = cfg["model_id"]
    model.train()
    trainable = [parameter for parameter in model.parameters() if parameter.requires_grad]
    if not trainable:
        raise WhisperLoraError("The checkpoint exposes no trainable attention adapters.")
    optimizer = torch.optim.AdamW(trainable, lr=cfg["learning_rate"])
    for step in range(cfg["max_steps"]):
        features, labels = _build_inputs(cfg, train[step % len(train)], model, processor)
        optimizer.zero_grad(set_to_none=True)
        loss = model(**features, labels=labels, use_cache=False).loss
        if not torch.isfinite(loss).item():
            raise WhisperLoraError("The Whisper training loss is not finite.")
        loss.backward()
        optimizer.step()
        emit("progress", step=step + 1, max_steps=cfg["max_steps"])
    state = get_peft_model_state_dict(model)
    updates = [value for name, value in state.items() if ".lora_B." in name]
    if not updates or not all(torch.isfinite(value).all().item() for value in state.values()) or not any(
            torch.count_nonzero(value).item() for value in updates):
        raise WhisperLoraError("Training did not produce finite, nonzero Whisper LoRA updates.")
    output = Path(cfg["output_dir"])
    output.mkdir(exist_ok=False)
    model.save_pretrained(output, safe_serialization=True, save_embedding_layers=False)
    return {"status": "whisper_adapter_saved", "observed_steps": cfg["max_steps"],
            "last_loss": loss.item(), "trainable_parameters": sum(parameter.numel() for parameter in trainable)}


def _words(text):
    normalized = unicodedata.normalize("NFKC", text).casefold()
    return re.findall(r"[^\W_]+(?:['’][^\W_]+)*", normalized)


def _validate_transcript_split(train, held_out):
    # Compare exactly what the word-error scorer will see, before loading weights or optimizing.
    seen = set()
    for sample in train:
        words = tuple(_words(sample["transcript"]))
        if not words:
            raise WhisperLoraError("Each training transcript needs at least one scorable word.")
        seen.add(words)
    for sample in held_out:
        words = tuple(_words(sample["transcript"]))
        if not words:
            raise WhisperLoraError("Each held-out transcript needs at least one scorable word.")
        if words in seen:
            raise WhisperLoraError("Training and held-out transcripts match after word-error normalization.")


def _edit_distance(reference, prediction):
    row = list(range(len(prediction) + 1))
    for index, word in enumerate(reference, start=1):
        next_row = [index]
        for column, candidate in enumerate(prediction, start=1):
            next_row.append(min(row[column - 1] + (word != candidate), row[column] + 1, next_row[-1] + 1))
        row = next_row
    return row[-1]


def _evaluate(cfg, model, processor, held_out, torch):
    model.eval()
    losses, word_errors, reference_words = [], 0, 0
    with torch.inference_mode():
        for sample in held_out:
            features, labels = _build_inputs(cfg, sample, model, processor)
            loss = model(**features, labels=labels, use_cache=False).loss.item()
            if not math.isfinite(loss):
                raise WhisperLoraError("The held-out loss is not finite.")
            losses.append(loss)
            tokens = model.generate(**features, language=cfg["language"], task="transcribe",
                                    max_new_tokens=cfg["maximum_new_tokens"], do_sample=False)
            prediction, = processor.batch_decode(tokens, skip_special_tokens=True)
            reference = _words(sample["transcript"])
            word_errors += _edit_distance(reference, _words(prediction))
            reference_words += len(reference)
    if not reference_words:
        raise WhisperLoraError("Held-out transcripts require reference words for evaluation.")
    return {"examples": len(held_out), "reference_words": reference_words, "word_errors": word_errors,
            "word_error_rate": word_errors / reference_words, "mean_loss": sum(losses) / len(losses)}


def _verify(cfg, model, processor, held_out, torch):
    from peft import PeftModel

    output = Path(cfg["output_dir"])
    adapter = output / "adapter_model.safetensors"
    sha = _sha256(adapter)
    baseline = _evaluate(cfg, model, processor, held_out, torch)
    adapted = PeftModel.from_pretrained(model, output, is_trainable=False, local_files_only=True)
    evaluation = _evaluate(cfg, adapted, processor, held_out, torch)
    if _sha256(adapter) != sha:
        raise WhisperLoraError("The saved Whisper adapter changed during held-out verification.")
    return {"status": "whisper_adapter_reload_verified", "adapter_sha256": sha, "baseline": baseline,
            "adapted": evaluation, "quality": "unqualified"}


def run_whisper_lora(config_path, verify, emit):
    try:
        cfg = json.loads(Path(config_path).read_text(encoding="utf-8"))
        train = [sample for sample in cfg["samples"] if not sample["evaluation"]]
        held_out = [sample for sample in cfg["samples"] if sample["evaluation"]]
        if len(train) < 2 or not held_out or cfg["max_steps"] < len(train):
            raise WhisperLoraError("Use at least two training pairs, a held-out pair, and a sufficient step budget.")
        _validate_transcript_split(train, held_out)
        import torch

        torch.manual_seed(cfg["seed"])
        torch.set_num_threads(cfg["cpu_threads"])
        model, processor = _load_base(cfg)
        emit("loading", stage="Multilingual Whisper attention LoRA")
        result = _verify(cfg, model, processor, held_out, torch) if verify else _train(
            cfg, model, processor, train, torch, emit)
        packages = {name: version(name) for name in ("torch", "transformers", "peft", "safetensors")}
        emit("result", **result, runtime={"device": "cpu", "python": sys.version.split()[0], "packages": packages})
        return 0
    except WhisperLoraError as error:
        emit("error", kind="whisper_lora_refused", error=str(error), remedy="Review the approved WAV and transcript pairs.")
    except Exception as error:
        emit("error", kind=type(error).__name__, error=f"The offline Whisper worker stopped with {type(error).__name__}.",
             remedy="Check the pinned local safetensors and managed PyTorch, Transformers and PEFT versions.")
    return 1
