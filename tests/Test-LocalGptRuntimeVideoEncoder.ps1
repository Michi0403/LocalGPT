[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PythonExecutable
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$bridge = Join-Path $PSScriptRoot '../src/LocalGPT/Runtime/Python/localgpt_runtime_bridge.py'

# Exercise the real PIL -> SVD -> CLIP path with small random CPU weights.
$fixture = @'
import importlib.util
import os
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["CUDA_VISIBLE_DEVICES"] = ""
os.environ["HIP_VISIBLE_DEVICES"] = ""

import torch
from PIL import Image
from diffusers import (AutoencoderKLTemporalDecoder, DiffusionPipeline, EulerDiscreteScheduler,
                       StableVideoDiffusionPipeline, UNetSpatioTemporalConditionModel)
from transformers import CLIPImageProcessor, CLIPVisionConfig, CLIPVisionModelWithProjection

spec = importlib.util.spec_from_file_location("localgpt_runtime_bridge", sys.argv[1])
bridge = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bridge)
torch.set_num_threads(1)
torch.manual_seed(127)


class VideoEncoderTests(unittest.TestCase):
    def make_pipeline(self, size, patch_size):
        config = CLIPVisionConfig(image_size=size, patch_size=patch_size, hidden_size=32,
                                  intermediate_size=37, num_hidden_layers=1,
                                  num_attention_heads=4, projection_dim=32)
        encoder = CLIPVisionModelWithProjection(config).eval()
        vae = AutoencoderKLTemporalDecoder(block_out_channels=(32, 64), sample_size=32,
                                          down_block_types=("DownEncoderBlock2D",) * 2)
        unet = UNetSpatioTemporalConditionModel(
            sample_size=32, block_out_channels=(32, 64), cross_attention_dim=32,
            num_attention_heads=8, addition_time_embed_dim=32, projection_class_embeddings_input_dim=96,
            down_block_types=("CrossAttnDownBlockSpatioTemporal", "DownBlockSpatioTemporal"),
            up_block_types=("UpBlockSpatioTemporal", "CrossAttnUpBlockSpatioTemporal"))
        pipe = StableVideoDiffusionPipeline(vae=vae.eval(), image_encoder=encoder, unet=unet.eval(),
                                            scheduler=EulerDiscreteScheduler(), feature_extractor=CLIPImageProcessor())
        pipe.set_progress_bar_config(disable=True)
        return pipe

    def exercise(self, size, patch_size):
        pipe = self.make_pipeline(size, patch_size)
        encoder = pipe.image_encoder
        image = Image.new("RGB", (320, 256), (29, 153, 217))
        with patch.object(DiffusionPipeline, "from_pretrained", return_value=pipe) as loader, \
                patch.dict(bridge._MODEL_CACHE, clear=True), torch.inference_mode():
            loaded, _ = bridge._get_or_load_pipeline("image-to-video", "fixture", False, "cpu", True)
            cached, _ = bridge._get_or_load_pipeline("image-to-video", "fixture", False, "cpu", True)
            loader.assert_called_once()
            self.assertIs(loaded, cached)
            embeddings = cached._encode_image(image, torch.device("cpu"), 1, True)
            self.assertEqual(tuple(embeddings.shape), (2, 1, 32))
            self.assertTrue(torch.isfinite(embeddings).all())
            self.assertEqual(torch.count_nonzero(embeddings[0]).item(), 0)
            self.assertGreater(torch.count_nonzero(embeddings[1]).item(), 0)
            self.assertEqual(image.size, (320, 256))
            # The encoder must also accept already-correct tensors without changing them.
            pixels = torch.rand(1, 3, size, size)
            original = pixels.clone()
            encoder(pixels)
            self.assertTrue(torch.equal(pixels, original))

    def test_tiny_svd(self):
        self.exercise(32, 1)

    def test_standard_svd(self):
        self.exercise(224, 14)

    def test_unrelated_pipeline_is_unchanged(self):
        encoder = self.make_pipeline(32, 1).image_encoder
        with patch.object(encoder, "register_forward_pre_hook") as register:
            bridge._configure_svd_image_encoder(SimpleNamespace(image_encoder=encoder), torch)
            register.assert_not_called()

    def render_tiny_video(self, directory):
        pipe = self.make_pipeline(32, 1)
        target = Path(directory) / "result.mp4"
        with torch.no_grad():
            pipe.save_pretrained(directory, safe_serialization=True)
            source = Path(directory) / "input.png"
            Image.new("RGB", (320, 256), (29, 153, 217)).save(source)
            result = bridge._image_to_video({
                "model_path": directory, "input_path": str(source), "device": "cpu",
                "output_path": str(target), "cache_models": False,
                "width": 64, "height": 32, "frames": 2, "fps": 8, "steps": 1, "seed": 127,
            }, "")
            self.assertEqual(result["status"], "Completed")
        return target

    def test_tiny_video_keeps_requested_frame_size(self):
        with tempfile.TemporaryDirectory() as directory, patch("diffusers.utils.export_to_video") as export:
            self.render_tiny_video(directory)
            export.assert_called_once()
            self.assertEqual([frame.size for frame in export.call_args.args[0]], [(64, 32), (64, 32)])

    @unittest.skipUnless(importlib.util.find_spec("imageio") and importlib.util.find_spec("imageio_ffmpeg"),
                         "The MP4 round trip requires imageio and imageio-ffmpeg")
    def test_tiny_video_mp4_round_trip(self):
        import imageio_ffmpeg
        with tempfile.TemporaryDirectory() as directory:
            target = self.render_tiny_video(directory)
            frames = imageio_ffmpeg.read_frames(str(target), pix_fmt="rgb24")
            try:
                metadata = next(frames)
                self.assertEqual(metadata["size"], (64, 32))
                self.assertEqual(metadata["fps"], 8)
                self.assertEqual([len(frame) for frame in frames], [64 * 32 * 3] * 2)
            finally:
                frames.close()


if __name__ == "__main__":
    unittest.main(argv=[sys.argv[0]], testRunner=unittest.TextTestRunner(stream=sys.stdout, verbosity=2))
'@
$fixture | & $PythonExecutable -B - $bridge
if ($LASTEXITCODE -ne 0) {
    throw "Stable Video Diffusion encoder regression failed with exit code $LASTEXITCODE."
}
