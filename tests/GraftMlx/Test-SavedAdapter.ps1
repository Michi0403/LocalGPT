[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Python,
    [Parameter(Mandatory)][string]$Scratch,
    [Parameter(Mandatory)][string]$Trainer
)

$ErrorActionPreference = 'Stop'
@'
"""Check an isolated GraftMlx attempt against one-prefix-at-a-time CPU scores."""
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import shutil
import sys
import tempfile
import unittest
from unittest.mock import patch

import mlx.core as mx
from mlx_lm import load

mx.set_default_device(mx.cpu)
root = Path(sys.argv[1])
spec = importlib.util.spec_from_file_location("trainer", sys.argv[2])
trainer = importlib.util.module_from_spec(spec)
spec.loader.exec_module(trainer)
attempt, = (root / "training").glob("*/attempts/*")
if attempt.parent.parent.name != "fixture" and not attempt.parent.parent.name.startswith("exchange-v1-"):
    raise ValueError("Unexpected synthetic job folder")
cfg = json.loads((attempt / "config.json").read_text())
output = attempt / "output"
validation = output / "mlx_data/valid.jsonl"
adapter = output / "adapter"
metrics = json.loads((output / "metrics.json").read_text())
# Explicit token IDs, independent of the training template renderer and its mask.
examples = [(4, [2, 11, 1, 3, 4, 1]), (5, [2, 12, 13, 1, 3, 6, 5, 4, 1])]


def reference(path, base=root / "base"):
    model, _ = load(str(base), adapter_path=str(path) if path else None)
    model.eval()
    losses = []
    for offset, row in examples:
        for index in range(offset, len(row)):
            scores = model(mx.array([row[:index]]))[0, -1].tolist()
            losses.append(math.log(math.fsum(math.exp(x) for x in scores)) - scores[row[index]])
    return math.fsum(losses) / len(losses)


class SavedAdapter(unittest.TestCase):
    def test_reference(self):
        proof = metrics["adapter_verification"]
        packed = "".join(json.dumps(pair, separators=(",", ":")) + "\n" for pair in examples)
        self.assertEqual(proof["tokenization_sha256"], hashlib.sha256(packed.encode()).hexdigest().upper())
        self.assertEqual((proof["examples"], proof["scored_tokens"]), (2, 6))
        for key, path in [("baseline_eval_loss", None), ("eval_loss", adapter)]:
            actual = reference(path)
            self.assertAlmostEqual(proof[key], actual, delta=1e-5)
            self.assertEqual(metrics[key], proof[key])
            print(f"{key} per-prefix CPU {actual:.7f}, MLX receipt {proof[key]:.7f}")
        self.assertNotEqual(proof["eval_loss"], metrics["schedule_observed"]["last_in_loop_eval_loss"])

    def test_truncation(self):
        with self.assertRaises(trainer.TrainerError) as error:
            trainer._verify_mlx_adapter({**cfg, "max_sequence_length": 8}, 2, validation, adapter)
        self.assertEqual(error.exception.key, "max_sequence_length")

    @unittest.skipUnless(attempt.parent.parent.name.startswith("exchange-v1-"), "ordinary training fixture")
    def test_portable_reload(self):
        # A recipient can hold other adapters. Follow the exact manifest emitted by this training attempt.
        exported, = (root / "LearningExchange/outgoing").iterdir()
        received = root / "recipient/LearningExchange/library" / exported.name
        manifest_bytes = (received / "manifest.json").read_bytes()
        self.assertEqual(exported.name, hashlib.sha256(manifest_bytes).hexdigest().upper())
        self.assertEqual(manifest_bytes, (exported / "manifest.json").read_bytes())
        self.assertEqual({p.name for p in received.iterdir()},
                         {"manifest.json", "adapters.safetensors", "adapter_config.json"})
        self.assertEqual((received / "adapters.safetensors").read_bytes(),
                         (adapter / "adapters.safetensors").read_bytes())
        settings = json.loads((received / "adapter_config.json").read_text())
        self.assertEqual(set(settings), {"fine_tune_type", "num_layers", "lora_parameters"})
        self.assertEqual(set(settings["lora_parameters"]), {"rank", "scale", "dropout"})
        base = root / "recipient/base"
        manifest = json.loads(manifest_bytes)
        self.assertEqual(manifest["schema"], 2)
        parts = [{"name": p.name, "bytes": p.stat().st_size,
                  "sha256": hashlib.sha256(p.read_bytes()).hexdigest().upper()} for p in sorted(base.iterdir())]
        digest = hashlib.sha256(json.dumps(parts, separators=(",", ":")).encode()).hexdigest().upper()
        self.assertEqual(digest, manifest["checkpoint"])
        from transformers import AutoTokenizer
        def prompt_ids(folder):
            tok = AutoTokenizer.from_pretrained(str(folder), local_files_only=True, trust_remote_code=False)
            return list(tok.apply_chat_template([dict(role="user", content="5")], tokenize=True,
                                                add_generation_prompt=True, return_dict=False))
        self.assertEqual(prompt_ids(base), examples[0][1][:examples[0][0]])
        with tempfile.TemporaryDirectory(dir=root) as tmp:
            changed = Path(tmp) / "changed"
            shutil.copytree(base, changed)
            template = changed / "chat_template.jinja"
            template.write_bytes(b"1" + template.read_bytes())
            self.assertNotEqual(prompt_ids(base), prompt_ids(changed))
        for path, key in [(received, "eval_loss"), (None, "baseline_eval_loss"), (received, "eval_loss")]:
            self.assertAlmostEqual(reference(path, base), metrics[key], delta=1e-5)
        print("Portable MLX reload, fresh base and adapter reapplication matched all six target scores in aggregate.")

    def test_missing_targets(self):
        class Tokenizer:
            def apply_chat_template(self, messages, **options):
                return [2, 3] if len(messages) == 1 else [2, 3, 1]
        with self.assertRaises(trainer.TrainerError):
            trainer._mlx_completion({"prompt": "5", "completion": "r"}, Tokenizer(), 32)

    def test_bad_split(self):
        for config, count in [(cfg, 1), ({**cfg, "eval_dataset": cfg["train_dataset"]}, 2)]:
            with self.assertRaises(trainer.TrainerError):
                trainer._verify_mlx_adapter(config, count, validation, adapter)

    def test_cancel(self):
        with self.assertRaises(trainer.Cancelled):
            trainer._verify_mlx_adapter({**cfg, "cancel_file": str(validation)}, 2, validation, adapter)

    def test_bad_adapter(self):
        with tempfile.TemporaryDirectory(dir=root) as folder:
            broken = Path(folder)
            shutil.copyfile(adapter / "adapter_config.json", broken / "adapter_config.json")
            mx.save_safetensors(str(broken / "adapters.safetensors"), {"invalid": mx.zeros((2, 1))})
            with self.assertRaises(trainer.TrainerError) as error:
                trainer._verify_mlx_adapter(cfg, 2, validation, broken)
            self.assertIn("checkpoint validation failed", error.exception.error)
            self.assertNotIn(folder, error.exception.error)

    def test_nonfinite_forward(self):
        class InvalidModel:
            def eval(self):
                pass
            def __call__(self, x):
                return mx.full((1, x.shape[-1], 16), float("nan"))
        _, tokenizer = load(str(root / "base"))
        with patch("mlx_lm.load", return_value=(InvalidModel(), tokenizer)), self.assertRaises(trainer.TrainerError):
            trainer._score_mlx_checkpoint(cfg, validation, None)

    def test_changed_weights(self):
        with tempfile.TemporaryDirectory(dir=root) as folder:
            copy = Path(folder) / "adapter"
            shutil.copytree(adapter, copy)
            def change(config, data, path):
                if path:
                    (path / "adapters.safetensors").write_bytes(b"changed")
                return {"examples": 2}, 1, []
            with patch.object(trainer, "_score_mlx_checkpoint", change), self.assertRaises(trainer.TrainerError):
                trainer._verify_mlx_adapter(cfg, 2, validation, copy)

    def test_tokenization_changed(self):
        def changed(config, data, path):
            return {"examples": 2, "scored_tokens": 6, "tokenization_sha256": "A" if path else "B"}, 1, []
        with patch.object(trainer, "_score_mlx_checkpoint", changed), self.assertRaises(trainer.TrainerError):
            trainer._verify_mlx_adapter(cfg, 2, validation, adapter)

    def test_answer_free_dx(self):
        with tempfile.TemporaryDirectory(dir=root) as folder:
            trainer._verify_mlx_adapter({**cfg, "dx_evaluation_max_new_tokens": 2, "output_dir": folder}, 2, validation, adapter)
            generations = json.loads((Path(folder) / "dx-generations.json").read_text())
        self.assertEqual(set(generations), {"base", "adapter"})
        for rows in generations.values():
            self.assertEqual(len(rows), 2)
            self.assertTrue(all(isinstance(row, str) for row in rows))


unittest.main(argv=[sys.argv[0]])
'@ | & $Python -I -B - $Scratch $Trainer
if ($LASTEXITCODE -ne 0) { throw 'Saved MLX adapter validation failed.' }
