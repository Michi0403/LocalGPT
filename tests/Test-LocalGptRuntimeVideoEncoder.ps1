[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$PythonExecutable,
    [string]$FfmpegExecutable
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

    def video_request(self, directory):
        self.make_pipeline(32, 1).save_pretrained(directory, safe_serialization=True)
        source = Path(directory) / "input.png"
        Image.new("RGB", (320, 256), (29, 153, 217)).save(source)
        return {
            "model_path": directory, "input_path": str(source), "device": "cpu",
            "output_path": str(Path(directory) / "result.mp4"), "cache_models": False,
            "width": 64, "height": 32, "frames": 2, "steps": 1, "seed": 127,
        }

    def test_tiny_video_keeps_requested_frame_size(self):
        with tempfile.TemporaryDirectory() as directory, torch.no_grad(), \
                patch("diffusers.utils.export_to_video") as export:
            result = bridge._image_to_video(self.video_request(directory), "")
            self.assertEqual(result["status"], "Completed")
            export.assert_called_once()
            self.assertEqual([frame.size for frame in export.call_args.args[0]], [(64, 32), (64, 32)])

    def test_svd_uses_requested_frame_rate_and_guidance(self):
        with tempfile.TemporaryDirectory() as directory, torch.inference_mode(), \
                patch.dict(bridge._MODEL_CACHE, clear=True), patch("diffusers.utils.export_to_video") as export:
            request = dict(self.video_request(directory), cache_models=True)
            pipe, _ = bridge._get_or_load_pipeline("image-to-video", directory, False, "cpu", True)
            observed = []

            def record_conditioning(_module, args, kwargs):
                # SVD conditions on fps minus one. Guidance above one doubles the denoiser batch.
                observed.append((kwargs["added_time_ids"][0, 0].item(), args[0].shape[0],
                                 pipe.guidance_scale.flatten().tolist()))

            with pipe.unet.register_forward_pre_hook(record_conditioning, with_kwargs=True):
                for fps, scale, batch in ((4, 1.0, 1), (12, 2.5, 2), (1, 0.5, 1)):
                    with self.subTest(fps=fps, scale=scale):
                        observed.clear()
                        bridge._image_to_video(dict(request, fps=fps, guidance_scale=scale), "")
                        self.assertEqual(export.call_args.kwargs["fps"], fps)
                        self.assertEqual(observed, [(fps - 1, batch, [min(1.0, scale), scale])])

    @unittest.skipUnless(len(sys.argv) > 2, "Pass -FfmpegExecutable to check the MP4 round trip")
    def test_tiny_video_round_trip(self):
        import imageio_ffmpeg
        with tempfile.TemporaryDirectory() as directory, torch.inference_mode(), \
                patch.dict(os.environ, IMAGEIO_FFMPEG_EXE=sys.argv[2]), \
                patch.dict(bridge._MODEL_CACHE, clear=True):
            request = dict(self.video_request(directory), cache_models=True, fps=4)
            for attempt in range(2):
                with self.subTest(attempt=attempt):
                    target = Path(directory) / f"result-{attempt}.mp4"
                    result = bridge._image_to_video(dict(request, output_path=str(target)), "")
                    self.assertEqual(result["status"], "Completed")
                    self.assertEqual(result["metadata"]["device"], "cpu")
                    frames = imageio_ffmpeg.read_frames(str(target), pix_fmt="rgb24")
                    try:
                        metadata = next(frames)
                        self.assertEqual(metadata["size"], (64, 32))
                        self.assertEqual(metadata["fps"], 4)
                        self.assertEqual([len(frame) for frame in frames], [64 * 32 * 3] * 2)
                    finally:
                        frames.close()


if __name__ == "__main__":
    unittest.main(argv=[sys.argv[0]], testRunner=unittest.TextTestRunner(stream=sys.stdout, verbosity=2))
'@
$arguments = @($bridge)
if ($FfmpegExecutable) {
    $ffmpeg = Get-Item -LiteralPath $FfmpegExecutable -ErrorAction Stop
    if ($ffmpeg -isnot [System.IO.FileInfo]) { throw 'Expected an FFmpeg executable file.' }
    $arguments += $ffmpeg.FullName
}
$fixture | & $PythonExecutable -B - @arguments
if ($LASTEXITCODE -ne 0) {
    throw "Stable Video Diffusion encoder regression failed with exit code $LASTEXITCODE."
}
