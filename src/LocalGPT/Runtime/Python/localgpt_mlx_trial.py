"""One local MLX review or comparison. Input and output use the parent process pipes only."""
import hashlib
from importlib.metadata import version
import json
import os
from pathlib import Path
import sys


def require(condition):
    if not condition:
        raise ValueError("Invalid trial input.")


def stamp(file):
    info = file.stat()
    return info.st_dev, info.st_ino, info.st_size, info.st_mtime_ns, info.st_ctime_ns


def check_files(base, folder, request):
    source = request["source"]
    require(base.is_absolute() and folder.is_absolute() and folder.name == request["package"])
    require(not base.is_symlink() and not folder.is_symlink())
    require({p.name for p in folder.iterdir()} == {"manifest.json", "adapter_config.json", "adapters.safetensors"})
    manifest = folder / "manifest.json"
    require(not manifest.is_symlink() and manifest.stat().st_size <= 16384)
    raw = manifest.read_bytes()
    require(hashlib.sha256(raw).hexdigest().upper() == request["package"])
    package = json.loads(raw)
    require(package["schema"] == 2 and package["source"]["format"] == "mlx" and
            package["checkpoint"] == source["checkpoint"] and package["files"] == source["files"])

    tracked = {base: stamp(base), folder: stamp(folder), manifest: stamp(manifest)}
    for root, parts in ((base, source["baseFiles"]), (folder, source["files"])):
        for part in parts:
            file = root / part["name"]
            require(file.is_relative_to(root) and ".." not in file.parts and file.is_file() and not file.is_symlink())
            before = stamp(file)
            require(before[2] == part["bytes"])
            with file.open("rb") as stream:
                require(hashlib.file_digest(stream, "sha256").hexdigest().upper() == part["sha256"])
            tracked[file] = before
    for name in ("config.json", "tokenizer.json", "tokenizer_config.json"):
        require(base / name in tracked)
    weights = list(base.glob("model*.safetensors"))
    require(weights and all(file in tracked for file in weights))
    # Refuse templates or tokenizer files added while the .NET receipt was in transit.
    for directory in (base, base / "chat_templates"):
        if directory.is_dir():
            require(not directory.is_symlink())
            tracked[directory] = stamp(directory)
            for entry in directory.iterdir():
                if entry.suffix.lower() in {".json", ".jinja", ".jinja2", ".model", ".bpe", ".vocab",
                                            ".txt", ".spm", ".tiktoken", ".safetensors"}:
                    require(entry in tracked)
    require(all(stamp(file) == before for file, before in tracked.items()))
    return tracked


def generate(model, tokenizer, ids, mx):
    from mlx_lm.models.cache import make_prompt_cache

    # Start with a new cache on each arm so no base activations reach the adapter.
    cache = make_prompt_cache(model)
    generated = []
    step = ids
    for _ in range(32):
        logits = model(mx.array([step]), cache=cache)[0, -1]
        require(mx.all(mx.isfinite(logits)).item())
        token = mx.argmax(logits).item()
        if token in tokenizer.eos_token_ids:
            break
        generated.append(token)
        step = [token]
    text = tokenizer.decode(generated, skip_special_tokens=True)
    require(len(text) <= 512)
    return text


def apply_adapter(model, folder, settings, mx):
    from mlx.utils import tree_flatten
    from mlx_lm.tuner.utils import linear_to_lora_layers

    # Only use the reviewed inference settings. Trainer configurations can refer to private paths.
    require(settings["fine_tune_type"] == "lora")
    linear_to_lora_layers(model, settings["num_layers"], settings["lora_parameters"], use_dora=False)
    parameters = {name: tensor for name, tensor in tree_flatten(model.parameters())
                  if name.endswith((".lora_a", ".lora_b"))}
    weights = mx.load(str(folder / "adapters.safetensors"))
    require(parameters and parameters.keys() == weights.keys())
    for name, tensor in weights.items():
        require(parameters[name].shape == tensor.shape and mx.all(mx.isfinite(tensor)).item())
    model.load_weights(list(weights.items()), strict=False)
    model.eval()


def trial(request):
    require(os.environ.get("HF_HUB_OFFLINE") == os.environ.get("TRANSFORMERS_OFFLINE") == "1")
    source = request["source"]
    base, folder = Path(source["basePath"]), Path(source["folder"])
    tracked = check_files(base, folder, request)
    require(not any(c in str(base) for c in "*?["))
    import mlx.core as mx
    from mlx_lm.utils import load_config, load_model, load_tokenizer

    mx.set_default_device(mx.cpu)
    config = load_config(base)
    require(config.get("model_type") == "qwen2" and not config.get("model_file") and not config.get("auto_map"))
    tokenizer = load_tokenizer(base, {"local_files_only": True, "trust_remote_code": False},
                               eos_token_ids=config.get("eos_token_id"))
    ids = list(tokenizer.apply_chat_template([dict(role="user", content=request["prompt"])],
                                             tokenize=True, add_generation_prompt=True, return_dict=False))
    require(0 < len(ids) <= 512 and len(ids) + 32 <= config.get("max_position_embeddings", 4096))
    identity = [request["package"], source["checkpoint"], ids, sorted(tokenizer.eos_token_ids),
                [version(name) for name in ("mlx", "mlx-lm", "transformers", "tokenizers", "jinja2")]]
    digest = hashlib.sha256(json.dumps(identity, separators=(",", ":")).encode()).hexdigest().upper()
    result = dict(signature=digest, count=len(ids))
    if request["expected"] is not None:
        require(digest == request["expected"] and len(ids) == request["count"])
        model, _ = load_model(base, trust_remote_code=False)
        model.eval()
        result["original"] = generate(model, tokenizer, ids, mx)
        apply_adapter(model, folder, source["settings"], mx)
        result["withAdapter"] = generate(model, tokenizer, ids, mx)
    require(all(stamp(file) == before for file, before in tracked.items()))
    return result


if __name__ == "__main__":
    try:
        payload = sys.stdin.buffer.read(4 * 1024 * 1024 + 1)
        require(len(payload) <= 4 * 1024 * 1024)
        print(json.dumps(trial(json.loads(payload)), ensure_ascii=True))
    except Exception:
        # Never echo model contents, worker paths or a private prompt.
        sys.exit(1)
