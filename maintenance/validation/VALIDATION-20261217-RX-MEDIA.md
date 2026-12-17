# Windows media evidence · 17 December 2026

The [Mac learning exchange](VALIDATION-20261213-LEARNING-EXCHANGE.md#exchange) used a seeded Stable Diffusion test model. **All five Windows CPU renders matched the corresponding Mac RGB hashes.** The installed models have separate records. Their output files establish that a render or synthesis completed. They do not establish quality, the exact weights used at execution time or RX GPU acceleration.

Find both sets of results in **Model results → Image, video & audio** in the [shared grid](../../public-results/README.md#media-in-the-same-grid). **Training results** links to the original Mac measurements. The Publisher image and video roles in NUTS grade written answers. No media record changes a NUTS score, workbook result, ACORN/ZERG case count or closed run.

## Installed models on the Windows host

Reviewed local manifests and deferred Local AI invocation records from November 28 through December 5. Matched each request to an installation ID and each output to its recorded artifact and file name. Read the inner execution outcome as well as the queue state. Independently decoded the private PNGs, MP4s and WAVs. Checked every available saved SHA-256 against the file.

| Installation | Operation | Requests | Decoded files | Matched saved hash | No output | Attempt seconds, min–max |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| `stabilityai/sd-turbo` | Text to image | 4 | 4 | 1 | 0 | 32.71–62.65 |
| `timbrooks/instruct-pix2pix` | Image editing | 2 | 2 | 1 | 0 | 48.44–62.95 |
| `Erland/tiny-wan2.1-t2v-debug` | Text to video | 4 | 4 | 1 | 0 | 3.40–50.70 |
| `seinpark/tiny-stable-video-diffusion-img2vid` | Image to video | 3 | 0 | 0 | 3 | 10.77–50.83 |
| `stabilityai/stable-video-diffusion-img2vid` | Image to video | 3 | 1 | 1 | 2 | 0.08–68.68 |
| `facebook/mms-tts-eng` | Text to speech | 6 | 5 | 2 | 1 | 6.95–40.94 |
| `openai/whisper:tiny` | Speech recognition | 0 | — | — | — | — |

The five diffusion pipelines produced **11 files from 16 requests**. Including speech synthesis gives **16 files from 22 requests** with six failures. Each request recorded one attempt. Timings include failed attempts and measure the interval from last attempt to completion, including overhead. Six files matched all six available hashes. The other ten lacked a recorded hash. One tiny SVD request was marked completed by the queue even though rendering failed and no output existed. All three tiny SVD requests encountered size errors.

The Windows host has a Radeon RX 7900 XTX and 64 GB RAM. The historical runtime label `cuda` does not identify a physical adapter. No independent per-request allocation trace proves which device worked. A current snapshot revision also cannot establish the historical revision. No controlled comparison or fresh installed-model execution is claimed here.

Whisper Tiny was installed. No matching deferred speech recognition execution could be established. The [Mac Whisper adapter replay](VALIDATION-20261213-GRAFT-WHISPER-RELOAD.md) used a specific checkpoint, recordings and adapter. The Windows installation alone cannot reproduce that experiment. The SmolLM2-135M-Instruct snapshot was also present without a registered media capability. Installation operations were excluded. All prompts, files and per-request records stay private.

## Windows CPU fixtures

Ran offline with disposable checkpoints, on the Windows validation build based on `8fcc475e` with an isolated user root. Python 3.14.6, PyTorch 2.14.0+rocm10.2.0, Diffusers 0.40.0, Transformers 5.17.0, PEFT 0.22.0, NumPy 2.5.3, Pillow 12.3 and safetensors 0.8.0. The installed ROCm build does not change the CPU device selected for these tests. No user weights were trained, activated or published.

### Stable Diffusion exchange

A seeded 32 × 32 checkpoint, two inference steps and two random UNet adapters exercised the real Python bridge at seed 981753. Independently hashing decoded RGB confirmed the [three Mac digests](VALIDATION-20261213-LEARNING-EXCHANGE.md#exchange) in order, first the base, then the first adapter, both adapters, the first again and the base again. The .NET checks covered package identity across profiles, layers, checkpoint isolation, switching, consent reset, malformed inputs, concurrent access and reversible archive maintenance. All 16 runtime tests passed, including mocked speech and cache paths. This checks reversibility. It gives no speech accuracy or image quality score.

### Image editing

Repeated the [Mac InstructPix2Pix diagnostic](VALIDATION-20261213-GRAFT-EDIT-TASK.md) with two optimizer steps. Denoising error fell from 1.119077 to 1.093009. Reload and native editing worked. At both 981753 and 981852 the Windows base and adapted images each scored **0/289** blue square pixels, zero overlap, **0/56** preserved line pixels and **0/679** preserved background pixels. The Mac first seed went from 1 to 2 blue pixels. Both systems failed the edit. The known-family square does not establish independent generalization.

### Video motion

Repeated the [Mac CogVideoX motion criteria](VALIDATION-20261213-GRAFT-MOTION.md) on fresh tiny text-to-video and image-to-video fixtures. Four rank-4 training steps lowered denoising error from 0.928882 to 0.786878 and from 0.663055 to 0.508056 respectively. Each mode used seed 1234 for a three-step comparison. Both base and reloaded adapter in **each** mode scored **0/9** matching frames and **0/8** leftward steps. The task failed on both systems. This Windows run tested reload only. The Mac archive separately checks served output.

The positive reference and all nine motion controls passed. A copy of the receipt with the wrong decoded digest was rejected. Windows FFmpeg 7.1 needed a 64-pixel stride at 16 pixels wide. The fresh Windows path permits that allocation while still requiring 16 × 16, 4 fps, exactly nine RGB frames and matching digests. The original archive mode keeps its pinned tool and file checks.

### Tiny Stable Video Diffusion encoder regression

All three historical tiny SVD failures reported a 224 × 224 image at a 32 × 32 encoder. The installed tiny checkpoint declares a 32-pixel CLIP input. Diffusers 0.40.0 resizes PIL inputs to 224 × 224 for this pipeline. A disposable CPU fixture reproduced the same error before the change. The bridge now downscales just the 224 × 224 tensor entering a smaller SVD image encoder. The video autoencoder still sees the requested frame resolution.

All five regression tests passed on Windows in both PowerShell 7 and Windows PowerShell 5.1. They cover tiny and standard 224-pixel encoders, an unrelated pipeline, a local save and reload of randomly initialized weights and MP4 export. The 16 speech and cache checks also passed.

The first Windows fixture at `65063a38` decoded one uncached video at 8 fps. The shared [Mac test](VALIDATION-20261217-MAC-INTEGRATION.md#tiny-stable-video-diffusion-on-apple-silicon) at `b5aa6944` now exports twice with one cached pipeline. On Windows, FFmpeg 7.1 decoded both files to exactly two 64 × 32 RGB frames each at 4 fps, matching the M1 Max result. These are offline CPU checks. Installed weights and RX execution still need a separate approved run. The three historical failures remain in the grid.

### Frame rate and guidance inside Stable Video Diffusion

On Windows at `fedd35ac`, the test exporter received the requested playback speed but the denoiser received the same settings for two different requests. Both 4 fps with guidance 1 and 12 fps with guidance 2.5 used the model defaults of 7 fps and guidance from 1 to 3. This also doubled the denoiser batch when guidance should have been off.

The bridge now sends the playback rate to SVD and uses the requested guidance as the last frame's scale. Guidance starts at 1 for scales above 1. At or below 1 it stays constant and uses a single batch. Other pipelines keep their existing settings.

All six tests passed in PowerShell 7 and Windows PowerShell 5.1 using the same offline CPU fixture. The new test reads the time IDs, batch size and guidance at the denoiser input across three calls to one cached pipeline. Diffusers subtracts one from the supplied frame rate.

| Requested fps | Requested guidance | Observed time ID | First and last frame guidance | Batch |
| ---: | ---: | ---: | --- | ---: |
| 4 | 1 | 3 | 1 → 1 | 1 |
| 12 | 2.5 | 11 | 1 → 2.5 | 2 |
| 1 | 0.5 | 0 | 0.5 → 0.5 | 1 |

This checks parameter delivery. The earlier Mac run predates this sixth test. Repeat it on Apple Silicon before claiming the same result there.

To repeat on Windows or macOS, point `$python` to an isolated interpreter with PyTorch, Diffusers, Transformers, Accelerate, safetensors, NumPy, Pillow, ImageIO and imageio-ffmpeg. Set `$ffmpeg` to the FFmpeg executable path. Omitting `-FfmpegExecutable` skips the MP4 round trip. Run from the repository root with PowerShell 7. The fixture removes its temporary checkpoint and videos.

```powershell
pwsh -NoLogo -NoProfile -File tests/Test-LocalGptRuntimeVideoEncoder.ps1 -PythonExecutable $python -FfmpegExecutable $ffmpeg
pwsh -NoLogo -NoProfile -File tests/Test-LocalGptRuntimeAsr.ps1 -PythonExecutable $python
```

## Reproduction

Use the [exchange instructions](VALIDATION-20261213-LEARNING-EXCHANGE.md#exchange) first. Use PowerShell 7, an offline test Python environment with imageio-ffmpeg available and a fresh output directory. Set `$python` to the interpreter path. Keep the fixture and log together in private storage.

```powershell
$work = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
$log = "$work.log"
pwsh -NoLogo -NoProfile -File tests/Test-GraftInstructPix2PixFixture.ps1 -PythonExecutable $python
pwsh -NoLogo -NoProfile -File tests/Test-GraftCogVideoXFixture.ps1 -PythonExecutable $python -FixtureDirectory $work *> $log
if ($LASTEXITCODE -ne 0) { throw 'Fixture failed' }
pwsh -NoLogo -NoProfile -File tests/Test-GraftCogVideoXMotion.ps1 -Python $python -FixtureDirectory $work -VerificationLog $log
```

A successful measurement command means the files and checks were valid. Read the individual task outcomes before reporting improvement.
