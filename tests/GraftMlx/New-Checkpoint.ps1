param([string]$Python, [string]$Scratch, [ValidateSet(2, 3)][int]$Rank = 2)
$ErrorActionPreference = 'Stop'
@'
"""Generate a tiny offline Qwen2 checkpoint and two unequal-length validation rows."""
import json
from pathlib import Path
import sys

import mlx.core as mx
from mlx.utils import tree_flatten
from mlx_lm.models.qwen2 import Model, ModelArgs
from transformers import Qwen2Tokenizer


def prepare(root: Path):
    base = root / "base"
    base.mkdir()
    job = root / "training" / "fixture"
    job.mkdir(parents=True)
    words = "<|endoftext|> <end> U A r b g 1 2 3 4 5 6 7 8 9".split()
    tokenizer = Qwen2Tokenizer(
        vocab={word: i for i, word in enumerate(words)}, merges=[], eos_token="<end>",
        chat_template=("{% for m in messages %}{{ 'U' if m.role == 'user' else 'A' }}{{ m.content }}<end>{% endfor %}"
                       "{% if add_generation_prompt %}A{% endif %}"))
    tokenizer.save_pretrained(base)
    config = dict(model_type="qwen2", hidden_size=16, num_hidden_layers=1, intermediate_size=32,
                  num_attention_heads=2, num_key_value_heads=1, rms_norm_eps=1e-6, vocab_size=len(words))
    mx.random.seed(123)
    model = Model(ModelArgs(**config))
    mx.save_safetensors(str(base / "model.safetensors"), dict(tree_flatten(model.parameters())))
    (base / "config.json").write_text(json.dumps({**config, "eos_token_id": 1}), encoding="utf-8")
    for file, pairs in (("train", [("1", "r"), ("2", "gb"), ("3", "b"), ("4", "r")]),
                        ("eval", [("5", "r"), ("67", "gbr")])):
        (job / f"{file}.jsonl").write_text("".join(json.dumps(dict(prompt=p, completion=c)) + "\n" for p, c in pairs),
                                          encoding="utf-8")
    recipe = dict(epochs=1, max_steps=4, learning_rate=0.01, lora_rank=2, lora_alpha=4, lora_dropout=0.0,
                  target_modules="auto", max_sequence_length=32, batch_size=1, gradient_accumulation_steps=2,
                  gradient_checkpointing=False, precision="auto", quantization="none", backend="mlx", allow_cpu=False,
                  seed=123, save_steps=2, logging_steps=1, mlx_num_layers=1)
    # The second fixture shares the checkpoint, prompts and target modules but has a different rank and scale.
    if sys.argv[2] == "3":
        recipe.update(lora_rank=3, lora_alpha=3, seed=321)
    (root / "recipe.json").write_text(json.dumps(recipe), encoding="utf-8")


if __name__ == "__main__":
    prepare(Path(sys.argv[1]))
'@ | & $Python -I -B - $Scratch $Rank
if ($LASTEXITCODE -ne 0) { throw 'Synthetic MLX checkpoint preparation failed.' }
