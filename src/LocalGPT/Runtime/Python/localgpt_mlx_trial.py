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


def check_files(base, source):
    layers = source["layers"]
    require(base.is_absolute() and not base.is_symlink() and 1 <= len(layers) <= 2)
    require(len({layer["id"] for layer in layers}) == len(layers))
    tracked = {base: stamp(base)}

    def verify(root, parts):
        for part in parts:
            file = root / part["name"]
            require(file.is_relative_to(root) and ".." not in file.parts and file.is_file() and not file.is_symlink())
            before = stamp(file)
            require(before[2] == part["bytes"])
            with file.open("rb") as stream:
                require(hashlib.file_digest(stream, "sha256").hexdigest().upper() == part["sha256"])
            tracked[file] = before

    for layer in layers:
        folder = Path(layer["folder"])
        require(folder.is_absolute() and not folder.is_symlink() and folder.name == layer["id"])
        tracked[folder] = stamp(folder)
        require({p.name for p in folder.iterdir()} == {"manifest.json", "adapter_config.json", "adapters.safetensors"})
        manifest = folder / "manifest.json"
        require(not manifest.is_symlink() and manifest.stat().st_size <= 16384)
        tracked[manifest] = stamp(manifest)
        raw = manifest.read_bytes()
        require(hashlib.sha256(raw).hexdigest().upper() == layer["id"])
        package = json.loads(raw)
        require(package["schema"] == 2 and package["source"]["format"] == "mlx" and
                package["checkpoint"] == source["checkpoint"] and package["files"] == layer["files"])
        require([part["name"] for part in layer["files"]] == ["adapter_config.json", "adapters.safetensors"])
        verify(folder, layer["files"])

    verify(base, source["baseFiles"])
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


def check_pair(base, layers, config):
    from safetensors import safe_open

    # Compare header shapes before admission to generation. No model or adapter tensors are loaded for review.
    require(not config.get("quantization") and not config.get("quantization_config"))
    require(layers[0]["files"][1]["sha256"] != layers[1]["files"][1]["sha256"])
    depth = config["num_hidden_layers"]
    count = layers[0]["settings"]["num_layers"]
    require(count == -1 or 1 <= count <= depth)
    start = 0 if count == -1 else depth - count
    projections = {}
    for shard in base.glob("model*.safetensors"):
        with safe_open(str(shard), framework="numpy") as tensors:
            for name in tensors.keys():
                if not name.startswith("model.layers.") or not name.endswith(".weight"):
                    continue
                _, _, index, key = name.removesuffix(".weight").split(".", 3)
                weight = tensors.get_slice(name)
                shape = weight.get_shape()
                if start <= int(index) < depth and len(shape) == 2:
                    require(name not in projections and weight.get_dtype() in {"F32", "F16", "BF16"})
                    projections[name] = (key, shape)
    signatures = []
    total = 0
    for layer in layers:
        settings = layer["settings"]
        params = settings["lora_parameters"]
        require(settings["num_layers"] == count and settings["fine_tune_type"] == "lora")
        rank = params["rank"]
        total += rank
        require(0 < rank <= total <= 1024 and 0 < params["scale"] < float("inf"))
        selected = set(params.get("keys") or [key for key, _ in projections.values()])
        require(selected and selected <= {key for key, _ in projections.values()})
        expected = {}
        for name, (key, (rows, cols)) in projections.items():
            if key in selected:
                target = name.removesuffix(".weight")
                expected[target + ".lora_a"] = [cols, rank]
                expected[target + ".lora_b"] = [rank, rows]
        with safe_open(str(Path(layer["folder"]) / "adapters.safetensors"), framework="numpy") as tensors:
            require(expected and set(tensors.keys()) == expected.keys())
            for key, shape in expected.items():
                require(tensors.get_slice(key).get_shape() == shape)
            signatures.append({key: tensors.get_slice(key).get_dtype() for key in expected})
    require(signatures[0] == signatures[1])


def apply_adapters(model, layers, mx):
    from mlx.utils import tree_flatten
    from mlx_lm.tuner.utils import linear_to_lora_layers

    # Only use reviewed inference settings. Trainer configurations can refer to private paths.
    settings = layers[0]["settings"]
    require(settings["fine_tune_type"] == "lora")
    options = [layer["settings"]["lora_parameters"] for layer in layers]
    params = options[0] if len(layers) == 1 else dict(options[0], rank=sum(p["rank"] for p in options), scale=1)
    linear_to_lora_layers(model, settings["num_layers"], params, use_dora=False)
    parameters = {name: tensor for name, tensor in tree_flatten(model.parameters())
                  if name.endswith((".lora_a", ".lora_b"))}
    inputs = [mx.load(str(Path(layer["folder"]) / "adapters.safetensors")) for layer in layers]
    require(parameters and all(weights.keys() == parameters.keys() for weights in inputs))
    updates = []
    for name, target in parameters.items():
        parts = [weights[name] for weights in inputs]
        if len(parts) == 1:
            tensor = parts[0]
        elif name.endswith(".lora_a"):
            tensor = mx.concatenate(parts, axis=1)
        else:
            # The block product adds the individual deltas without cross terms or an on-disk merge.
            tensor = mx.concatenate([p["scale"] * part for p, part in zip(options, parts)], axis=0)
        require(tensor.shape == target.shape and mx.all(mx.isfinite(tensor)).item())
        updates.append((name, tensor))
    model.load_weights(updates, strict=False)
    model.eval()


def trial(request):
    require(os.environ.get("HF_HUB_OFFLINE") == os.environ.get("TRANSFORMERS_OFFLINE") == "1")
    source = request["source"]
    base, layers = Path(source["basePath"]), source["layers"]
    tracked = check_files(base, source)
    require(not any(c in str(base) for c in "*?["))
    import mlx.core as mx
    from mlx_lm.utils import load_config, load_model, load_tokenizer

    mx.set_default_device(mx.cpu)
    config = load_config(base)
    require(config.get("model_type") == "qwen2" and not config.get("model_file") and not config.get("auto_map"))
    if len(layers) == 2:
        check_pair(base, layers, config)
    tokenizer = load_tokenizer(base, {"local_files_only": True, "trust_remote_code": False},
                               eos_token_ids=config.get("eos_token_id"))
    ids = list(tokenizer.apply_chat_template([dict(role="user", content=request["prompt"])],
                                             tokenize=True, add_generation_prompt=True, return_dict=False))
    require(0 < len(ids) <= 512 and len(ids) + 32 <= config.get("max_position_embeddings", 4096))
    selection = [[layer["id"], layer["settings"]] for layer in layers]
    identity = [request["installation"], selection, source["checkpoint"], ids, sorted(tokenizer.eos_token_ids),
                [version(name) for name in ("mlx", "mlx-lm", "transformers", "tokenizers", "jinja2")]]
    digest = hashlib.sha256(json.dumps(identity, separators=(",", ":")).encode()).hexdigest().upper()
    result = dict(signature=digest, count=len(ids))
    if request["expected"] is not None:
        require(digest == request["expected"] and len(ids) == request["count"])
        model, _ = load_model(base, trust_remote_code=False)
        model.eval()
        result["original"] = generate(model, tokenizer, ids, mx)
        apply_adapters(model, layers, mx)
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
