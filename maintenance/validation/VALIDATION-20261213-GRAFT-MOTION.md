# CogVideoX motion and appearance replay

**Neither seeded adapter passed the development task.** Both base models and both adapters produced nine decodable frames. No frame met the task's color, location and background criteria. These tiny networks were seeded for implementation testing. Their performance says nothing about a pretrained CogVideoX model.

## Identity and method

This December 13 diagnostic uses the archived [8.4.6 managed tests](VALIDATION-20261213-PAIRED-WORKBOOK.md#graft-checks-on-disposable-profiles). The [measurement tool](../../tests/Test-GraftCogVideoXMotion.ps1) reads the original attempt, provenance, model files, clips, optional conditioning images, saved adapter and revoked deployment. It checks the original file hashes before decoding. It independently reproduces all four recorded RGB digests for the reload experiment. It checks all six served MP4s against the [previously recorded digests](VALIDATION-20261210-GRAFT-COGVIDEOX.md). In each mode the two baseline files match byte for byte. Reload and service outputs are measured separately.

The evaluation family contains a sky-blue disk moving left against a dark background. The verifier uses the nine-frame reference itself for the target region at each time. It decodes the original 16 × 16 RGB frames at 4 fps without resampling. The source fixture moves one pixel left per frame.

- For each frame require at least 0.70 intersection over union between detected and reference foreground pixels. Require at least 90% of pixels outside the target to be within 48 levels per channel of the background.
- Across all eight transitions require the detected horizontal center to move left by at least 0.25 pixel each time and at least seven pixels overall. A missing object cannot earn motion credit.
- Require all nine frames and all eight transitions. These criteria were added after the original experiment. Treat this as a retrospective diagnostic. A prospective trial needs a frozen contract and fresh independent families.

| Mode | Attempt | Matched frames, base and adapter | Leftward steps, base and adapter |
| --- | --- | --- | --- |
| Text to video | `bd3140e7-adbd-406b-aa87-27349ecfccb5` | 0/9 each | 0/8 each |
| Image to video | `ea302174-d6ed-4216-ac07-896fdce4c91f` | 0/9 each | 0/8 each |

The same counts held for both independent reloads and normal serving. Mean foreground overlap was zero throughout. The original reference passed. The one positive and eight negative verifier controls passed. Nine separate mutations of a disposable copy were rejected, covering the reference MP4, conditioning image, text encoder, adapter, provenance, deployment, independent render and both served modes. Restoring those files reproduced the original scores exactly.

## Windows replay · December 17

The [fresh CPU fixture](VALIDATION-20261217-RX-MEDIA.md#video-motion) reproduced the reload outcome for both modes. Each base and adapted clip scored zero of nine matching frames and zero of eight leftward steps. The archived Mac service check remains separate.

## Reproduction

The controls require PowerShell and Python 3. Full replay also requires the retained test directory and the pinned Apple silicon FFmpeg 7.1 executable. No active model, network connection or application profile is needed.

```powershell
$test = 'tests/Test-GraftCogVideoXMotion.ps1'
& $test -ControlsOnly
$archive = 'artifacts/validation/acorn-846-native.oJzIsM53'
$decoder = Join-Path $archive 'video-fixture-modules/imageio_ffmpeg/binaries/ffmpeg-macos-aarch64-v7.1'
& $test -Archive $archive -Ffmpeg $decoder
```

A successful command means that the measurement ran and the archive was intact. Use each result's `passed` field for the task outcome. Keep both deployments revoked. The next comparison needs an eligible pretrained base, reviewed data and a new evaluation set with source preservation and motion requirements.
