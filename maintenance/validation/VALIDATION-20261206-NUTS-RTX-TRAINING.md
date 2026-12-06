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

## Restart correction

`ModelTrainingService.TrainCoreAsync` acquires an exclusive per-attempt lease before saving `queued`, uses the attempt ID as the scheduler job ID, and retains ownership through the terminal save. After the persisted training-root policy loads, `DatabaseInitializationHostedService` calls `TrainingAttemptMonitor.Reconcile`. Startup must acquire the existing lease and reread the same active receipt before it can record `interrupted`. The read-only job list combines saved attempts with the current scheduler's rows. The Install task grid offers cancellation only for a job controlled by that instance.

In the first corrected Debug build (`FADB40228928BBAEC38CD02B484AD69647F016B07655F27458F4C46E34A7CCCB`), a second coordinator observed a live owner's queued job, declined cancellation, and preserved the receipt byte for byte. Killing the fixture owner and running startup reconciliation recorded `interrupted` for `2b7a0088-a55d-4a91-b9b1-48ed9342a9b6`. Its preceding state remained `queued`. The monitor restored the same ID with a terminal timestamp. Repeating startup preserved identical receipt bytes and row counts. A historical active receipt `d0330fc8-256b-470d-922d-b31873ce36b0` remained byte-identical with status `Owner unverified`. A separate real CUDA run cancelled at `Loading model` restored the same ID `267fa81a-81b1-43c5-9776-20d0707ab3a6` and the four rejected recipes to the monitor. The queue gate prevented a Python training worker from launching in the owner-loss case. The test invoked the maintained reconciliation method directly, and exercised no installed UI or live worker orphan handling.

The final bounded history implementation repeated these controls on Release assembly `34F4FBFCED1A842EB961CBCDB997D4062018DEAE01B35BA3070BBA307C872D3E`. The reopened monitor restored cancelled CUDA attempt `de6daa99-6f25-487a-bfaa-fe79ef785e0b` and four explicit failures. Queued owner loss restored `7ec1de4c-9d8b-4598-83df-be6829eb6184` as `Interrupted`, and historical receipt `c9926612-7dc9-40ea-9979-b9e14c285bf9` remained unverified. Read-only inspection and repeated startup passed their byte comparisons. The regular accounting, HTTP fault, interrupted-call and compiled audit component controls passed on the same assembly. The isolated Debug application build completed with four existing nullable warnings and zero errors. The model-training contract and application static architecture checks passed.
