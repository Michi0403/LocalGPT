# GRAFT CogVideoX v1 validation

LocalGPT admits a pinned local Diffusers CogVideoX v1 checkpoint only after checking its pipeline type, transformer, scheduler, latent channels and safetensors. The two modes have separate catalog matches, data contracts, activation approvals and cache identities. Text-to-video learns from approved clips and captions. Image-to-video adds a separately approved source image and conditions the transformer on that image's encoded latent. Both train LoRA on transformer attention and use a fully separate process to reload the weights and compare held-out output against the same base and seed. [Text-to-video upstream objective](https://github.com/huggingface/diffusers/blob/v0.35.2/examples/cogvideo/train_cogvideox_lora.py) · [Image-to-video upstream objective](https://github.com/huggingface/diffusers/blob/v0.35.2/examples/cogvideo/train_cogvideox_image_to_video_lora.py) · [Packaged worker](../../src/LocalGPT/Runtime/Python/localgpt_video_lora.py)

The managed request records clip and conditional-image hashes, a training/evaluation split, captions and input families. The worker refuses overlong captions before optimized training. Each opted-in video call verifies its approved deployment against current checkpoint and adapter bytes. The two standard video generation functions bind producer identity, checkpoint and adapter digests to the MP4 artifact. Rollback revokes the exact deployment and the original base route remains available. [Managed training](../../src/LocalGPT/Services/ModelTrainingService.VideoLora.cs) · [Deployment and rollback](../../src/LocalGPT/Services/GraftVideoLoraDeploymentStore.cs) · [Ordinary serving integration](../../src/LocalGPT/Services/LocalAiRuntimeService.GraftVideo.cs)

## Observed Apple silicon run

The PowerShell fixture created two tiny seeded checkpoints using the actual Diffusers classes and original synthetic 16 × 16 moving-shape clips. It ran four optimizer steps on one CPU thread in each mode. Python 3.12.10 used Torch 2.8.0, Diffusers 0.35.2, Transformers 4.56.2, PEFT 0.17.1, Accelerate 1.16.0 and safetensors 0.8.0. The independent reloader changed decoded bytes on the fixed-seed, nine-frame MP4 in both modes. The licensed app compiled and the C# harness invoked the actual training scheduler and embedded Python.NET serving route. [Fixture generator and worker test](../../tests/Test-GraftCogVideoXFixture.ps1) · [Managed service harness](../../tests/GraftCogVideoX/Program.cs)

| Evidence | Text-to-video | Image-to-video |
| --- | --- | --- |
| Managed attempt | `ac4b6d27-d9be-431e-8986-c7640ebb7a84` | `191dfcc4-205c-4b03-9119-89f76b34db3c` |
| Saved adapter SHA-256 | `3b5ccc7c627e7505553867aac0a4cd46ca72c0bb1db5054561ea05aadf17e94e` | `3d9cc5e26352928fe86904bf36f9330db203de56303fc9ca5624bc2bd9b6ff34` |
| Frozen held-out synthetic denoising MSE | 0.870546 to 0.745541 | 0.636305 to 0.472327 |
| Baseline served MP4 SHA-256 | `90f73fd69129ea4bd4d2f5398b0813f7c3f5aaf7ccf7adc541381749a23645f8` | `add1668efd3653c8119bd7065640c4b302d3520587b7053606c3ae20a91d5927` |
| Adapted served MP4 SHA-256 | `7d94f0a12a61f97e8a41fbc450f1b431668d755194029ce70a8bb4ff76d8bf93` | `a881352041dca01b52002868a15bda908145f0d81833f5262b485533a050a225` |

The harness refused unapproved operations, altered clip bytes, wrong checkpoint and adapter digests, wrong mode, and an overlong training caption. After reopening the deployment store it confirmed the saved activation. It then bound the adapted output to the published MP4 bytes, revoked the approved deployment and reproduced the original baseline bytes. The Python.NET test process exited successfully after reporting one semaphore at interpreter shutdown. Diffusers also reported its existing generic argument and dtype warnings during baseline loading.

## Remaining acceptance

Semantic clip quality and conditioning fidelity require a useful pinned pretrained checkpoint, rights-cleared examples, independently sampled held-out clips and side-by-side human scoring. Full-size memory use and accelerator behavior remain open. Live UI and authenticated PublisherStudio placement of adapted video require a paired test with the matching PublisherStudio MP4 receiver tolerance and native document verification.
