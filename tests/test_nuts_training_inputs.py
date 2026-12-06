"""Job-time admission controls for the packaged LoRA trainer; no model download."""
import importlib.util
from pathlib import Path
import tempfile
import unittest


path = Path(__file__).resolve().parents[1] / "src/LocalGPT/Runtime/Python/localgpt_lora_trainer.py"
spec = importlib.util.spec_from_file_location("localgpt_lora_trainer", path)
trainer = importlib.util.module_from_spec(spec)
spec.loader.exec_module(trainer)


class TrainingInputs(unittest.TestCase):
    def test_examples(self):
        examples = [
            ('{"prompt":"a","completion":"b"}', True),
            ('{"prompt":"a","completion":"b","completion":"c"}', False),
            ('{"prompt":"a","completion":"b","meta":{"x":1,"x":2}}', False),
            ('{"prompt":" ","completion":"b"}', False),
            ('{"prompt":"a","completion":42}', False),
            ('{"prompt":"a","completion":""}', False),
            ('{"prompt":"a"', False),
        ]
        with tempfile.TemporaryDirectory() as folder:
            data = Path(folder) / "train.jsonl"
            for text, valid in examples:
                with self.subTest(text=text):
                    data.write_text(text, encoding="utf-8")
                    if valid:
                        self.assertEqual(1, trainer._sniff_jsonl(data, "train_dataset"))
                    else:
                        with self.assertRaises(trainer.TrainerError):
                            trainer._sniff_jsonl(data, "train_dataset")

    def test_duplicate_recipe_rejected_before_backend_admission(self):
        with tempfile.TemporaryDirectory() as folder:
            recipe = Path(folder) / "recipe.json"
            recipe.write_text('{"backend":"cpu","backend":"cuda"}', encoding="utf-8")
            with self.assertRaisesRegex(trainer.TrainerError, "duplicate field"):
                trainer.load_config(str(recipe))


if __name__ == "__main__":
    unittest.main()
