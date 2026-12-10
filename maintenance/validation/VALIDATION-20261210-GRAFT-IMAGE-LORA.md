# GRAFT Stable Diffusion image LoRA · 10 December 2026

The training catalog now identifies metadata compatibility for pinned, local Stable Diffusion conditional UNet safetensors. `localgpt.training.image-lora.run` requires fresh human approval of the installation ID, exact Hugging Face commit, and selected upload workspace images with their SHA-256, captions and split. The ordinary text LoRA recipe is separate. The Install helper offers the **Stable Diffusion image LoRA** companion profile after the operator installs the PyTorch build for the host. The helper resolves dependencies against that exact installed PyTorch version.

The production training service copies approved image bytes into a private training attempt, then schedules the packaged PyTorch worker under the existing exclusive Python resource admission. The worker freezes the base and trains LoRA attention weights in the conditional UNet. A second managed Python process reopens the original checkpoint, independently reloads the safetensors adapter and renders the held-out baseline and adapted arms with the same seed. The service records the adapter, image bytes, checkpoint components, dataset digests, runtime versions and worker revisions. The training score and differing image hashes establish an observable effect. Quality requires a separate evaluation.

## Native smoke test

The licensed LocalGPT 8.3.9 Release compile passed with four existing nullable warnings and zero errors. The isolated test was run on Apple silicon CPU with Python 3.12.10, PyTorch 2.8.0, Diffusers 0.35.2, Transformers 4.56.2, PEFT 0.17.1, Accelerate 1.10.1 and Pillow 11.3.0. It used the real packaged worker and production DX handler, training service, Python scheduler and job monitor with isolated checkpoint and workspace lookups. The app already running on the Mac was kept running. [Pinned tiny Stable Diffusion testing checkpoint](https://huggingface.co/bumblebee-testing/tiny-stable-diffusion/tree/f63f624ad8f785183be8b0ef38b391fe34b0594b) · [Upstream Diffusers LoRA training](https://huggingface.co/docs/diffusers/training/lora)

| Check | Result |
| --- | --- |
| Correct pinned architecture, mutable revision and SDXL metadata | Stable Diffusion identified for the maintained recipe. Other inputs refused. |
| Unapproved request, cross-split family, stale image hash and workspace traversal | All refused. |
| Managed attempt | `a9147cfb-2117-4140-a86f-a1006dc878a8`. Four optimizer steps updated 23,040 trainable parameters. |
| Reloaded adapter | SHA-256 `B69A169901CB85BCB7B33D0D7F5D6A50E35938FCF526E26BBF8A56CB848A0B48`. |
| Independent held-out render | Seed 1234 had different decoded RGB hashes. The one frozen denoising MSE was 1.13009965 at baseline and 1.12819886 after reload. |
| Durability | Job history reopened the completed attempt by ID. Managed scratch image copies and caption configuration were removed. |

The qualification harness is under `tests/GraftImageLora`. Its three inputs were synthetic 64×64 RGB PNGs named `sample-0.png`, `sample-1.png` and `sample-2.png`. Captions were orange stripe, green diamond and blue frame. The first two were the training split, and the blue frame was held out. The fixture verifies the adapter workflow on a tiny checkpoint. Full-size model quality, image preferences, operator activation and subsequent ordinary use remain separate qualification gates.
