#!/usr/bin/env python3
"""LocalGPT hardware-portable offline LoRA trainer.

Subcommands
  probe  [--parameters-billions X --lora-rank N ...]   describe this machine as one JSON object
  train  CONFIG.json [--check-only]                    run LoRA training from one JSON config
  convert-gguf BLOB CHECKPOINT                        convert a verified local Ollama model layer

Contract with the host application
  * stdout carries JSON lines only (progress events and the final result). Library chatter is
    redirected to stderr.
  * Any failure is ONE JSON object {"error": ..., "remedy": ..., ["key": ...]} as the last stdout
    line and a non-zero exit code (1 = bad input/environment, 2 = unexpected failure, 3 = cancelled).
  * Every tunable value comes from the caller's config file. This script contains no tunable
    default. The only constants are the documented memory-estimator model constants (ESTIMATOR)
    and wire-format/technical invariants (offline mode, trust_remote_code=False).
  * Never downloads anything and never writes into the base model folder.

Backends
  cuda-nvidia  PyTorch CUDA (optional bitsandbytes 4-bit QLoRA)
  rocm         PyTorch ROCm (torch.version.hip and a working GPU)
  xpu          PyTorch with an available Intel XPU
  mps          PyTorch on Apple Metal (fp16/fp32; bf16 only if a runtime test passes)
  mlx          Apple MLX via `python -m mlx_lm.lora`, including prequantized 4-bit MLX models
  cpu          PyTorch on CPU, only when the config sets allow_cpu = true

Memory estimate (used by `probe` and by the `train` pre-flight; deliberately conservative)
  P = parameters in billions, N = P * 1e9, r = LoRA rank, T = batch_size * max_sequence_length
  weights16    = 2.0 bytes * N                      (16-bit base weights)
  weights4     = 0.7 bytes * N                      (4-bit packed + scales + embeddings kept 16-bit)
  trainable    = N * r * 0.0015                     (assumes all-linear targets; overestimates big models)
  opt_state    = 16 bytes * trainable               (fp32 weights 4 + grads 4 + Adam moments 8)
  activations  = (0.8 GiB + 0.5 GiB * P) * (T / 1024) * (1 if gradient checkpointing else 3)
  logits       = 3 copies * T * vocab * 4 bytes     (vocab = config.json vocab_size, else 152000)
  overhead     = 0.7 GiB (framework/context) [+ 0.3 GiB dequantisation workspace for 4-bit]
  total        = (weights + opt_state + activations + logits + overhead) * (1.15 on mps/mlx, else 1.0)
  Available memory: free VRAM (cuda/rocm); min(recommended Metal working set, free RAM) on
  mps/mlx, falling back to 2/3 of total RAM; free RAM on cpu.
  Verdict: "fits" if total <= 0.80 * available, "tight" if total <= available, else "does-not-fit";
  "unknown" when available memory could not be determined.
"""
from __future__ import annotations

import argparse
import hashlib
import importlib
import importlib.util
import inspect
import json
import math
import os
import platform
import re
import shutil
import struct
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from typing import Any

_OUT = sys.stdout  # real stdout; sys.stdout is pointed at stderr once main() starts
_T0 = time.monotonic()
_PENDING_EXPORT_METRICS = "metrics-awaiting-export.json"

ESTIMATOR = {
    "bytes_per_param_16bit": 2.0,
    "bytes_per_param_4bit": 0.7,
    "trainable_fraction_per_rank": 0.0015,
    "bytes_per_trainable_param": 16.0,
    "activation_gib_base": 0.8,
    "activation_gib_per_billion": 0.5,
    "reference_tokens": 1024,
    "no_checkpoint_factor": 3.0,
    "logits_copies": 3,
    "logits_bytes": 4,
    "assumed_vocab_size": 152000,
    "framework_overhead_gib": 0.7,
    "dequant_workspace_gib": 0.3,
    "unified_memory_factor": 1.15,
    "fit_ratio": 0.80,
    "unified_memory_usable_fraction": 2.0 / 3.0,
    "cpu_unknown_free_fraction": 0.5,
}
GIB = 1024 ** 3
MIB = 1024 ** 2


class TrainerError(Exception):
    """A failure with a plain-language remedy, reported as the single JSON error object."""

    def __init__(self, error: str, remedy: str, key: str | None = None, code: int = 1):
        super().__init__(error)
        self.error, self.remedy, self.key, self.code = error, remedy, key, code


class Cancelled(Exception):
    pass


def emit(event: str, **fields: Any) -> None:
    record = {"event": event, **fields, "elapsed_seconds": round(time.monotonic() - _T0, 2)}
    print(json.dumps(record, ensure_ascii=True), file=_OUT, flush=True)


def emit_error(err: TrainerError) -> None:
    obj: dict[str, Any] = {"error": err.error, "remedy": err.remedy}
    if err.key:
        obj["key"] = err.key
    print(json.dumps(obj, ensure_ascii=True), file=_OUT, flush=True)


# --------------------------------------------------------------------------- environment probing

def _dist_version(*names: str) -> str | None:
    from importlib import metadata
    for name in names:
        try:
            return metadata.version(name)
        except Exception:
            continue
    return None


def _pkg(module: str, *dists: str, do_import: bool = False) -> dict:
    """Report importability; heavy/fragile packages are really imported, others only located."""
    entry: dict[str, Any] = {"importable": False, "version": _dist_version(*(dists or (module,))), "error": None}
    try:
        if do_import:
            mod = importlib.import_module(module)
            entry["importable"] = True
            entry["version"] = getattr(mod, "__version__", None) or entry["version"]
        else:
            entry["importable"] = importlib.util.find_spec(module) is not None
    except Exception as exc:  # broken installs (missing DLL/CUDA library) land here
        entry["error"] = f"{type(exc).__name__}: {exc}"[:300]
    return entry


def _ram_mib() -> tuple[int | None, int | None]:
    """(total, available) system RAM in MiB: psutil, then /proc/meminfo, sysconf, Windows API."""
    try:
        import psutil  # type: ignore
        vm = psutil.virtual_memory()
        return int(vm.total // MIB), int(vm.available // MIB)
    except Exception:
        pass
    total = avail = None
    try:
        with open("/proc/meminfo", encoding="ascii") as handle:
            for line in handle:
                if line.startswith("MemTotal:"):
                    total = int(line.split()[1]) // 1024
                elif line.startswith("MemAvailable:"):
                    avail = int(line.split()[1]) // 1024
        if total:
            return total, avail
    except Exception:
        pass
    try:
        total = os.sysconf("SC_PAGE_SIZE") * os.sysconf("SC_PHYS_PAGES") // MIB
    except Exception:
        total = None
    if sys.platform == "win32":
        try:
            import ctypes

            class _Mem(ctypes.Structure):
                _fields_ = [("l", ctypes.c_ulong), ("load", ctypes.c_ulong), ("tp", ctypes.c_ulonglong),
                            ("ap", ctypes.c_ulonglong), ("tpf", ctypes.c_ulonglong), ("apf", ctypes.c_ulonglong),
                            ("tv", ctypes.c_ulonglong), ("av", ctypes.c_ulonglong), ("ae", ctypes.c_ulonglong)]
            m = _Mem()
            m.l = ctypes.sizeof(_Mem)
            if ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m)):  # type: ignore[attr-defined]
                return int(m.tp // MIB), int(m.ap // MIB)
        except Exception:
            pass
    return total, avail


def _read(path: str) -> str:
    try:
        return Path(path).read_text(encoding="ascii", errors="ignore").strip()
    except Exception:
        return ""


def _list_gpus() -> list[dict]:
    """Best-effort list of installed GPUs without torch (vendor/name only)."""
    gpus: list[dict] = []
    vendors = {"0x1002": "AMD", "0x10de": "NVIDIA", "0x8086": "Intel"}
    if sys.platform.startswith("linux"):
        for card in sorted(Path("/sys/class/drm").glob("card[0-9]")):
            vid = _read(str(card / "device" / "vendor")).lower()
            if vid:
                gpus.append({"vendor": vendors.get(vid, vid), "name": None})
    elif sys.platform == "win32":
        for cmd in (["powershell", "-NoProfile", "-Command", "(Get-CimInstance Win32_VideoController).Name"],
                    ["wmic", "path", "win32_VideoController", "get", "name"]):
            try:
                out = subprocess.run(cmd, capture_output=True, text=True, timeout=15).stdout
                names = [l.strip() for l in out.splitlines() if l.strip() and l.strip().lower() != "name"]
                if names:
                    for n in names:
                        up = n.upper()
                        vendor = "AMD" if ("AMD" in up or "RADEON" in up) else "NVIDIA" if ("NVIDIA" in up or "GEFORCE" in up) else "Intel" if "INTEL" in up else "other"
                        gpus.append({"vendor": vendor, "name": n})
                    break
            except Exception:
                continue
    return gpus


def _platform_facts() -> dict:
    is_windows = sys.platform == "win32"
    is_linux = sys.platform.startswith("linux")
    is_mac = sys.platform == "darwin"
    is_wsl = is_linux and "microsoft" in platform.release().lower()
    dmi = (_read("/sys/devices/virtual/dmi/id/sys_vendor"), _read("/sys/devices/virtual/dmi/id/product_name"))
    steam_deck = is_linux and (dmi[0] == "Valve" or dmi[1] in ("Jupiter", "Galileo"))
    return {
        "os": platform.system(), "os_release": platform.release(), "os_version": platform.version()[:120],
        "machine": platform.machine(), "python": sys.version.split()[0], "python_executable": sys.executable,
        "is_windows_native": is_windows, "is_wsl": is_wsl, "is_macos": is_mac,
        "is_apple_silicon": is_mac and platform.machine().lower() in ("arm64", "aarch64"),
        "is_steam_deck": steam_deck,
    }


def _mps_bf16_works(torch: Any) -> bool:
    try:
        a = torch.ones((8, 8), dtype=torch.bfloat16, device="mps")
        return bool(torch.isfinite((a @ a).float()).all().item())
    except Exception:
        return False


def _unified_usable_mib(total: int | None, free: int | None, recommended_bytes: int | None) -> tuple[int | None, str]:
    if recommended_bytes:
        usable, basis = int(recommended_bytes // MIB), "recommended Metal working set"
    elif total:
        usable, basis = int(total * ESTIMATOR["unified_memory_usable_fraction"]), "2/3 of total RAM (heuristic)"
    else:
        return None, "unknown"
    if free is not None and free < usable:
        usable, basis = free, "free RAM"
    return usable, basis


def detect() -> dict:
    """Collect everything `probe` reports and `train` needs. Never raises."""
    real_stdout = sys.stdout
    sys.stdout = sys.stderr  # imports may print
    try:
        return _detect()
    finally:
        sys.stdout = real_stdout


def _detect() -> dict:
    facts = _platform_facts()
    packages = {
        "torch": _pkg("torch", do_import=True),
        "transformers": _pkg("transformers"),
        "peft": _pkg("peft"),
        "trl": _pkg("trl"),
        "datasets": _pkg("datasets"),
        "bitsandbytes": _pkg("bitsandbytes", do_import=True),
        "mlx": _pkg("mlx", "mlx"),
        "mlx_lm": _pkg("mlx_lm", "mlx-lm", "mlx_lm"),
        "psutil": _pkg("psutil"),
    }
    if packages["mlx"]["importable"]:  # really load the native library
        try:
            importlib.import_module("mlx.core")
        except Exception as exc:
            packages["mlx"]["importable"], packages["mlx"]["error"] = False, f"{type(exc).__name__}: {exc}"[:300]
    gpus = _list_gpus()
    ram_total, ram_free = _ram_mib()

    torch = sys.modules.get("torch") if packages["torch"]["importable"] else None
    available: list[str] = []
    detail: dict[str, dict] = {}
    torch_info: dict[str, Any] = {}
    if torch is not None:
        hip = getattr(getattr(torch, "version", None), "hip", None)
        cuda_ver = getattr(getattr(torch, "version", None), "cuda", None)
        torch_info = {"cuda_build": cuda_ver, "hip_build": hip}
        try:
            cuda_ok = bool(torch.cuda.is_available())
        except Exception:
            cuda_ok = False
        if cuda_ok:
            name = "unknown"
            try:
                name = torch.cuda.get_device_name(0)
            except Exception:
                pass
            free = total = None
            try:
                f, t = torch.cuda.mem_get_info(0)
                free, total = int(f // MIB), int(t // MIB)
            except Exception:
                pass
            try:
                bf16 = bool(torch.cuda.is_bf16_supported())
            except Exception:
                bf16 = False
            backend = "rocm" if hip else "cuda-nvidia"
            available.append(backend)
            detail[backend] = {"device_name": name, "total_mib": total, "free_mib": free, "usable_mib": free,
                               "usable_basis": "free device memory" if free is not None else "unknown",
                               "bf16": bf16, "fp16": True}
        xpu = getattr(torch, "xpu", None)
        if xpu is not None and xpu.is_available():
            free = total = None
            if hasattr(xpu, "mem_get_info"):
                try:
                    free_bytes, total_bytes = xpu.mem_get_info(0)
                    free, total = free_bytes // MIB, total_bytes // MIB
                except RuntimeError:
                    pass
            properties = xpu.get_device_properties(0)
            if total is None:
                total = getattr(properties, "total_memory", 0) // MIB or None
            available.append("xpu")
            detail["xpu"] = {"device_name": properties.name, "total_mib": total, "free_mib": free,
                             "usable_mib": free, "usable_basis": "free device memory" if free is not None else "unknown",
                             "bf16": xpu.is_bf16_supported(), "fp16": True}
        try:
            mps_ok = bool(getattr(torch.backends, "mps", None) and torch.backends.mps.is_available())
        except Exception:
            mps_ok = False
        if mps_ok:
            rec = None
            try:
                rec = int(torch.mps.recommended_max_memory())
            except Exception:
                pass
            usable, basis = _unified_usable_mib(ram_total, ram_free, rec)
            available.append("mps")
            detail["mps"] = {"device_name": "Apple GPU (MPS)", "total_mib": ram_total, "free_mib": ram_free,
                             "usable_mib": usable, "usable_basis": basis,
                             "bf16": _mps_bf16_works(torch), "fp16": True}
    if packages["mlx"]["importable"] and packages["mlx_lm"]["importable"] and facts["is_apple_silicon"]:
        rec = None
        try:
            import mlx.core as mx  # type: ignore
            info = mx.metal.device_info() if hasattr(mx, "metal") else mx.device_info()
            rec = int(info.get("max_recommended_working_set_size", 0)) or None
        except Exception:
            pass
        usable, basis = _unified_usable_mib(ram_total, ram_free, rec)
        available.append("mlx")
        detail["mlx"] = {"device_name": "Apple GPU (MLX)", "total_mib": ram_total, "free_mib": ram_free,
                         "usable_mib": usable, "usable_basis": basis, "bf16": True, "fp16": True}
    if torch is not None:
        available.append("cpu")
        detail["cpu"] = {"device_name": platform.processor() or platform.machine() or "cpu", "total_mib": ram_total,
                         "free_mib": ram_free,
                         "usable_mib": ram_free if ram_free is not None else (
                             int(ram_total * ESTIMATOR["cpu_unknown_free_fraction"]) if ram_total else None),
                         "usable_basis": "free RAM" if ram_free is not None else "50% of total RAM (heuristic)",
                         "bf16": False, "fp16": False}

    accelerated = [b for b in available if b != "cpu"]
    backend = next(iter(available), "none")
    four_bit = "cuda-nvidia" in available and packages["bitsandbytes"]["importable"]
    env = {"facts": facts, "packages": packages, "gpus": gpus, "torch_info": torch_info,
           "available_backends": available, "accelerated_backends": accelerated, "backend": backend,
           "detail": detail, "ram_total_mib": ram_total, "ram_free_mib": ram_free,
           "four_bit_available": four_bit}
    env["problems"] = _problems(env)
    return env


def _problems(env: dict) -> list[dict]:
    f, pk, out = env["facts"], env["packages"], []

    def add(severity: str, problem: str, remedy: str) -> None:
        out.append({"severity": severity, "problem": problem, "remedy": remedy})

    if sys.version_info < (3, 10):
        add("error", f"Python {f['python']} is too old.", "Install Python 3.10 or newer and recreate the training environment.")
    vendors = {g["vendor"] for g in env["gpus"]}
    accel = env["accelerated_backends"]
    tv = env["torch_info"]
    if not pk["torch"]["importable"]:
        extra = f" ({pk['torch']['error']})" if pk["torch"]["error"] else ""
        add("error", "PyTorch is not installed or cannot be imported" + extra + ".",
            "Install a PyTorch build that matches the hardware (see README.md). On Apple Silicon you can alternatively install mlx and mlx-lm.")
    else:
        if f["is_windows_native"] and "AMD" in vendors and "rocm" not in accel:
            add("warning", "The installed PyTorch cannot access this AMD GPU.",
                "Check AMD's ROCm support for this GPU and OS, then install matching drivers and PyTorch in this environment.")
        if "NVIDIA" in vendors and "cuda-nvidia" not in accel:
            if not tv.get("cuda_build"):
                add("error", "An NVIDIA GPU is present but the installed PyTorch is a CPU-only build.",
                    "Reinstall PyTorch with a CUDA wheel from https://pytorch.org/get-started/locally/ (pick the CUDA version matching the driver).")
            else:
                add("error", "An NVIDIA GPU is present but torch.cuda.is_available() is False.",
                    "Update the NVIDIA driver and make sure the PyTorch CUDA build matches the driver's CUDA version.")
        if "AMD" in vendors and f["is_wsl"] and "rocm" not in accel:
            add("warning", "AMD GPU under WSL2 but ROCm PyTorch is not active.",
                "Install the AMD WSL2/ROCm stack and a ROCm build of PyTorch; check that /dev/dxg exists.")
        if "AMD" in vendors and not f["is_windows_native"] and not f["is_wsl"] and not f["is_steam_deck"] \
                and "rocm" not in accel and not tv.get("hip_build"):
            add("warning", "An AMD GPU is present but the installed PyTorch is not a ROCm build.",
                "Install the ROCm build of PyTorch from https://pytorch.org/get-started/locally/ and a supported ROCm release.")
        if f["is_apple_silicon"] and "mps" not in accel:
            add("warning", "Apple Silicon but PyTorch MPS is not available.",
                "Use a native arm64 Python (not Rosetta) with a recent PyTorch, or use the mlx backend.")
        for lib in ("transformers", "peft", "trl", "datasets"):
            if not pk[lib]["importable"] and any(b in accel + ["cpu"] for b in env["available_backends"]):
                add("error", f"Python package '{lib}' is missing (needed by the PyTorch training path).",
                    f"pip install {lib}  (see README.md for tested version ranges).")
    if env["backend"] == "mps" and not env["detail"]["mps"]["bf16"]:
        add("warning", "bf16 does not work on this MPS/macOS version.", "precision \"auto\" will use fp16; use fp32 if the loss turns NaN.")
    if "NVIDIA" in vendors and "cuda-nvidia" in accel and not pk["bitsandbytes"]["importable"]:
        add("warning", "bitsandbytes is not installed, so 4-bit QLoRA is unavailable (optional).",
            "pip install bitsandbytes (NVIDIA only) if 4-bit training is wanted.")
    if f["is_apple_silicon"] and not (pk["mlx"]["importable"] and pk["mlx_lm"]["importable"]):
        add("warning", "MLX is not installed (optional on Apple Silicon, lower memory use than PyTorch MPS).", "pip install mlx mlx-lm")
    if not accel and "mlx" not in env["available_backends"]:
        add("warning", "No GPU training backend is available.",
            "Training is refused unless the config sets backend \"cpu\" (or \"auto\") together with allow_cpu true; expect only tiny models to be practical.")
    if env["backend"] == "none":
        add("error", "No training backend is usable on this machine.", "Install PyTorch (or mlx and mlx-lm on Apple Silicon); see README.md.")
    return out


# --------------------------------------------------------------------------- memory estimate

def estimate_memory(parameters_billions: float, lora_rank: int, tokens_per_step: int | None = None,
                    gradient_checkpointing: bool = True, vocab_size: int | None = None,
                    unified_memory: bool = False, checkpoint_bytes: int | None = None,
                    checkpoint_is_quantized: bool = False, checkpoint_compute_bytes: int = 4) -> dict:
    """Estimated memory need in MiB for FP32 LoRA, 16-bit LoRA and 4-bit QLoRA."""
    e = ESTIMATOR
    n = parameters_billions * 1e9
    tokens = tokens_per_step if tokens_per_step else e["reference_tokens"]
    trainable = n * lora_rank * e["trainable_fraction_per_rank"]
    opt = trainable * e["bytes_per_trainable_param"]
    act = (e["activation_gib_base"] + e["activation_gib_per_billion"] * parameters_billions) * GIB \
        * (tokens / e["reference_tokens"]) * (1.0 if gradient_checkpointing else e["no_checkpoint_factor"])
    logits = e["logits_copies"] * tokens * (vocab_size or e["assumed_vocab_size"]) * e["logits_bytes"]
    overhead = e["framework_overhead_gib"] * GIB
    factor = e["unified_memory_factor"] if unified_memory else 1.0
    w16 = e["bytes_per_param_16bit"] * n
    w4 = e["bytes_per_param_4bit"] * n
    estimates = {
        "lora_fp32_mib": int(math.ceil((w16 * 2 + opt + act * 2 + logits + overhead) * factor / MIB)),
        "lora_16bit_mib": int(math.ceil((w16 + opt + act + logits + overhead) * factor / MIB)),
        "qlora_4bit_mib": int(math.ceil((w4 + opt + act + logits + overhead + e["dequant_workspace_gib"] * GIB) * factor / MIB)),
        "assumed_tokens_per_step": tokens,
        "assumed_gradient_checkpointing": gradient_checkpointing,
        "assumed_vocab_size": vocab_size or e["assumed_vocab_size"],
    }
    if checkpoint_bytes is not None:
        workspace = e["dequant_workspace_gib"] * GIB if checkpoint_is_quantized else 0
        checkpoint_total = checkpoint_bytes + opt + act * (checkpoint_compute_bytes / 2) + logits + overhead + workspace
        estimates["checkpoint_mib"] = int(math.ceil(checkpoint_total * factor / MIB))
    return estimates


def verdict(need_mib: int, available_mib: int | None) -> str:
    if available_mib is None:
        return "unknown"
    if need_mib <= ESTIMATOR["fit_ratio"] * available_mib:
        return "fits"
    return "tight" if need_mib <= available_mib else "does-not-fit"


def estimate_report(env: dict, backend: str, parameters_billions: float, lora_rank: int, **kw: Any) -> dict:
    det = env["detail"].get(backend, {})
    est = estimate_memory(parameters_billions, lora_rank, unified_memory=backend in ("mps", "mlx"), **kw)
    avail = det.get("usable_mib")
    report = {
        "parameters_billions": parameters_billions, "lora_rank": lora_rank, "backend": backend,
        "available_mib": avail, "available_basis": det.get("usable_basis"),
        "assumptions": {k: est[k] for k in ("assumed_tokens_per_step", "assumed_gradient_checkpointing", "assumed_vocab_size")},
        "lora_fp32": {"need_mib": est["lora_fp32_mib"], "verdict": verdict(est["lora_fp32_mib"], avail), "available": True},
        "lora_16bit": {"need_mib": est["lora_16bit_mib"], "verdict": verdict(est["lora_16bit_mib"], avail), "available": True},
        "qlora_4bit": {"need_mib": est["qlora_4bit_mib"], "verdict": verdict(est["qlora_4bit_mib"], avail),
                       "available": bool(env["four_bit_available"] and backend == "cuda-nvidia")},
    }
    if "checkpoint_mib" in est:
        need = est["checkpoint_mib"]
        report["checkpoint"] = {"need_mib": need, "verdict": verdict(need, avail), "available": True}
    return report


# --------------------------------------------------------------------------- probe

def verify_training_api(backend: str) -> dict:
    command = "Prepare LoRA training under /install → Local AI runtimes."
    target = "MLX LoRA CLI" if backend == "mlx" else "PyTorch"
    try:
        if backend == "mlx":
            importlib.import_module("mlx.core")
            result = subprocess.run([sys.executable, "-m", "mlx_lm.lora", "--help"],
                                    capture_output=True, text=True, timeout=30, check=True)
            missing = [flag for flag in ("--train", "--data", "--fine-tune-type", "--adapter-path",
                       "--iters", "--max-seq-length", "--save-every", "--val-batches",
                       "--grad-accumulation-steps", "--mask-prompt", "--grad-checkpoint")
                       if flag not in result.stdout]
            if missing:
                return {"ready": False, "problem": "Unsupported MLX CLI options: " + ", ".join(missing), "remedy": command}
        else:
            importlib.import_module("torch")
            target = "Accelerate"
            importlib.import_module("accelerate")
            target = "Datasets"
            from datasets import load_dataset
            target = "Transformers"
            from transformers import AutoModelForCausalLM, AutoTokenizer, TrainerCallback
            target = "PEFT"
            from peft import LoraConfig, prepare_model_for_kbit_training
            target = "TRL"
            from trl import SFTConfig, SFTTrainer
            required = ((SFTConfig, ("completion_only_loss", "max_length", "eval_strategy", "use_cpu")),
                        (SFTTrainer, ("processing_class", "peft_config", "eval_dataset")))
            for function, parameters in required:
                signature = inspect.signature(function).parameters
                missing = [parameter for parameter in parameters if parameter not in signature]
                if missing:
                    return {"ready": False, "problem": f"{function.__name__} is missing " + ", ".join(missing), "remedy": command}
    except Exception as error:
        missing_module = error.name if isinstance(error, ModuleNotFoundError) else None
        problem = f"{target} could not load ({type(error).__name__}"
        if missing_module:
            problem += f", missing {missing_module}"
        return {"ready": False, "problem": problem + ").", "remedy": command}
    return {"ready": True}


def cmd_probe(args: argparse.Namespace) -> int:
    env = detect()
    backend = env["backend"] if args.backend == "auto" else normalize_backend(args.backend)
    det = env["detail"].get(backend, {})
    # Some third-party imports print warnings to stdout. Keep the probe JSON-only.
    from contextlib import redirect_stdout
    with redirect_stdout(sys.stderr):
        readiness = verify_training_api(backend)
    if backend not in env["available_backends"] and readiness["ready"]:
        readiness = {"ready": False, "problem": f"The {backend} device is unavailable to this interpreter.",
                     "remedy": "Use a native interpreter and a backend build supported by this machine, then check readiness again."}
    if backend == "cpu" and not args.allow_cpu:
        readiness = {"ready": False, "problem": "CPU training requires opt-in.",
                     "remedy": "Enable allow_cpu in the training configuration for a small CPU training job."}
    report: dict[str, Any] = {
        "event": "probe",
        **{k: env["facts"][k] for k in ("os", "os_release", "os_version", "machine", "python", "python_executable")},
        "platform": {k: env["facts"][k] for k in ("is_windows_native", "is_wsl", "is_macos", "is_apple_silicon", "is_steam_deck")},
        "packages": env["packages"], "torch_build": env["torch_info"], "gpus_seen": env["gpus"],
        "backend": backend, "available_backends": env["available_backends"],
        "training_readiness": readiness,
        "device_name": det.get("device_name"),
        "memory_total_mib": det.get("total_mib"), "memory_free_mib": det.get("free_mib"),
        "memory_usable_mib": det.get("usable_mib"), "memory_usable_basis": det.get("usable_basis"),
        "supports_bf16": bool(det.get("bf16", False)), "supports_fp16": bool(det.get("fp16", False)),
        "four_bit_available": backend == "cuda-nvidia" and env["four_bit_available"],
        "problems": env["problems"], "estimate": None,
        "estimator_constants": ESTIMATOR,
    }
    if args.parameters_billions is not None or args.lora_rank is not None:
        if args.parameters_billions is None or args.lora_rank is None:
            raise TrainerError("--parameters-billions and --lora-rank must be given together.",
                               "Pass both, e.g. probe --parameters-billions 0.8 --lora-rank 8.")
        if args.parameters_billions <= 0 or args.lora_rank < 1:
            raise TrainerError("--parameters-billions must be > 0 and --lora-rank >= 1.", "Pass positive values.")
        report["estimate"] = estimate_report(
            env, backend, args.parameters_billions, args.lora_rank,
            tokens_per_step=args.tokens_per_step, gradient_checkpointing=not args.no_gradient_checkpointing)
    del report["event"]
    print(json.dumps(report, ensure_ascii=True), file=_OUT, flush=True)
    return 0


# --------------------------------------------------------------------------- config

REQUIRED = {  # key -> kind
    "base_model": "str", "train_dataset": "str", "eval_dataset": "str", "output_dir": "str",
    "epochs": "int>=1", "max_steps": "int>=1", "learning_rate": "float>0", "lora_rank": "int>=1",
    "lora_alpha": "float>0", "lora_dropout": "float[0,1)", "target_modules": "modules",
    "max_sequence_length": "int>=1", "batch_size": "int>=1", "gradient_accumulation_steps": "int>=1",
    "gradient_checkpointing": "bool", "precision": ("auto", "bf16", "fp16", "fp32"),
    "quantization": ("none", "4bit"), "backend": ("auto", "cuda", "cuda-nvidia", "rocm", "xpu", "mps", "mlx", "cpu"),
    "allow_cpu": "bool", "seed": "int", "save_steps": "int>=1", "logging_steps": "int>=1",
}
# Optional keys. mlx_num_layers is required when the backend resolves to mlx; the bnb_* keys when
# quantization is "4bit". force defaults to false; cancel_file defaults to none.
OPTIONAL = {"force", "cancel_file", "mlx_num_layers", "bnb_4bit_quant_type", "bnb_4bit_double_quant",
            "async_weight_loading", "isolated_worker_exit", "dx_evaluation_max_new_tokens"}


def _missing(key: str, what: str) -> TrainerError:
    return TrainerError(f"Missing or invalid config key '{key}': expected {what}.",
                        f"Set \"{key}\" in the training config JSON; the trainer has no default for it.", key)


def _unique_fields(pairs: list[tuple[str, Any]]) -> dict:
    fields = {}
    for key, value in pairs:
        if key in fields:
            raise ValueError("JSON object contains a duplicate field")
        fields[key] = value
    return fields


def load_config(path: str) -> dict:
    try:
        raw = json.loads(Path(path).read_text(encoding="utf-8"), object_pairs_hook=_unique_fields)
    except FileNotFoundError:
        raise TrainerError(f"Config file not found: {path}", "Pass the path of an existing JSON config file.")
    except (OSError, ValueError) as exc:
        raise TrainerError(f"Config file is not readable JSON: {exc}", "Fix the JSON syntax of the config file.")
    if not isinstance(raw, dict):
        raise TrainerError("Config must be a JSON object.", "Wrap the values in { }.")
    for key, kind in REQUIRED.items():
        if key not in raw:
            raise _missing(key, kind if isinstance(kind, str) else "one of " + "/".join(kind))
        v = raw[key]
        if isinstance(kind, tuple):
            if v not in kind:
                raise _missing(key, "one of " + "/".join(kind))
        elif kind == "str":
            if not isinstance(v, str) or not v.strip():
                raise _missing(key, "a non-empty string")
        elif kind == "bool":
            if not isinstance(v, bool):
                raise _missing(key, "true or false")
        elif kind.startswith("int"):
            if isinstance(v, bool) or not isinstance(v, int) or (kind == "int>=1" and v < 1):
                raise _missing(key, "an integer" + (" >= 1" if kind == "int>=1" else ""))
        elif kind.startswith("float"):
            ok = isinstance(v, (int, float)) and not isinstance(v, bool) and math.isfinite(v)
            if not ok or (kind == "float>0" and v <= 0) or (kind == "float[0,1)" and not 0 <= v < 1):
                raise _missing(key, "a number " + ("> 0" if kind == "float>0" else "in [0, 1)"))
        elif kind == "modules":
            if not (v == "auto" or (isinstance(v, list) and v and all(isinstance(x, str) and x for x in v))):
                raise _missing(key, "\"auto\" or a non-empty list of module names")
    unknown = sorted(set(raw) - set(REQUIRED) - OPTIONAL)
    if unknown:
        raise TrainerError(f"Unknown config key(s): {', '.join(unknown)}.", "Remove or correct the key (typo?).", unknown[0])
    for key in ("force", "async_weight_loading", "isolated_worker_exit"):
        if key in raw and not isinstance(raw[key], bool):
            raise _missing(key, "true or false")
    if raw.get("cancel_file") is not None and not isinstance(raw["cancel_file"], str):
        raise _missing("cancel_file", "a path string")
    if "dx_evaluation_max_new_tokens" in raw and (type(raw["dx_evaluation_max_new_tokens"]) is not int
                                                or raw["dx_evaluation_max_new_tokens"] < 1):
        raise _missing("dx_evaluation_max_new_tokens", "a positive integer")
    return raw


def _sniff_jsonl(path: Path, key: str) -> int:
    if not path.is_file():
        raise TrainerError(f"Dataset file not found: {path}", "Stage the immutable train/eval JSONL files before training.", key)
    count = 0
    with open(path, encoding="utf-8") as handle:
        for number, line in enumerate(handle, 1):
            if not line.strip():
                continue
            try:
                row = json.loads(line, object_pairs_hook=_unique_fields)
            except ValueError:
                raise TrainerError(f"{path.name} line {number} is not valid JSON.", "Regenerate the dataset as one JSON object per line.", key)
            if not isinstance(row, dict) or not all(isinstance(row.get(field), str) and row[field].strip()
                                                    for field in ("prompt", "completion")):
                raise TrainerError(f"{path.name} line {number} needs nonempty string fields 'prompt' and 'completion'.",
                                   "Regenerate the dataset in prompt/completion format.", key)
            count += 1
    if count == 0:
        raise TrainerError(f"{path.name} contains no examples.", "Provide a non-empty dataset.", key)
    return count


def check_tokenizer_vocabulary(base: Path) -> None:
    """Reject a serialized tokenizer that can only emit special tokens, before allocating model weights."""
    tokenizer_file = base / "tokenizer.json"
    if not tokenizer_file.is_file():
        return  # Some supported checkpoints use a backend-specific tokenizer format.
    try:
        from tokenizers import Tokenizer
    except ImportError as error:
        raise TrainerError("The training runtime cannot read the checkpoint tokenizer.",
                           "Prepare the managed tokenizer dependency and retry.", "base_model") from error
    try:
        tokenizer = Tokenizer.from_file(str(tokenizer_file))
    except Exception as error:
        raise TrainerError("The checkpoint tokenizer.json could not be loaded.",
                           "Verify the tokenizer files and compatible runtime for this base checkpoint.", "base_model") from error
    special_ids = {index for index, token in tokenizer.get_added_tokens_decoder().items() if token.special}
    if all(index in special_ids for index in tokenizer.get_vocab().values()):
        raise TrainerError("The base tokenizer has no ordinary vocabulary tokens.",
                           "Select a trainable checkpoint with a tokenizer that can represent task text.", "base_model")


def validate_paths(cfg: dict) -> dict:
    """Fail-closed checks carried over from the original trainer."""
    base, out = Path(cfg["base_model"]), Path(cfg["output_dir"])
    if not base.is_dir() or not (base / "config.json").is_file():
        raise TrainerError("The base model folder must be an existing local Hugging Face model with config.json.",
                           "Bind a Hugging Face safetensors checkpoint folder as base_model.", "base_model")
    shards = sorted(base.glob("*.safetensors"))
    if not shards:
        gguf = any(base.glob("*.gguf"))
        raise TrainerError("GGUF inference files are not trainable base safetensors." if gguf
                           else "No *.safetensors weights were found in the base model folder.",
                           "Acquire the original Hugging Face safetensors checkpoint for this model; GGUF files cannot be trained.",
                           "base_model")
    if out.exists():
        raise TrainerError("Refusing to overwrite any prior trainer output.", "Choose an output_dir that does not exist yet.", "output_dir")
    check_tokenizer_vocabulary(base)
    train_n = _sniff_jsonl(Path(cfg["train_dataset"]), "train_dataset")
    eval_n = _sniff_jsonl(Path(cfg["eval_dataset"]), "eval_dataset")
    return {"shards": shards, "train_examples": train_n, "eval_examples": eval_n}


def inspect_weights(shards: list[Path], mlx_quantization: dict | None = None) -> tuple[int, int, bool, int]:
    """Read logical parameter count and resident weight sizes directly from safetensors headers."""
    total = 0
    tensors = {}
    for shard in shards:
        try:
            with open(shard, "rb") as handle:
                (length,) = struct.unpack("<Q", handle.read(8))
                header = json.loads(handle.read(length))
        except Exception as exc:
            raise TrainerError(f"Cannot read the safetensors header of {shard.name}: {exc}",
                               "Re-copy or re-download the checkpoint; the file looks truncated or corrupt.", "base_model")
        tensors.update((name, meta) for name, meta in header.items() if name != "__metadata__")
    packed_counts = {}
    if mlx_quantization:
        for name, meta in tensors.items():
            if not name.endswith(".weight") or meta["dtype"] != "U32":
                continue
            module = name.removesuffix(".weight")
            scales = tensors.get(f"{module}.scales")
            settings = mlx_quantization.get(module, mlx_quantization)
            group_size = settings.get("group_size") if isinstance(settings, dict) else None
            if scales and isinstance(group_size, int) and group_size > 0:
                packed_counts[name] = math.prod(scales["shape"]) * group_size
    auxiliary = {f"{name.removesuffix('.weight')}.{suffix}"
                 for name in packed_counts for suffix in ("scales", "biases")}
    for name, meta in tensors.items():
        if name not in auxiliary:
            total += packed_counts.get(name, math.prod(meta["shape"]))
    stored_bytes = sum(meta["data_offsets"][1] - meta["data_offsets"][0] for meta in tensors.values())
    float_widths = {"F16": 2, "BF16": 2, "F32": 4, "F64": 8}
    compute_width = max((float_widths[meta["dtype"]] for meta in tensors.values()
                         if meta["dtype"] in float_widths), default=4)
    return total, stored_bytes, bool(packed_counts), compute_width


def vocab_size_of(base: Path) -> int | None:
    try:
        v = json.loads((base / "config.json").read_text(encoding="utf-8")).get("vocab_size")
        return int(v) if isinstance(v, int) and v > 0 else None
    except Exception:
        return None


# --------------------------------------------------------------------------- backend selection

def normalize_backend(backend: str) -> str:
    return "cuda-nvidia" if backend == "cuda" else backend


def select_backend(env: dict, cfg: dict) -> tuple[str, list[str]]:
    requested, allow_cpu, notes = cfg["backend"], cfg["allow_cpu"], []
    avail = env["available_backends"]
    hints = "; ".join(p["remedy"] for p in env["problems"] if p["severity"] == "error") or "Run `probe` and follow its remedies."
    if requested == "auto":
        if env["accelerated_backends"]:
            return env["backend"], notes
        if allow_cpu and "cpu" in avail:
            notes.append("No GPU backend is available; training on CPU because allow_cpu is true.")
            return "cpu", notes
        raise TrainerError("No GPU training backend is available and CPU training is not allowed.",
                           hints + " To train on CPU anyway (tiny models only) set allow_cpu to true.", "backend")
    target = normalize_backend(requested)
    if target == "cpu":
        if not allow_cpu:
            raise TrainerError("backend \"cpu\" requires explicit opt-in.", "Set allow_cpu to true (only tiny models are practical on CPU).", "allow_cpu")
        if "cpu" not in avail:
            raise TrainerError("PyTorch is not importable, so CPU training is unavailable.", hints, "backend")
        notes.append("Training on CPU because allow_cpu is true.")
        return "cpu", notes
    if target not in avail:
        raise TrainerError(f"Requested backend \"{requested}\" is not available on this machine.",
                           hints + " This trainer never falls back to another backend when one is requested explicitly.", "backend")
    return target, notes


def resolve_precision(env: dict, cfg: dict, backend: str) -> str:
    p, det = cfg["precision"], env["detail"][backend]
    if backend == "mlx":
        if p != "auto":
            raise TrainerError("MLX uses the dtype stored in the model weights; a fixed precision cannot be forced.",
                               "Set precision to \"auto\" for the mlx backend (use another dtype of the checkpoint if needed).", "precision")
        return "model-dtype"
    if p == "auto":
        if det["bf16"]:
            return "bf16"
        if det["fp16"]:
            return "fp16"
        return "fp32"
    if p == "bf16" and not det["bf16"]:
        raise TrainerError(f"bf16 is not supported on backend {backend}.", "Use precision \"fp16\", \"fp32\" or \"auto\".", "precision")
    if p == "fp16" and not det["fp16"]:
        raise TrainerError(f"fp16 training is not supported on backend {backend}.", "Use precision \"fp32\" or \"auto\".", "precision")
    return p


# --------------------------------------------------------------------------- training: torch path

def _check_cancel(cfg: dict) -> None:
    cf = cfg.get("cancel_file")
    if cf and os.path.exists(cf):
        raise Cancelled()


def _finish_worker(cfg: dict, backend: str, exit_code: int) -> int:
    if backend != "mlx" and cfg.get("isolated_worker_exit", False):
        # Terminal events are already flushed. Native PyTorch shutdown can fault
        # even after a successful result or a normally handled cancellation.
        sys.stderr.flush()
        os._exit(exit_code)
    return exit_code


def generate_dx_calls(cfg: dict, generate) -> list:
    """Run deterministic, answer-key-free generations against the held-out prompts."""
    maximum = cfg["dx_evaluation_max_new_tokens"]
    generations = []
    with open(cfg["eval_dataset"], encoding="utf-8") as handle:
        for line in handle:
            if line.strip():
                _check_cancel(cfg)
                generations.append(generate(json.loads(line)["prompt"], maximum))
    return generations


def save_dx_generations(out: Path, baseline: list, adapter: list) -> None:
    with (out / "dx-generations.json").open("x", encoding="utf-8") as handle:
        json.dump({"base": baseline, "adapter": adapter}, handle, ensure_ascii=True)


def check_torch_architecture(folder: str) -> None:
    from transformers import AutoConfig, AutoModelForCausalLM

    try:
        config = AutoConfig.from_pretrained(folder, local_files_only=True, trust_remote_code=False)
    except (ValueError, OSError):
        raise TrainerError("The offline Transformers runtime cannot load this model configuration.",
                           "Use a checkpoint supported by this Transformers version without custom code.", "base_model") from None
    if type(config) not in AutoModelForCausalLM._model_mapping:
        raise TrainerError(f"Model type '{config.model_type}' has no installed text-generation training architecture.",
                           "Use an original causal language checkpoint or a trainer for this model's task.", "base_model")


def export_merged_checkpoint(cfg: dict, precision: str, out: Path) -> str:
    emit("exporting_merged_checkpoint", device="cpu")
    destination = out / "merged"
    with tempfile.TemporaryDirectory(prefix="merging-", dir=out) as staging:
        target = Path(staging) / "checkpoint"
        command = [sys.executable, __file__, "export-merged", cfg["base_model"],
                   str(out / "adapter"), str(target), precision]
        with subprocess.Popen(command, stdout=sys.stderr) as child:
            try:
                while child.poll() is None:
                    _check_cancel(cfg)
                    try:
                        child.wait(timeout=0.25)
                    except subprocess.TimeoutExpired:
                        continue
            finally:
                if child.poll() is None:
                    child.kill()
                    child.wait()
        _check_cancel(cfg)
        if child.returncode != 0:
            raise TrainerError("The CPU export of the merged checkpoint failed. The reloaded adapter is saved.",
                               "Check the training stderr, available RAM and destination disk space before retrying.")
        target.rename(destination)
    return str(destination)


def cmd_export_merged(args: argparse.Namespace) -> int:
    os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", ACCELERATE_TORCH_DEVICE="cpu")
    import torch
    from peft import PeftModel
    from transformers import AutoModelForCausalLM, AutoTokenizer

    target = Path(args.target)
    target.mkdir()
    dtype = {"bf16": torch.bfloat16, "fp16": torch.float16, "fp32": torch.float32}[args.precision]
    options = dict(local_files_only=True, trust_remote_code=False, device_map={"": "cpu"})
    try:
        base = AutoModelForCausalLM.from_pretrained(args.base, dtype=dtype, **options)
    except TypeError:
        base = AutoModelForCausalLM.from_pretrained(args.base, torch_dtype=dtype, **options)
    adapter = PeftModel.from_pretrained(base, args.adapter, is_trainable=False)
    adapter.merge_and_unload(safe_merge=True).save_pretrained(target, safe_serialization=True, max_shard_size="512MB")
    AutoTokenizer.from_pretrained(args.adapter, local_files_only=True, trust_remote_code=False).save_pretrained(target)
    return _finish_worker({"isolated_worker_exit": True}, "cpu", 0)


def train_torch(cfg: dict, backend: str, precision: str, info: dict, schedule: dict) -> dict:
    device_type = {"cuda-nvidia": "cuda", "rocm": "cuda"}.get(backend, backend)
    os.environ["ACCELERATE_TORCH_DEVICE"] = device_type
    missing = [m for m in ("transformers", "peft", "trl", "datasets") if importlib.util.find_spec(m) is None]
    if missing:
        raise TrainerError(f"Missing Python package(s): {', '.join(missing)}.", f"pip install {' '.join(missing)} (see README.md).")
    import torch
    from datasets import load_dataset
    from peft import LoraConfig
    from transformers import AutoModelForCausalLM, AutoTokenizer, TrainerCallback
    from trl import SFTConfig, SFTTrainer

    if backend == "mps":
        os.environ.setdefault("PYTORCH_ENABLE_MPS_FALLBACK", "1")
    out = Path(cfg["output_dir"])
    out.mkdir(parents=True)  # raises if it appeared meanwhile
    dtype = {"bf16": torch.bfloat16, "fp16": torch.float16, "fp32": torch.float32}[precision]
    mixed_precision = backend not in ("mps", "cpu")

    cache_dir = str(out / "datasets")
    train = load_dataset("json", data_files=cfg["train_dataset"], split="train", cache_dir=cache_dir)
    evaluation = load_dataset("json", data_files=cfg["eval_dataset"], split="train", cache_dir=cache_dir)
    tokenizer = AutoTokenizer.from_pretrained(cfg["base_model"], local_files_only=True, trust_remote_code=False)
    if tokenizer.pad_token is None:
        tokenizer.pad_token = tokenizer.eos_token

    kwargs: dict[str, Any] = {"local_files_only": True, "trust_remote_code": False}
    four = cfg["quantization"] == "4bit"
    if four:
        from transformers import BitsAndBytesConfig
        kwargs["quantization_config"] = BitsAndBytesConfig(
            load_in_4bit=True, bnb_4bit_quant_type=cfg["bnb_4bit_quant_type"],
            bnb_4bit_use_double_quant=cfg["bnb_4bit_double_quant"], bnb_4bit_compute_dtype=dtype)
        kwargs["device_map"] = {"": 0}
    emit("loading_model", backend=backend, precision=precision, quantization=cfg["quantization"])
    try:
        model = AutoModelForCausalLM.from_pretrained(cfg["base_model"], dtype=dtype, **kwargs)
    except TypeError:  # older transformers call the argument torch_dtype
        model = AutoModelForCausalLM.from_pretrained(cfg["base_model"], torch_dtype=dtype, **kwargs)
    if hasattr(model.config, "use_cache"):
        model.config.use_cache = False
    if four:
        from peft import prepare_model_for_kbit_training
        model = prepare_model_for_kbit_training(model, use_gradient_checkpointing=cfg["gradient_checkpointing"])

    sft = dict(
        output_dir=str(out / "checkpoints"), num_train_epochs=schedule["requested_epochs"],
        max_steps=schedule["effective_step_budget"],
        per_device_train_batch_size=cfg["batch_size"], per_device_eval_batch_size=cfg["batch_size"],
        gradient_accumulation_steps=cfg["gradient_accumulation_steps"], learning_rate=cfg["learning_rate"],
        max_length=cfg["max_sequence_length"], eval_strategy="epoch", save_strategy="steps",
        save_steps=cfg["save_steps"], logging_steps=cfg["logging_steps"], report_to="none", seed=cfg["seed"],
        completion_only_loss=True, gradient_checkpointing=cfg["gradient_checkpointing"],
        bf16=(precision == "bf16" and mixed_precision), fp16=(precision == "fp16" and mixed_precision), use_cpu=(backend == "cpu"),
    )
    if cfg["gradient_checkpointing"]:
        sft["gradient_checkpointing_kwargs"] = {"use_reentrant": False}
    adapter = LoraConfig(
        r=cfg["lora_rank"], lora_alpha=cfg["lora_alpha"], lora_dropout=cfg["lora_dropout"], bias="none",
        task_type="CAUSAL_LM", target_modules="all-linear" if cfg["target_modules"] == "auto" else cfg["target_modules"])

    class Progress(TrainerCallback):
        def on_log(self, args, state, control, logs=None, **_):
            logs = logs or {}
            if "loss" in logs:
                loss = float(logs["loss"])
                if not math.isfinite(loss):
                    raise TrainerError("Training loss became NaN/inf.",
                                       "Lower learning_rate, or set precision to \"fp32\" (fp16 on MPS is numerically fragile).", "precision")
                emit("progress", step=int(state.global_step), max_steps=int(state.max_steps), loss=loss,
                     learning_rate=logs.get("learning_rate"), epoch=logs.get("epoch"))

        def on_step_end(self, args, state, control, **_):
            _check_cancel(cfg)

        def on_save(self, args, state, control, **_):
            emit("checkpoint", step=int(state.global_step))

    args = SFTConfig(**sft)
    if args.device.type != device_type:
        raise TrainerError(f"The training stack selected {args.device.type} instead of {device_type}.",
                           "Check the interpreter's PyTorch and Accelerate builds and rerun readiness.", "backend")
    trainer = SFTTrainer(model=model, args=args, train_dataset=train, eval_dataset=evaluation,
                         peft_config=adapter, processing_class=tokenizer, callbacks=[Progress()])

    @torch.inference_mode()
    def generate_tool_call(prompt: str, maximum: int) -> str | None:
        inputs = tokenizer(prompt, return_tensors="pt").to(trainer.model.device)
        prompt_length = inputs["input_ids"].shape[-1]
        max_new_tokens = min(maximum, cfg["max_sequence_length"] - prompt_length)
        if max_new_tokens <= 0:
            return None
        output = trainer.model.generate(**inputs, max_new_tokens=max_new_tokens, do_sample=False,
                                        pad_token_id=tokenizer.pad_token_id)
        return tokenizer.decode(output[0, prompt_length:], skip_special_tokens=True)

    baseline = float(trainer.evaluate().get("eval_loss", float("nan")))
    if not math.isfinite(baseline):
        raise TrainerError("Held-out baseline loss is missing or not finite.", "Check the eval dataset and the precision setting.")
    emit("baseline_eval", eval_loss=baseline)
    dx_baseline = None
    if "dx_evaluation_max_new_tokens" in cfg:
        with trainer.model.disable_adapter():
            dx_baseline = generate_dx_calls(cfg, generate_tool_call)
    result = trainer.train()
    final = float(trainer.evaluate().get("eval_loss", float("nan")))
    if not math.isfinite(final):
        raise TrainerError("Held-out evaluation loss is missing or not finite.", "Lower learning_rate or use precision \"fp32\".")
    adapter_path = str(out / "adapter")
    trainer.model.save_pretrained(adapter_path, safe_serialization=True)
    tokenizer.save_pretrained(adapter_path)
    _check_cancel(cfg)
    emit("verifying_adapter", backend=backend)
    original_adapter = trainer.model.active_adapter
    trainer.model.load_adapter(adapter_path, adapter_name="verification", is_trainable=False)
    trainer.model.set_adapter("verification")
    reloaded_loss = float(trainer.evaluate().get("eval_loss", float("nan")))
    if not math.isclose(final, reloaded_loss, rel_tol=1e-5, abs_tol=1e-6):
        raise TrainerError("Reloading the saved adapter did not reproduce the held-out loss.",
                           "Check the PEFT and PyTorch versions, then rerun the training attempt.")
    if dx_baseline is not None:
        save_dx_generations(out, dx_baseline, generate_dx_calls(cfg, generate_tool_call))
    trainer.model.set_adapter(original_adapter)
    trainer.model.delete_adapter("verification")
    _check_cancel(cfg)
    return {"train_loss": float(result.training_loss), "baseline_eval_loss": baseline, "eval_loss": final,
            "adapter_path": adapter_path, "merged_path": None,
            "schedule_observed": {"steps_completed": int(trainer.state.global_step),
                                  "step_budget": int(trainer.state.max_steps),
                                  "epochs_completed": trainer.state.epoch,
                                  "epoch_ceiling": int(trainer.state.num_train_epochs)},
            "adapter_verification": {"method": "peft_reload_and_evaluate", "device": device_type,
                                     "eval_loss": reloaded_loss}}


# --------------------------------------------------------------------------- training: mlx path

_MLX_LOSS_VALUE = r"[+-]?(?:\d+(?:\.\d*)?(?:e[+-]?\d+)?|nan|inf(?:inity)?)"
_MLX_LEGACY_LOSS = re.compile(rf"\bIter\s+(\d+):\s+(Train|Val)\s+loss\s+({_MLX_LOSS_VALUE})(?=\s|,|$)", re.I)
_MLX_VAL_ROW = re.compile(rf"\s*(\d+)\s+val\s+({_MLX_LOSS_VALUE})\s+\d+(?:\.\d+)?s\s*", re.I)
_MLX_TRAIN_ROW = re.compile(rf"\s*(\d+)\s+({_MLX_LOSS_VALUE})\s+[▲▼]\s+[\d,]+\s+\d+(?:\.\d+)?k\s*", re.I)
_MLX_ANSI = re.compile(r"\x1b\[[0-?]*[ -/]*[@-~]")


def parse_mlx_loss(line: str) -> tuple[int, str, float] | None:
    """Read loss from either MLX-LM's legacy messages or its colored progress table."""
    clean = _MLX_ANSI.sub("", line)
    legacy = _MLX_LEGACY_LOSS.search(clean)
    if legacy:
        return int(legacy[1]), legacy[2].lower(), float(legacy[3])
    validation = _MLX_VAL_ROW.fullmatch(clean)
    if validation:
        return int(validation[1]), "val", float(validation[2])
    training = _MLX_TRAIN_ROW.fullmatch(clean)
    if training:
        return int(training[1]), "train", float(training[2])
    return None


def _mlx_file_digest(path: Path) -> str:
    with path.open("rb") as handle:
        return hashlib.file_digest(handle, "sha256").hexdigest().upper()


def _mlx_completion(row: dict, tokenizer, maximum: int) -> tuple[list[int], int]:
    """Mirror MLX-LM CompletionsDataset with --mask-prompt, without padding or truncation."""
    messages = [{"role": "user", "content": row["prompt"]},
                {"role": "assistant", "content": row["completion"]}]
    tokens = tokenizer.apply_chat_template(messages, tools=row.get("tools"), return_dict=False)
    prompt = tokenizer.apply_chat_template(messages[:-1], tools=row.get("tools"), return_dict=False,
                                           add_generation_prompt=True)
    # A template can still produce role and end markers when it drops all answer text.
    empty_answer = tokenizer.apply_chat_template([messages[0], {"role": "assistant", "content": ""}],
                                                 tools=row.get("tools"), return_dict=False)
    if (not prompt or tokens[:len(prompt)] != prompt or len(tokens) <= len(prompt) or tokens == empty_answer
            or not tokenizer.encode(row["prompt"], add_special_tokens=False)
            or any(type(token) is not int or token < 0 for token in tokens)):
        raise TrainerError("The MLX evaluation template has no consistent prompt and completion boundary.",
                           "Check the checkpoint's chat template and evaluation examples.", "eval_dataset")
    if len(tokens) > maximum:
        raise TrainerError("An MLX validation example exceeds the sequence limit.",
                           "Increase max_sequence_length or prepare shorter examples and retry.", "max_sequence_length")
    return tokens, len(prompt)


def _score_mlx_checkpoint(cfg: dict, validation: Path, adapter: Path | None) -> tuple[dict, float, list]:
    import mlx.core as mx
    import mlx.nn as nn
    from mlx_lm import load

    _check_cancel(cfg)
    model, tokenizer = load(cfg["base_model"], adapter_path=str(adapter) if adapter else None)
    model.eval()
    digest = hashlib.sha256()
    examples = scored_tokens = 0
    loss_sum = 0.0
    with validation.open(encoding="utf-8") as handle:
        for line in handle:
            _check_cancel(cfg)
            if not line.strip():
                continue
            row = json.loads(line, object_pairs_hook=_unique_fields)
            tokens, offset = _mlx_completion(row, tokenizer, cfg["max_sequence_length"])
            digest.update(json.dumps([offset, tokens], separators=(",", ":")).encode("ascii") + b"\n")
            # At position offset - 1 the model predicts the first assistant token.
            output = model(mx.array([tokens[:-1]]))
            if max(tokens) >= output.shape[-1]:
                raise TrainerError("MLX validation tokens fall outside the checkpoint vocabulary.",
                                   "Check the tokenizer and the model checkpoint.", "base_model")
            logits = output[0, offset - 1:, :].astype(mx.float32)
            loss = nn.losses.cross_entropy(logits, mx.array(tokens[offset:]), reduction="sum").item()
            if not math.isfinite(loss) or loss < 0 or not mx.all(mx.isfinite(output)).item():
                raise TrainerError("MLX validation produced an invalid loss.",
                                   "Check the checkpoint and training settings before retrying.")
            del output, logits
            loss_sum += loss
            scored_tokens += len(tokens) - offset
            examples += 1
    _check_cancel(cfg)
    if not scored_tokens or not math.isfinite(loss_sum):
        raise TrainerError("MLX validation produced no usable score.", "Check the validation split.", "eval_dataset")
    generations = []
    if "dx_evaluation_max_new_tokens" in cfg:
        from mlx_lm import generate

        def generate_tool_call(prompt: str, maximum: int) -> str | None:
            max_new_tokens = min(maximum, cfg["max_sequence_length"] - len(tokenizer.encode(prompt)))
            if max_new_tokens <= 0:
                return None
            return generate(model, tokenizer, prompt=prompt, max_tokens=max_new_tokens, verbose=False)

        generations = generate_dx_calls({**cfg, "eval_dataset": str(validation)}, generate_tool_call)
    _check_cancel(cfg)
    return ({"examples": examples, "scored_tokens": scored_tokens, "tokenization_sha256": digest.hexdigest().upper()},
            loss_sum / scored_tokens, generations)


def _verify_mlx_adapter(cfg: dict, expected_examples: int, validation: Path, adapter: Path) -> dict:
    import mlx.core as mx

    def fingerprints() -> dict:
        return {"adapter_sha256": _mlx_file_digest(adapter / "adapters.safetensors"),
                "adapter_config_sha256": _mlx_file_digest(adapter / "adapter_config.json"),
                "evaluation_sha256": _mlx_file_digest(validation)}

    try:
        _check_cancel(cfg)
        files = fingerprints()
        if (_mlx_file_digest(Path(cfg["eval_dataset"])) != files["evaluation_sha256"]
                or _sniff_jsonl(validation, "eval_dataset") != expected_examples):
            raise TrainerError("The MLX validation split changed.", "Recreate the training attempt.", "eval_dataset")
        base, baseline, dx_base = _score_mlx_checkpoint(cfg, validation, None)
        mx.clear_cache()
        measured, loss, dx_adapter = _score_mlx_checkpoint(cfg, validation, adapter)
        mx.clear_cache()
        _check_cancel(cfg)
        if (base != measured or measured["examples"] != expected_examples or fingerprints() != files
                or _mlx_file_digest(Path(cfg["eval_dataset"])) != files["evaluation_sha256"]):
            raise TrainerError("MLX validation inputs or tokenization changed between passes.",
                               "Check the saved weights, tokenizer and validation split before retrying.")
        if "dx_evaluation_max_new_tokens" in cfg:
            save_dx_generations(Path(cfg["output_dir"]), dx_base, dx_adapter)
        return {"method": "mlx_reload_and_evaluate", "device": "mlx", "evaluator": "mlx-chat-completion-v1",
                **files, **measured, "baseline_eval_loss": baseline, "eval_loss": loss}
    except (TrainerError, Cancelled):
        raise
    except Exception as error:
        raise TrainerError(f"MLX checkpoint validation failed ({type(error).__name__}).",
                           "Check the saved adapter, base model, chat template and validation split.") from None


def train_mlx(cfg: dict, info: dict, schedule: dict) -> dict:
    """Train with MLX-LM and measure the final saved weights separately from the training loop."""
    out = Path(cfg["output_dir"])
    out.mkdir(parents=True)
    data = out / "mlx_data"
    data.mkdir()
    shutil.copyfile(cfg["train_dataset"], data / "train.jsonl")
    shutil.copyfile(cfg["eval_dataset"], data / "valid.jsonl")
    adapter_dir = out / "adapter"
    lora_parameters = {"rank": cfg["lora_rank"], "scale": cfg["lora_alpha"] / cfg["lora_rank"], "dropout": cfg["lora_dropout"]}
    lines = ["lora_parameters:"] + [f"  {k}: {v}" for k, v in lora_parameters.items()]
    if cfg["target_modules"] != "auto":
        lines.append("  keys: " + json.dumps(cfg["target_modules"]))
    (out / "mlx_lora_config.yaml").write_text("\n".join(lines) + "\n", encoding="utf-8")
    cmd = [sys.executable, "-m", "mlx_lm.lora", "--model", cfg["base_model"], "--train", "--data", str(data),
           "--fine-tune-type", "lora", "--adapter-path", str(adapter_dir), "-c", str(out / "mlx_lora_config.yaml"),
           "--iters", str(schedule["effective_step_budget"]), "--batch-size", str(cfg["batch_size"]),
           "--learning-rate", repr(float(cfg["learning_rate"])), "--max-seq-length", str(cfg["max_sequence_length"]),
           "--num-layers", str(cfg["mlx_num_layers"]), "--seed", str(cfg["seed"]),
           "--steps-per-report", str(cfg["logging_steps"]), "--save-every", str(cfg["save_steps"]),
           "--steps-per-eval", str(cfg["max_steps"]), "--val-batches", "-1",
           "--grad-accumulation-steps", str(cfg["gradient_accumulation_steps"]), "--mask-prompt"]
    if cfg["gradient_checkpointing"]:
        cmd.append("--grad-checkpoint")
    env = dict(os.environ, HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1", PYTHONUNBUFFERED="1")
    emit("loading_model", backend="mlx")
    proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, env=env, bufsize=1)
    validation_losses: dict[int, float] = {}
    train_loss = last_reported_step = None
    assert proc.stdout is not None
    try:
        for line in proc.stdout:
            report = parse_mlx_loss(line)
            if report is not None:
                step, kind, loss = report
                if not math.isfinite(loss):
                    raise TrainerError("Training loss became NaN/inf.", "Lower learning_rate or use a smaller model.", "learning_rate")
                if kind == "train":
                    last_reported_step, train_loss = step, loss
                    emit("progress", step=step, max_steps=cfg["max_steps"], loss=loss)
                else:
                    validation_losses[step] = loss
                    emit("eval", step=step, eval_loss=loss)
            _check_cancel(cfg)
    except (Exception, KeyboardInterrupt):
        proc.kill()
        proc.wait()
        raise
    finally:
        proc.stdout.close()
    if proc.wait() != 0:
        raise TrainerError("mlx_lm.lora failed. No adapter was verified.",
                           "Check the MLX-LM installation, model architecture and training settings.")
    budget = schedule["effective_step_budget"]
    if last_reported_step != budget or 1 not in validation_losses or budget not in validation_losses:
        raise TrainerError("MLX-LM did not report the expected training and validation iterations.",
                           "Check the MLX-LM version and progress format before retrying.")
    _check_cancel(cfg)
    emit("verifying_adapter", backend="mlx")
    receipt = _verify_mlx_adapter(cfg, info["eval_examples"], data / "valid.jsonl", adapter_dir)
    return {"train_loss": train_loss, "baseline_eval_loss": receipt["baseline_eval_loss"], "eval_loss": receipt["eval_loss"],
            "adapter_path": str(adapter_dir), "merged_path": None,
            "schedule_observed": {"last_reported_step": last_reported_step,
                                  "initial_in_loop_eval_loss": validation_losses[1],
                                  "last_in_loop_eval_loss": validation_losses[budget]},
            "adapter_verification": receipt}


# --------------------------------------------------------------------------- train command

def training_schedule(cfg: dict[str, Any], backend: str) -> dict[str, Any]:
    return {"mode": "mlx_iterations" if backend == "mlx" else "optimizer_steps",
            "requested_epochs": cfg["epochs"], "requested_max_steps": cfg["max_steps"],
            "effective_step_budget": cfg["max_steps"], "epochs_control_stop": False,
            "batch_size": cfg["batch_size"], "gradient_accumulation_steps": cfg["gradient_accumulation_steps"]}


def publish_training_metrics(out: Path, metrics: dict) -> None:
    (out / "metrics.json").write_text(json.dumps(metrics, indent=2), encoding="utf-8")
    emit("result", status="adapter_ready", **metrics)


def cmd_train(args: argparse.Namespace) -> int:
    if args.check_only:
        return cmd_train_worker(args)
    cfg = load_config(args.config)
    out = Path(cfg["output_dir"])
    _check_cancel(cfg)
    # Release the training process and its accelerator allocations before starting a CPU export.
    exit_code = subprocess.call([sys.executable, __file__, "train-worker", args.config])
    if exit_code != 0:
        return exit_code
    pending = out / _PENDING_EXPORT_METRICS
    if pending.is_file():
        metrics = json.loads(pending.read_text(encoding="utf-8"))
        metrics["merged_path"] = export_merged_checkpoint(cfg, metrics["precision"], out)
        pending.unlink()
        publish_training_metrics(out, metrics)
    return 0


def cmd_train_worker(args: argparse.Namespace) -> int:
    os.environ["HF_HUB_OFFLINE"] = "1"
    os.environ["HF_DATASETS_OFFLINE"] = "1"
    os.environ["TRANSFORMERS_OFFLINE"] = "1"
    os.environ["WANDB_DISABLED"] = "true"
    cfg = load_config(args.config)
    if "async_weight_loading" in cfg:
        os.environ["HF_DEACTIVATE_ASYNC_LOAD"] = "0" if cfg["async_weight_loading"] else "1"
        os.environ["HF_ENABLE_PARALLEL_LOADING"] = "true" if cfg["async_weight_loading"] else "false"
    info = validate_paths(cfg)
    env = detect()
    backend, notes = select_backend(env, cfg)
    for n in notes:
        emit("notice", message=n)
    precision = resolve_precision(env, cfg, backend)
    four = cfg["quantization"] == "4bit"
    if four and not (backend == "cuda-nvidia" and env["four_bit_available"]):
        raise TrainerError("4-bit QLoRA needs an NVIDIA CUDA GPU with bitsandbytes installed.",
                           "Install bitsandbytes on the NVIDIA machine, or set quantization to \"none\" (ROCm, MPS, MLX and CPU do not support it here).",
                           "quantization")
    if four:
        for key in ("bnb_4bit_quant_type", "bnb_4bit_double_quant"):
            if key not in cfg:
                raise _missing(key, "a value (required when quantization is \"4bit\")")
    if backend == "mlx":
        if four:
            raise TrainerError("quantization \"4bit\" is not applied by the mlx backend.",
                               "Use an already MLX-quantized checkpoint as base_model and set quantization to \"none\".", "quantization")
        if cfg["max_steps"] < cfg["gradient_accumulation_steps"]:
            raise TrainerError("The MLX schedule would make no optimizer update.",
                               "Allow at least one full gradient accumulation interval.", "max_steps")
        if not isinstance(cfg.get("mlx_num_layers"), int) or isinstance(cfg.get("mlx_num_layers"), bool):
            raise _missing("mlx_num_layers", "an integer (number of layers to adapt, -1 for all; required for the mlx backend)")
    model_path = Path(cfg["base_model"])
    if backend != "mlx" and importlib.util.find_spec("transformers") is not None:
        check_torch_architecture(cfg["base_model"])
    model_config = json.loads((model_path / "config.json").read_text(encoding="utf-8")) if backend == "mlx" else None
    mlx_quantization = model_config.get("quantization") if isinstance(model_config, dict) else None
    if not isinstance(mlx_quantization, dict):
        mlx_quantization = None
    params, stored_bytes, mlx_packed, compute_width = inspect_weights(info["shards"], mlx_quantization)
    est = estimate_report(
        env, backend, params / 1e9, cfg["lora_rank"],
        tokens_per_step=cfg["batch_size"] * cfg["max_sequence_length"],
        gradient_checkpointing=cfg["gradient_checkpointing"], vocab_size=vocab_size_of(model_path),
        checkpoint_bytes=stored_bytes if backend == "mlx" else None,
        checkpoint_is_quantized=mlx_packed, checkpoint_compute_bytes=compute_width)
    if backend == "mlx":
        chosen = est["checkpoint"]
    elif four:
        chosen = est["qlora_4bit"]
    elif precision == "fp32":
        chosen = est["lora_fp32"]
    else:
        chosen = est["lora_16bit"]
    emit("preflight", backend=backend, device_name=env["detail"][backend]["device_name"], precision=precision,
         quantization=cfg["quantization"], prequantized_mlx=mlx_packed, parameters_billions=round(params / 1e9, 4),
         estimated_need_mib=chosen["need_mib"], available_mib=est["available_mib"], verdict=chosen["verdict"],
         train_examples=info["train_examples"], eval_examples=info["eval_examples"])
    if chosen["verdict"] == "does-not-fit" and not cfg.get("force", False):
        raise TrainerError(
            f"The model is estimated to need {chosen['need_mib']} MiB but only {est['available_mib']} MiB is available on {backend}.",
            "Use a smaller model, a smaller lora_rank/batch_size/max_sequence_length, enable gradient_checkpointing"
            + ("" if four else ", or quantization \"4bit\" on an NVIDIA GPU") + ". Set \"force\": true to try anyway.", "force")
    if chosen["verdict"] == "unknown":
        emit("notice", message="Available memory could not be determined; the memory pre-flight was skipped.")
    if chosen["verdict"] == "tight":
        emit("notice", message="Memory is tight; out-of-memory failures are possible.")
    schedule = training_schedule(cfg, backend)
    emit("schedule", **schedule)
    if args.check_only:
        emit("check_ok", backend=backend, precision=precision, schedule=schedule)
        return 0

    sys.stdout = sys.stderr
    emit("start", backend=backend, max_steps=schedule["effective_step_budget"])
    try:
        _check_cancel(cfg)
        res = train_mlx(cfg, info, schedule) if backend == "mlx" else train_torch(cfg, backend, precision, info, schedule)
        _check_cancel(cfg)
    except Cancelled:
        emit("cancelled")
        return _finish_worker(cfg, backend, 3)
    metrics = {**res, "train_examples": info["train_examples"], "eval_examples": info["eval_examples"],
               "epochs_requested": cfg["epochs"], "steps_requested": cfg["max_steps"], "backend": backend,
               "precision": precision, "quantization": cfg["quantization"], "adapter_type": "LoRA",
               "schedule": schedule, "runtime": {"python": sys.version.split()[0], "packages": {
                   name: _dist_version(name) for name in (("mlx", "mlx-lm") if backend == "mlx" else
                                                          ("torch", "transformers", "trl", "peft", "accelerate"))}},
               "requires_independent_benchmark": True}
    out = Path(cfg["output_dir"])
    if backend != "mlx" and not four:
        # A quantized base cannot be merged losslessly. Its verified adapter is the final artifact.
        (out / _PENDING_EXPORT_METRICS).write_text(json.dumps(metrics, indent=2), encoding="utf-8")
    else:
        publish_training_metrics(out, metrics)
    return _finish_worker(cfg, backend, 0)


def cmd_convert_gguf(args: argparse.Namespace) -> int:
    os.environ["HF_HUB_OFFLINE"] = "1"
    os.environ["TRANSFORMERS_OFFLINE"] = "1"
    source, target = Path(args.blob).resolve(), Path(args.checkpoint).resolve()
    if not source.is_file() or target.exists() or source.parent == target.parent:
        raise TrainerError("The GGUF conversion needs a local model blob and a new checkpoint directory in the training attempt.",
                           "Verify the Ollama model store and start a new attempt.")
    with source.open("rb") as stream:
        if stream.read(4) != b"GGUF":
            raise TrainerError("The model layer is not GGUF.", "Use the original safetensors checkpoint for this served model.")
    try:
        import torch
        from gguf import GGUFReader
        from transformers import AutoModelForCausalLM, AutoTokenizer
        from transformers.utils.quantization_config import GgufConfig
    except ImportError:
        raise TrainerError("The managed runtime lacks GGUF conversion dependencies.",
                           "Prepare PyTorch LoRA dependencies with gguf and a Transformers version that supports GgufConfig.") from None
    reader = GGUFReader(str(source))
    # Allow for dense BF16 weights plus FP32 conversion buffers and the serialized checkpoint.
    parameters = sum(int(tensor.n_elements) for tensor in reader.tensors)
    del reader
    _, ram = _ram_mib()
    if (ram is not None and parameters * 8 > ram * MIB
            or parameters * 3 > shutil.disk_usage(target.parent).free):
        raise TrainerError("The training host has insufficient available RAM or disk space for dense GGUF conversion.",
                           "Use a training host with more memory and storage, or a supported original checkpoint.")
    emit("converting_gguf", parameters=parameters)
    load_options = dict(gguf_file=str(source), local_files_only=True, trust_remote_code=False)
    tokenizer = AutoTokenizer.from_pretrained(str(source.parent), **load_options)
    model, loading = AutoModelForCausalLM.from_pretrained(
        str(source.parent), device_map={"": "cpu"}, dtype=torch.bfloat16,
        quantization_config=GgufConfig(dequantize=True), output_loading_info=True, **load_options)
    if loading.get("missing_keys") or loading.get("mismatched_keys") or loading.get("error_msgs"):
        raise TrainerError("The converter could not reconstruct all required model weights.",
                           "Use the original safetensors checkpoint or a compatible managed runtime.")
    target.mkdir()
    tokenizer.save_pretrained(target)
    model.save_pretrained(target, safe_serialization=True)
    emit("result", status="checkpoint_ready", architecture=model.config.model_type,
         gguf_package=_dist_version("gguf"), transformers_package=_dist_version("transformers"))
    return 0


# --------------------------------------------------------------------------- entry point

def main(argv: list[str] | None = None) -> int:
    global _OUT
    parser = argparse.ArgumentParser(description="LocalGPT hardware-portable offline LoRA trainer")
    sub = parser.add_subparsers(dest="command", required=True)
    p = sub.add_parser("probe", help="describe this machine as one JSON object")
    p.add_argument("--backend", choices=list(REQUIRED["backend"]), default="auto")
    p.add_argument("--allow-cpu", action="store_true")
    p.add_argument("--parameters-billions", type=float)
    p.add_argument("--lora-rank", type=int)
    p.add_argument("--tokens-per-step", type=int)
    p.add_argument("--no-gradient-checkpointing", action="store_true")
    t = sub.add_parser("train", help="train from one JSON config file")
    t.add_argument("config")
    t.add_argument("--check-only", action="store_true", help="validate and run the memory pre-flight, then stop")
    worker = sub.add_parser("train-worker")
    worker.add_argument("config")
    worker.set_defaults(check_only=False)
    for operation in ("train-image-lora", "verify-image-lora"):
        sub.add_parser(operation, help="run the maintained offline Stable Diffusion adapter").add_argument("config")
    for operation in ("train-whisper-lora", "verify-whisper-lora"):
        sub.add_parser(operation, help="run the maintained offline multilingual Whisper adapter").add_argument("config")
    for operation in ("train-video-lora", "verify-video-lora"):
        sub.add_parser(operation, help="run the maintained offline CogVideoX adapter").add_argument("config")
    conversion = sub.add_parser("convert-gguf", help="convert a verified local GGUF model layer to safetensors")
    conversion.add_argument("blob")
    conversion.add_argument("checkpoint")
    export = sub.add_parser("export-merged", help="export a local PEFT adapter as a merged CPU checkpoint")
    export.add_argument("base")
    export.add_argument("adapter")
    export.add_argument("target")
    export.add_argument("precision", choices=("bf16", "fp16", "fp32"))
    try:
        args = parser.parse_args(argv)
    except SystemExit as exc:
        if exc.code not in (0, None):
            emit_error(TrainerError("Invalid command line.", "Run with --help.", code=1))
            return 1
        return 0
    _OUT = sys.stdout
    sys.stdout = sys.stderr  # keep stdout JSON-only
    try:
        if args.command == "probe":
            return cmd_probe(args)
        if args.command == "convert-gguf":
            return cmd_convert_gguf(args)
        if args.command == "export-merged":
            return cmd_export_merged(args)
        if args.command in {"train-image-lora", "verify-image-lora"}:
            from localgpt_image_lora import run_image_lora
            return run_image_lora(args.config, args.command == "verify-image-lora", emit)
        if args.command in {"train-whisper-lora", "verify-whisper-lora"}:
            from localgpt_whisper_lora import run_whisper_lora
            return run_whisper_lora(args.config, args.command == "verify-whisper-lora", emit)
        if args.command in {"train-video-lora", "verify-video-lora"}:
            from localgpt_video_lora import run_video_lora
            return run_video_lora(args.config, args.command == "verify-video-lora", emit)
        if args.command == "train-worker":
            return cmd_train_worker(args)
        return cmd_train(args)
    except TrainerError as err:
        emit_error(err)
        return err.code
    except Cancelled:
        emit("cancelled")
        return 3
    except Exception as exc:  # unexpected: still a single JSON error object
        emit_error(TrainerError(f"{type(exc).__name__}: {exc}"[:600],
                                "See the stderr log for the traceback; run `probe` to check the environment.", code=2))
        import traceback
        traceback.print_exc(file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
