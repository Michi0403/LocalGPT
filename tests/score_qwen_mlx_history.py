"""CPU-only teacher-forced loss on the two pinned MLX validation splits, with no model server or generation."""
import argparse
import json
from pathlib import Path
import struct

import numpy as np
from tokenizers import Tokenizer

from verify_qwen_mlx_history import ATTEMPTS, FIRST, FINAL, audit, require


class Tensors:
    """Read one matrix at a time from the audited BF16 base or FP32 adapter."""

    def __init__(self, stream, dtype):
        self.stream = stream
        self.dtype = dtype
        length, = struct.unpack("<Q", stream.read(8))
        require(0 < length < 65536, "bad header length")
        self.header = json.loads(stream.read(length))
        self.start = stream.tell()

    def read(self, key, rows=None):
        spec = self.header[key]
        require(spec["dtype"] == self.dtype, "unexpected precision")
        shape = spec["shape"]
        first, end = spec["data_offsets"]
        size = 2 if self.dtype == "BF16" else 4
        require(end - first == size * np.prod(shape), "inconsistent tensor extent")
        if rows is not None:
            lo, hi = rows
            require(0 <= lo < hi <= shape[0] and len(shape) == 2, "invalid embedding range")
            first += size * shape[1] * lo
            end = first + size * shape[1] * (hi - lo)
            shape = (hi - lo, shape[1])
        self.stream.seek(self.start + first)
        raw = self.stream.read(end - first)
        if self.dtype == "BF16":
            return (np.frombuffer(raw, "<u2").astype("<u4") << 16).view("<f4").reshape(shape)
        return np.frombuffer(raw, "<f4").reshape(shape)


def encode(tokenizer, row):
    # The pinned tokenizer's no-tools branch, without executing a template from disk.
    prefix = ("<|im_start|>system\nYou are Qwen, created by Alibaba Cloud. You are a helpful assistant."
              "<|im_end|>\n<|im_start|>user\n" + row["prompt"] + "<|im_end|>\n<|im_start|>assistant\n")
    prompt = tokenizer.encode(prefix, add_special_tokens=False).ids
    sequence = tokenizer.encode(prefix + row["completion"] + "<|im_end|>\n", add_special_tokens=False).ids
    require(sequence[:len(prompt)] == prompt and len(prompt) + 2 < len(sequence) < 512 and
            sequence[-2:] == [151645, 198], "ambiguous or truncated mask")
    return sequence, len(prompt)


def norm(x, weight):
    return x * (1 / np.sqrt(np.mean(x * x, axis=-1, keepdims=True) + np.float32(1e-6))) * weight


def layers(base, adapter, x, indices):
    length = x.shape[0]
    phase = np.outer(np.arange(length), 1_000_000.0 ** (-np.arange(32) / 32))
    cos, sin = np.cos(phase).astype(np.float32), np.sin(phase).astype(np.float32)
    future = np.triu(np.ones((length, length), dtype=bool), 1)

    def rotate(t):
        a, b = np.split(t, 2, axis=-1)
        return np.concatenate([a * cos - b * sin, b * cos + a * sin], axis=-1)

    def project(values, key, bias=False):
        name = f"model.layers.{index}.{key}_proj"
        result = values @ base.read(name + ".weight").T
        if bias:
            result += base.read(name + ".bias")
        if adapter is not None:
            result += 2 * ((values @ adapter.read(name + ".lora_a")) @ adapter.read(name + ".lora_b"))
        return result

    for index in indices:
        prefix = f"model.layers.{index}."
        z = norm(x, base.read(prefix + "input_layernorm.weight"))
        q, k, v = (project(z, "self_attn." + key, True).reshape(length, -1, 64).transpose(1, 0, 2)
                   for key in ("q", "k", "v"))
        logits = rotate(q) @ np.repeat(rotate(k), 7, axis=0).transpose(0, 2, 1) / 8
        logits[:, future] = -np.inf
        weights = np.exp(logits - logits.max(axis=-1, keepdims=True))
        weights /= weights.sum(axis=-1, keepdims=True)
        attention = weights @ np.repeat(v, 7, axis=0)
        x = x + project(attention.transpose(1, 0, 2).reshape(length, -1), "self_attn.o")
        z = norm(x, base.read(prefix + "post_attention_layernorm.weight"))
        gate = project(z, "mlp.gate")
        x = x + project(project(z, "mlp.up") * (gate / (1 + np.exp(-gate))), "mlp.down")
    return x


def score_head(base, hidden, targets):
    # The embedding table is tied to the output head. Stream vocab blocks to bound memory.
    z = norm(hidden, base.read("model.norm.weight"))
    log_sum = np.full(len(z), -np.inf)
    correct = np.full(len(z), np.nan)
    maximum = np.full(len(z), -np.inf)
    predicted = np.zeros(len(z), dtype=np.int64)
    for start in range(0, 151936, 2048):
        end = min(start + 2048, 151936)
        logits = z @ base.read("model.embed_tokens.weight", (start, end)).T
        found = (targets >= start) & (targets < end)
        correct[found] = logits[found, targets[found] - start]
        peak = logits.max(axis=1)
        improved = peak > maximum
        predicted[improved] = start + logits[improved].argmax(axis=1)
        maximum = np.maximum(peak, maximum)
        block = peak + np.log(np.exp(logits - peak[:, None]).sum(axis=1, dtype=np.float64))
        log_sum = np.logaddexp(log_sum, block)
    result = log_sum - correct
    require(np.isfinite(result).all() and (result >= -1e-5).all(), "nonfinite or unscored targets")
    return result, predicted == targets


def compare(model, folder):
    tokenizer = Tokenizer.from_file(str(model / "tokenizer.json"))
    values, matches = [[], [], []], [[], [], []]
    directory = folder / "output/adapter"
    with ((model / "model.safetensors").open("rb") as weights,
          (directory / FIRST).open("rb") as early,
          (directory / FINAL).open("rb") as final):
        base = Tensors(weights, "BF16")
        versions = (None, Tensors(early, "F32"), Tensors(final, "F32"))
        for line in (folder / "eval.jsonl").read_bytes().splitlines():
            ids, offset = encode(tokenizer, json.loads(line))
            embedding = np.vstack([base.read("model.embed_tokens.weight", (i, i + 1)) for i in ids])
            shared = layers(base, None, embedding, range(16))
            # MLX-LM 0.32.2 counts a zero-padded target at index len(ids). Keep it separate.
            targets = np.asarray(ids[offset:] + [0])
            for i, active in enumerate(versions):
                hidden = layers(base, active, shared, range(16, 24))
                loss, hit = score_head(base, hidden[offset - 1:], targets)
                values[i].append(loss)
                matches[i].append(hit[:-1])
    for label, rows, hits in zip(("base", "iteration 30", "final"), values, matches):
        real = np.concatenate([r[:-1] for r in rows])
        content = np.concatenate([row[:-2] for row in hits])
        print(f"{label}, {np.concatenate(hits).sum()}/{len(real)} top-1 tokens, "
              f"{sum(bool(row.all()) for row in hits)}/{len(hits)} all-token matches, "
              f"mean loss {real.mean():.6f}, with MLX padding convention {np.concatenate(rows).mean():.6f}")
        print(f"Excluding the end marker and newline, {content.sum()}/{len(content)} top-1 tokens, "
              f"{sum(bool(row[:-2].all()) for row in hits)}/{len(hits)} all-token matches")
    print("Final rows with lower unpadded loss than base",
          sum(b[:-1].mean() < a[:-1].mean() for a, b in zip(values[0], values[-1])), "of", len(values[0]))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("profile", type=Path)
    root = parser.parse_args().profile
    audit(root)
    for kind, attempt, *_ in ATTEMPTS:
        print(kind)
        folder, = (root / "ModelTraining").glob("qa-qwen25-05b-r3-*/attempts/" + attempt)
        compare(root / "LocalAiRuntime/Models/5f2612cdbdc0b0d84d05", folder)
