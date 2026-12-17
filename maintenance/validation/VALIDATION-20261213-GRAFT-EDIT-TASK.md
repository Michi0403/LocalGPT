# GRAFT image edit task measurement

December 13, 2026 on macOS arm64 with the [8.5.7 worker](https://github.com/Michi0403/LocalGPT/commit/3d802f47bc3f4699fbc04f6537d64c0fce205e1e). **Neither the base nor the reloaded adapter passed the held-out edit.** The denoising error fell from 1.143361 to 1.103289. The edited square still missed its target color, and both the background and reference line failed their preservation checks.

## Test and evidence

The [seeded InstructPix2Pix fixture](../../tests/Test-GraftInstructPix2PixFixture.ps1) ran two fresh optimizer steps with 2,048 trainable parameters on one CPU thread. The checkpoint was initialized locally for testing. The development examples used a circle and triangle. The held-out square occupied 289 pixels of a 32 × 32 RGB source. The task was to turn the red square blue without disturbing a 56-pixel dark line or the remaining 679 background pixels. This is a diagnostic on one known family. Neither seed supplies an independent family.

The test checks the source, target, instructions, original component hashes and saved adapter. The packaged worker uses seed 981753. The test read the two PNG files back, verified the decoded pixels against the respective receipts and reproduced both outputs byte for byte with separately loaded pipelines at that seed. It repeated the measurement at seed 981852. The base still reproduced after loading the adapter. The source sensitivity control and the ordinary native base edit also completed.

| Seed | Arm | Blue square pixels / 289 | Blue region intersection over union | Line pixels / 56 | Background pixels / 679 |
| ---: | --- | ---: | ---: | ---: | ---: |
| 981753 | Base | 1 | 0.003448 | 0 | 0 |
| 981753 | Adapted | 2 | 0.006873 | 0 | 0 |
| 981852 | Base | 0 | 0 | 0 | 0 |
| 981852 | Adapted | 0 | 0 | 0 | 0 |

The fixture independently scores decoded pixels with a tolerance of 40 levels in every channel. At least 90% of the square must match blue. The blue region must have at least 0.85 intersection over union with the original square. Require at least 90% of the line and 95% of the background to match the original. Testing the thin line separately prevents background agreement from concealing its loss. Thirteen numeric controls cover the reference and unchanged inputs, a uniform blue response, channel tolerance, region thresholds and shape leakage. The overlap boundary passes at 261/307 and fails at 261/308. An initial test expected the first ratio to fail. The corrected test exercises both sides.

The checkpoint inventory digest was `41bf71a709f739821daaa6ecf0fe7dcd323be86362c715f3374ca7ff7a10335b`. The safetensors adapter reproduced the [December 10 tiny fixture](VALIDATION-20261210-GRAFT-INSTRUCTPIX2PIX.md) digest `89f5cf514e41fafe012de53f11925a867c84e5a129ed62fd2db7d3e9a3007600`. The 981852 RGB digests were `a4a1f39a969092476a1dcaf38f860df4fa7a13d3b613d2dcc6592c4719f3b9e2` and `9ee2819477062a52f6bb97d9b677154d1dbb240bd2d016bd61f8cade2a730a51` in base and adapted order. No user model or deployment changed.

Two fresh training and verification cycles produced byte-identical aggregate JSON lines, SHA-256 `75eda8fbbc630229fa43a2b70a1e64c9637d8e6f2ce1b4ba1e365f70b25e896d`.

## Windows replay · December 17

The [fresh CPU fixture](VALIDATION-20261217-RX-MEDIA.md#image-editing) scored zero of 289 blue pixels at both seeds before and after reload. Both systems failed the held-out square, with different first-seed pixel counts.

## Reproduction

The disposable environment had Python 3.12, torch 2.8.0, diffusers 0.35.2, transformers 4.56.2, PEFT 0.17.1, Pillow 11.3.0 and safetensors 0.8.0. From the repository root, use the same local test environment and a private scratch home.

```powershell
$python = 'artifacts/validation/acorn-846-native.oJzIsM53/managed-video/bin/python'
pwsh -NoProfile -File tests/Test-GraftInstructPix2PixFixture.ps1 -PythonExecutable $python
```

Exit zero means the training, independent reload and measurement succeeded. Each entry under `edit_task` has its own `passed` flag. Keep the fixture out of qualification data. For an eligible pretrained base, freeze new source families and task-specific preservation checks before dispatch. Preserve the checkpoint's safety configuration and use the exact approved deployment for any later serving comparison.
