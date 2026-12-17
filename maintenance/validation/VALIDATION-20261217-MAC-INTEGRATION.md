# Mac integration check, 17 December 2026

LocalGPT `efce5c31` integrates the RX branch through `5afd6add`. PublisherStudio stayed on `3920ebf9` (5.3.5). These checks concern the LocalGPT 9.0.0 candidate and the shared website. They do not certify signed installers.

## Scheduled chat restoration

In a disposable profile, open a scheduled result and choose **Open saved conversation**. Check the messages again after provider discovery, a sidebar toggle and an autosave interval. A legacy solo conversation recorded just a model name. The initial render could show both messages and then provider initialization would select the empty Council. After the fix the two messages stayed visible with the matching Qwen provider. A second result retained all 23 messages. The calendar showed a late failed operation in red. Reading the result did not resend it.

All 14 scheduler check groups passed. The next hourly benchmark and its folder follow-up completed on the same profile. Both workbooks opened as valid packages with 161 and 481 rows including headers. The follow-up produced a readable HTML table and a parseable SVG. The [calendar report](VALIDATION-20261217-MAC-CALENDAR.md) separates these checks from simulated PublisherStudio receipts.

The workspace check passed in a fresh temporary directory outside the checkout. It covered the old default file-planning instruction, preservation of edited instructions, repeated initialization, and compilation of positive and negative fixtures.

## Standalone help and Council guidance

The SQLite test from Windows commit `cf8f6c79` reproduced an unrelated Council receiving a standalone help reply on the previous Mac build. The independent help fix in `36cd8f25` kept that reply available to the original task. Two simulated Councils received only their own replies and the first also received shared feedback once. The Release check build passed with zero warnings and errors. The 70 native context checks, interrupted LearnBase delivery, default benchmark, neural and scheduler checks passed.

An isolated Blazor fixture rendered the compiled request card with DevExpress in headless Edge at 1,320 and 390 pixels. The Chat and inbox layouts both kept the original prompt hidden until requested. Encoded markup appeared as plain text. Hiding the prompt and switching requests cleared it. Standalone guidance showed **Reply to this task**, an unavailable run showed a fallback, and an approval retained the exact-operation notice. Both layouts fit at both widths. These checks used synthetic prompts and submitted no decisions.

## Local model files

The Install dropdown showed 15 browser candidates and 11 desktop variants. The latter can be stored and exported. They still require a desktop runtime for inference. A simulated stream over the browser inference limit exercised storage, cancellation, integrity checks and rollback. This was not a multi-gigabyte download.

The Mac Edge test loaded the pinned SmolLM2 135M Q4_K_M file, generated an offline reply, reopened the stored model and removed it. It also checked export and rejection of a corrupt mirror. Both the isolated asset test and the running Install page passed. The [Linux check](https://github.com/Michi0403/LocalGPT/actions/runs/50102108675) repeated the isolated inference test after its fixture began serving the four SHA-256 modules.

## Website 1.6.5

The [media filter](https://localgptbymichi0403.legendarymichi.eu/?coverage=media#models) displayed 14 rows and 10 columns. They supplement the 225 benchmark configurations without changing their scores or timestamp. The Windows evidence records 16 decoded files in 22 attempts. File delivery, semantic quality and GPU use are different questions. See the [Windows media report](VALIDATION-20261217-RX-MEDIA.md) and [linked training results](https://localgptbymichi0403.legendarymichi.eu/training#training-results).

The public snapshot matched GitHub and both live JSON endpoints byte for byte. The paired checks covered 20 catalog entries, standalone Windows console ranges, seven documentation pages and the gallery. The 15 mirrored browser files returned the expected GGUF header, range and digest identifier. Edge touch tests covered filtering, result details, scratches, audio, speech and scrolling. The initial sky check measured changing transforms. That check missed a cached repeating background in the app and simplified satellite artwork on the website.

## Follow-up on the 9.0.0 candidate and website 1.6.6

A normal reload of an existing chat replaced the 421 × 283 pixel background tile with a versioned theme stylesheet. All 22 assistant messages stayed visible. The app and website use the DocFX generator and the same drawing rules for stars and satellites. One orbit runs above the panels. The light theme uses higher contrast colors.

Run `node build/Assert-DocfxSky.cjs app <port>` for a disposable LocalGPT profile or `node build/Assert-DocfxSky.cjs site <port>` for the staged site with Edge and playwright-core. An optional final argument names a private capture directory. The test records the unmodified header first, then compares a satellite crop with the same area while the satellite is temporarily hidden. An animation behind an opaque panel fails this check.

Edge passed at 1,440, 390 and 320 CSS pixels, including reduced motion. In nine seconds at desktop width the first satellite moved about 65 pixels in chat and 69 pixels on the staged site. Positions vary on each load. The site passed in both day and night modes. The independent theme, glass, color and approval panel checks also passed.

## Tiny Stable Video Diffusion on Apple Silicon

The [RX video encoder fix](VALIDATION-20261217-RX-MEDIA.md#tiny-stable-video-diffusion-encoder-regression) at `1e6f2d3a` was tested on the M1 Max using CPU and random weights. With the earlier `b7a18be9` bridge, both the encoder test and local checkpoint reload failed when the 32-pixel CLIP encoder received a 224-pixel image. The standard 224-pixel control passed. With the fix, all four encoder tests and all 16 speech and cache checks passed.

The optional FFmpeg check exports twice with the same cached pipeline. Both MP4 files decoded to exactly two 64 × 32 RGB frames at 4 fps. The test removes its temporary checkpoint and movies. These synthetic checks measure compatibility only. They leave the three historical RX failures in the public grid and provide no score for a trained checkpoint or GPU.

For the [video test](../../tests/Test-LocalGptRuntimeVideoEncoder.ps1), use PowerShell 7 and an isolated Python environment with the video dependencies, including ImageIO and imageio-ffmpeg. Set `$python` and `$ffmpeg` to the corresponding executable paths. The verified combination used Python 3.14.7, PyTorch 2.15.0, Diffusers 0.40.0, Transformers 5.17.0, ImageIO 2.38.2 and imageio-ffmpeg 0.8.2.

```powershell
pwsh -NoLogo -NoProfile -File tests/Test-LocalGptRuntimeVideoEncoder.ps1 -PythonExecutable $python -FfmpegExecutable $ffmpeg
```

Omit `-FfmpegExecutable` to run the four encoder controls without invoking an external encoder.

## Developer build and documentation

On Apple Silicon, `pwsh -NoLogo -NoProfile -File ./Build-LocalDevelopment.ps1 -Configuration Debug -Platform arm64` completed with SDK 10.0.405 and Microsoft.AspNetCore.App 10.0.16. The normal executable rejected the opt-in benchmark command with exit code 2 before creating a database.

`build/Assert-DocumentationSourceWrites.ps1` passed. The SHA-256 digests of `docs/docfx.json`, `docs/index.md`, `docs/pdf-cover.html` and `docs/pdf/toc.yml` remained unchanged. DocFX checked 2,190 HTML files, including 2,136 API pages. The Mermaid layout checks passed for 12 layouts at desktop and narrow widths in both themes. All 31 PDF parts rendered from scratch. The merged PDF passed structural validation at 5,686 pages and 171,953,828 bytes.

The build changed only the generated Pages ZIP among tracked files. The 2,430-entry HTML archive passed integrity checks. It is staged locally for the 9.0.0 candidate. The published Pages snapshot remains at 8.9.1 until the release.
