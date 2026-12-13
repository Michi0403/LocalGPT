"""Small controls for the offline scorers. No managed profile is needed."""
import io
from importlib.util import find_spec
import json
from pathlib import Path
import tempfile
import unittest

from verify_qwen_mlx_history import digest, inventory, prompts

HAS_SCORER = find_spec("numpy") is not None and find_spec("tokenizers") is not None
if HAS_SCORER:
    import numpy as np
    from score_qwen_mlx_history import Tensors, score_head


class AuditControls(unittest.TestCase):
    def test_inventory(self):
        with tempfile.TemporaryDirectory() as work:
            folder = Path(work)
            item = folder / "data"
            item.write_bytes(b"fixture")
            record = {"FileName": item.name, "Sha256": digest(item)}
            inventory(folder, [record], {"data"})
            with self.assertRaises(ValueError):
                inventory(folder, [record, record], {"data"})
            with self.assertRaises(ValueError):
                inventory(folder, [dict(record, FileName="../data")], {"data"})
            item.write_bytes(b"different")
            with self.assertRaises(ValueError):
                inventory(folder, [record], {"data"})

    def test_prompt_overlap(self):
        with tempfile.TemporaryDirectory() as work:
            item = Path(work) / "data"
            rows = [{"prompt": text, "completion": "ok"} for text in ("One test", " ONE   TEST ")]
            item.write_text("\n".join(map(json.dumps, rows)), encoding="utf-8")
            with self.assertRaises(ValueError):
                prompts(item, item, digest(item), 2)

    @unittest.skipUnless(HAS_SCORER, "Use the managed environment with NumPy and tokenizers.")
    def test_tensor_slice(self):
        header = json.dumps({"a": {"dtype": "BF16", "shape": [2, 2], "data_offsets": [0, 8]}}).encode()
        raw = bytes.fromhex("803f00c0003f4040")
        matrix = Tensors(io.BytesIO(len(header).to_bytes(8, "little") + header + raw), "BF16")
        np.testing.assert_array_equal(matrix.read("a"), [[1, -2], [0.5, 3]])
        np.testing.assert_array_equal(matrix.read("a", (1, 2)), [[0.5, 3]])
        with self.assertRaises(ValueError):
            matrix.read("a", (0, 3))

    @unittest.skipUnless(HAS_SCORER, "Use the managed environment with NumPy and tokenizers.")
    def test_streamed_softmax(self):
        # Include the partial last vocab block and logits large enough to overflow a naive softmax.
        vectors = np.zeros((151936, 2), dtype=np.float32)
        vectors[0, 0] = 100
        vectors[-1, 1] = 110

        class Table:
            def read(self, key, rows=None):
                if key == "model.norm.weight":
                    return np.ones(2, dtype=np.float32)
                start, end = rows
                return vectors[start:end]

        hidden = np.array([[1, 0], [0, 1], [1, 1]], dtype=np.float32)
        targets = np.array([0, len(vectors) - 1, 2048])
        loss, hits = score_head(Table(), hidden, targets)
        scaled = hidden.astype(np.float64) / np.sqrt((hidden ** 2).mean(axis=1, keepdims=True, dtype=np.float64) + 1e-6)
        logits = scaled @ vectors.T
        reference = np.log(np.exp(logits).sum(axis=1)) - logits[np.arange(3), targets]
        np.testing.assert_allclose(loss, reference, atol=2e-5)
        np.testing.assert_array_equal(hits, [True, True, False])


if __name__ == "__main__":
    unittest.main()
