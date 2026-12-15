"""Apple silicon backend for the offline text comparison worker."""
import hashlib
from importlib.metadata import version
import json
from pathlib import Path


def require(condition):
    if not condition:
        raise ValueError("Invalid trial input.")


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
    source = request["source"]
    base, layers = Path(source["basePath"]), source["layers"]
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
    identity = ["mlx-qwen2-cpu-v2", request["installation"], selection, source["checkpoint"], ids, sorted(tokenizer.eos_token_ids),
                [version(name) for name in ("mlx", "mlx-lm", "transformers", "tokenizers", "jinja2")]]
    digest = hashlib.sha256(json.dumps(identity, separators=(",", ":")).encode()).hexdigest().upper()
    result = dict(signature=digest, count=len(ids))
    if request["expected"] is not None:
        require(digest == request["expected"] and len(ids) == request["count"])
        model, _ = load_model(base, trust_remote_code=False)
        model.eval()
        result["original"] = generate(model, tokenizer, ids, mx)
        if len(layers) == 2:
            # MLX replaces the base projections with LoRA wrappers. Restore the original
            # modules between selections without copying or reloading the checkpoint.
            original = model.leaf_modules()
            for key, layer in zip(("firstOnly", "secondOnly"), layers, strict=True):
                apply_adapters(model, [layer], mx)
                result[key] = generate(model, tokenizer, ids, mx)
                model.update_modules(original)
        apply_adapters(model, layers, mx)
        result["withAdapter"] = generate(model, tokenizer, ids, mx)
    return result
