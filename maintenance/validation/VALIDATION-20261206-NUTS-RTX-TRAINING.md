# RTX preparation, training admission and interrupted work · 6 December 2026

Codex tested `ModelTrainingService.PrepareAsync`, `TrainAsync`, `PythonTaskOrchestrationService.ListJobs` and `CancelJob` on Windows with the existing managed Python installation and a local Qwen2.5 0.5B Instruct safetensors checkpoint. The control created two arithmetic examples in an isolated application data root. Python readiness and training used actual subprocesses. The fixture supplied paths and runtime policy, checked the existing environment on disk and disabled package installation and remote model resolution.

The tested LocalGPT assembly SHA-256 was `BF7FA3652D94431AD250EB9CF27700DCC3D27F18266D49481253EA9B36CD95C8`. The copied checkout trainer SHA-256 was `1B52139D7D094577127A394985FE288433A0A7C0F950F3F1FF9956B9C7480EDA`. Run the optional harness with `NutsCaseAccounting --training-lifecycle <trainer-content-root> <managed-python> <local-checkpoint> <scratch-root>`. Each run allocates a unique data directory.

## Preparation and job preflight

Cancelling the ready-environment preparation probe created zero jobs. A fresh service successfully retried and reported an NVIDIA GeForce RTX 3060 with 12,287 MiB and FP16/BF16 support. `TrainAsync` refused an empty checkpoint directory before creating an attempt. The following attempts used checkout code in `src/LocalGPT/Runtime/Python/localgpt_lora_trainer.py` through the packaged training path.

| Case | Durable attempt ID | Observed outcome |
|---|---|---|
| Unsupported `int8` precision setting | `3ec15e15-d759-4928-89f5-227565e9cc7c` | Trainer exit 1, receipt `failed`. |
| Valid FP16 precision on the CPU backend | `5cd2eb04-5255-4f97-b0d4-be8397263707` | Runtime rejected CPU FP16, exit 1, receipt `failed`. |
| 4-bit quantization on CPU | `db4b8784-dbd9-4b81-a6f6-a31edf7bbf11` | Runtime rejected the device combination, exit 1, receipt `failed`. |
| CUDA batch 65,536 | `42bd441f-9ce2-4704-9042-8e758c000571` | Trainer's estimate exceeded available memory, exit 1, receipt `failed`. |
| Compatible CUDA recipe, batch 1, one step requested | `c5986308-2c72-47ce-a2d6-765828a2d262` | Monitor `4bd9fe5d-199e-4f99-9b42-16a1c5b2aa04` reached `Loading model`. Monitor cancellation produced `Cancelled` and durable `cancelled`. |

The two input splits retained identical bytes. All five receipts survived service recreation in `training-b148f963536943e794576d952a370788`. Each lacked success provenance. This exercise covers existing-environment probe cancellation and job admission on this host. Fresh dependency installation, interrupted package installation, training to completion, other machines and installed UI operation have separate qualification requirements.

## Owner loss before worker launch

The harness occupied the real exclusive scheduler in a dedicated fixture process, started the second job through the maintained training service, and verified its status was `Queued` in the monitor and `queued` on disk. It killed only the fixture owner before the waiting job could launch Python. On the assembly above, receipt `ddfb24bd-e93c-4ee9-b58e-08b820b8c276` still said `queued` after restart and the recreated monitor listed zero jobs. The earlier completed cancellation also disappeared from the monitor. The initial result demonstrates failed next-launch reconciliation for F10.
