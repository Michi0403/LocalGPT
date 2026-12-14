"""Shared offline adapter trial entry point. Input and output use the parent process pipes only."""
import hashlib
import importlib.util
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


def check_files(base, source, backend):
    weights_name = {"mlx": "adapters.safetensors", "peft": "adapter_model.safetensors"}[backend]
    layers = source["layers"]
    require(base.is_absolute() and not base.is_symlink() and 1 <= len(layers) <= 2)
    require(len({layer["id"] for layer in layers}) == len(layers))
    tracked = {base: stamp(base)}

    def verify(root, parts):
        for part in parts:
            file = root / part["name"]
            require(file.is_relative_to(root) and ".." not in file.parts and file.is_file() and not file.is_symlink())
            require(file.resolve().is_relative_to(root.resolve()) and file not in tracked)
            before = stamp(file)
            require(before[2] == part["bytes"])
            with file.open("rb") as stream:
                require(hashlib.file_digest(stream, "sha256").hexdigest().upper() == part["sha256"])
            tracked[file] = before

    for layer in layers:
        folder = Path(layer["folder"])
        require(folder.is_absolute() and not folder.is_symlink() and folder.name == layer["id"])
        tracked[folder] = stamp(folder)
        require({p.name for p in folder.iterdir()} == {"manifest.json", "adapter_config.json", weights_name})
        manifest = folder / "manifest.json"
        require(not manifest.is_symlink() and manifest.stat().st_size <= 16384)
        tracked[manifest] = stamp(manifest)
        raw = manifest.read_bytes()
        require(hashlib.sha256(raw).hexdigest().upper() == layer["id"])
        package = json.loads(raw)
        require(package["schema"] == 2 and package["source"]["format"] == backend and
                package["checkpoint"] == source["checkpoint"] and package["files"] == layer["files"])
        require([part["name"] for part in layer["files"]] == ["adapter_config.json", weights_name])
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


def trial(request):
    require(os.environ.get("HF_HUB_OFFLINE") == os.environ.get("TRANSFORMERS_OFFLINE") == "1")
    backend = request["format"]
    worker = {"mlx": "localgpt_mlx_trial.py", "peft": "localgpt_peft_trial.py"}[backend]
    source = request["source"]
    base = Path(source["basePath"])
    require(not any(c in str(base) for c in "*?["))
    tracked = check_files(base, source, backend)
    # Isolated Python deliberately omits the script directory from sys.path.
    path = Path(__file__).with_name(worker)
    require(path.is_file() and not path.is_symlink())
    spec = importlib.util.spec_from_file_location("localgpt_adapter_backend", path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    result = module.trial(request)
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
