"""Offline, single-checkpoint Qwen2 PEFT comparison. Accept only the reviewed inference settings."""
import hashlib
from importlib.metadata import version
import json
import math
from pathlib import Path

import peft
from safetensors import safe_open
from safetensors.torch import load_file
import torch
from transformers import Qwen2Config, Qwen2ForCausalLM, Qwen2Tokenizer


def require(condition):
    if not condition:
        raise ValueError("Incompatible local PEFT selection.")


def header(file):
    with safe_open(str(file), framework="pt", device="cpu") as tensors:
        result = {}
        for name in tensors.keys():
            tensor = tensors.get_slice(name)
            require(tensor.get_dtype() in {"F16", "BF16", "F32"})
            result[name] = tuple(tensor.get_shape())
        return result


def review_base(base):
    path = base / "config.json"
    require(path.stat().st_size <= 131072 and (base / "model.safetensors").is_file())
    require(len(list(base.glob("model*.safetensors"))) == 1 and not (base / "adapter_config.json").exists())
    raw = json.loads(path.read_bytes())
    require(raw.get("model_type") == "qwen2" and not any(raw.get(name) for name in (
        "auto_map", "model_file", "quantization_config", "quantization", "custom_pipelines", "use_kernels")))
    for name, limit in (("num_hidden_layers", 64), ("hidden_size", 8192), ("intermediate_size", 65536),
                        ("vocab_size", 262144), ("num_attention_heads", 128), ("num_key_value_heads", 128)):
        require(type(raw.get(name)) is int and 0 < raw[name] <= limit)
    require(raw["hidden_size"] % raw["num_attention_heads"] == 0 and
            raw["num_attention_heads"] % raw["num_key_value_heads"] == 0)
    require(raw.get("head_dim") in (None, raw["hidden_size"] // raw["num_attention_heads"]))
    config = Qwen2Config.from_dict(raw, attn_implementation="eager")
    require(type(config.max_position_embeddings) is int and config.max_position_embeddings > 0)
    # Meta tensors give the exact expected projection sizes without allocating model weights during review.
    with torch.device("meta"):
        skeleton = Qwen2ForCausalLM(config)
    expected = {name: tuple(tensor.shape) for name, tensor in skeleton.state_dict().items()}
    if config.tie_word_embeddings:
        del expected["lm_head.weight"]
    require(sum(math.prod(shape) for shape in expected.values()) <= 1_000_000_000)
    require(header(base / "model.safetensors") == expected)
    projections = {name: (layer.out_features, layer.in_features) for name, layer in skeleton.named_modules()
                   if name.startswith("model.layers.") and isinstance(layer, torch.nn.Linear)}
    return config, projections


def review_tokenizer(base):
    path = base / "tokenizer_config.json"
    require(path.stat().st_size <= 4 * 1024 * 1024)
    settings = json.loads(path.read_bytes())
    # Resolve assets from the pinned directory only, without class overrides or alternate tokenizer files.
    require(settings.get("tokenizer_class") in ("Qwen2Tokenizer", "Qwen2TokenizerFast"))
    require(not settings.get("auto_map") and not settings.get("fast_tokenizer_files"))
    require(not any(value for name, value in settings.items() if name.endswith(("_file", "_path"))))
    return Qwen2Tokenizer.from_pretrained(str(base), local_files_only=True, trust_remote_code=False)


def review_layers(layers, projections):
    require(1 <= len(layers) <= 2 and len({layer["files"][1]["sha256"] for layer in layers}) == len(layers))
    selected = None
    rank_sum = elements = 0
    for layer in layers:
        settings = layer["settings"]
        rank = settings["r"]
        rank_sum += rank
        require(settings["peft_type"] == "LORA" and settings["task_type"] == "CAUSAL_LM" and
                settings["bias"] == "none" and settings["inference_mode"] is True and
                0 <= settings["lora_dropout"] < 1 and 0 < settings["lora_alpha"] / rank < math.inf and
                type(rank) is int and 0 < rank <= rank_sum <= 1024)
        targets = settings["target_modules"]
        require(targets and len(set(targets)) == len(targets))
        names = set()
        for target in targets:
            matches = {name for name in projections if name == target or name.endswith("." + target)}
            require(matches)
            names.update(matches)
        require(selected is None or names == selected)
        selected = names
        expected = {}
        for name in names:
            rows, columns = projections[name]
            expected["base_model.model." + name + ".lora_A.weight"] = (rank, columns)
            expected["base_model.model." + name + ".lora_B.weight"] = (rows, rank)
            elements += rank * (rows + columns)
        require(elements <= 100_000_000)
        require(header(Path(layer["folder"]) / "adapter_model.safetensors") == expected)


def apply_adapters(model, layers):
    names = []
    for layer in layers:
        settings = layer["settings"]
        # Never pass a source folder or trainer configuration to PEFT's automatic model loader.
        spec = peft.LoraConfig(task_type="CAUSAL_LM", r=settings["r"], lora_alpha=settings["lora_alpha"],
                               target_modules=settings["target_modules"], bias="none", inference_mode=True,
                               lora_dropout=settings["lora_dropout"])
        name = f"selection{len(names)}"
        if not names:
            model = peft.get_peft_model(model, spec, adapter_name=name)
        else:
            model.add_adapter(name, spec)
        names.append(name)
        weights = load_file(Path(layer["folder"]) / "adapter_model.safetensors", device="cpu")
        require(all(torch.isfinite(tensor).all().item() for tensor in weights.values()))
        loaded = peft.set_peft_model_state_dict(model, weights, adapter_name=name)
        require(not loaded.unexpected_keys)
        actual = peft.get_peft_model_state_dict(model, adapter_name=name, save_embedding_layers=False)
        require(weights.keys() == actual.keys() and all(torch.equal(actual[key], weights[key]) for key in weights))
    return select_adapters(model, names)


def select_adapters(model, names):
    model.base_model.set_adapter(names, inference_mode=True)
    state = model.get_model_status()
    require(state.active_adapters == names and state.enabled is True and not state.merged_adapters)
    require(not any(p.requires_grad for p in model.parameters()))
    return model.eval()


@torch.inference_mode()
def generate(model, tokenizer, ids, stop):
    # Each answer starts with a fresh cache.
    step = torch.tensor([ids], dtype=torch.long, device="cpu")
    cache = None
    generated = []
    for _ in range(32):
        output = model(input_ids=step, past_key_values=cache, use_cache=True, logits_to_keep=1)
        logits = output.logits[0, -1]
        require(torch.isfinite(logits).all().item())
        token = logits.argmax().item()
        if token in stop:
            break
        generated.append(token)
        step = torch.tensor([[token]], dtype=torch.long, device="cpu")
        cache = output.past_key_values
    text = tokenizer.decode(generated, skip_special_tokens=True)
    require(len(text) <= 512)
    return text


def trial(request):
    torch.set_num_threads(1)
    source = request["source"]
    base, layers = Path(source["basePath"]), source["layers"]
    config, projections = review_base(base)
    review_layers(layers, projections)
    tokenizer = review_tokenizer(base)
    ids = list(tokenizer.apply_chat_template([dict(role="user", content=request["prompt"])],
                                             tokenize=True, add_generation_prompt=True, return_dict=False))
    require(0 < len(ids) <= 512 and len(ids) + 32 <= config.max_position_embeddings)
    require(all(type(i) is int and 0 <= i < config.vocab_size for i in ids))
    eos = config.eos_token_id
    stop = {i for i in [tokenizer.eos_token_id, *(eos if isinstance(eos, list) else [eos])] if i is not None}
    require(stop and all(type(i) is int and 0 <= i < config.vocab_size for i in stop))
    selection = [[layer["id"], layer["settings"]] for layer in layers]
    identity = ["peft-qwen2-cpu-v2", request["installation"], selection, source["checkpoint"], ids, sorted(stop),
                [version(name) for name in ("torch", "peft", "safetensors", "transformers", "tokenizers", "jinja2")]]
    digest = hashlib.sha256(json.dumps(identity, separators=(",", ":")).encode()).hexdigest().upper()
    result = dict(signature=digest, count=len(ids))
    if request["expected"] is not None:
        require(digest == request["expected"] and len(ids) == request["count"])
        # Pass only the validated safetensors state. No model search, remote code or saved generation settings.
        weights = load_file(base / "model.safetensors", device="cpu")
        model, info = Qwen2ForCausalLM.from_pretrained(None, config=config, state_dict=weights, dtype=torch.float32,
                                                       local_files_only=True, output_loading_info=True)
        require(not any(info.values()))
        del weights
        result["original"] = generate(model.eval(), tokenizer, ids, stop)
        adapted = apply_adapters(model, layers)
        result["withAdapter"] = generate(adapted, tokenizer, ids, stop)
        if len(layers) == 2:
            names = tuple(adapted.active_adapters)
            for key, name in zip(("firstOnly", "secondOnly"), names, strict=True):
                result[key] = generate(select_adapters(adapted, [name]), tokenizer, ids, stop)
    return result
