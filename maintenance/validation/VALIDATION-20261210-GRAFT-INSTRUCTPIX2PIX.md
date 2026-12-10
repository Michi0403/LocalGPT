# GRAFT InstructPix2Pix fixture

LocalGPT sends a workspace source image and instruction through its managed image-editing bridge. The original image LoRA recipe admits `StableDiffusionPipeline` for image generation. That objective uses one noisy four-channel latent and caption, while InstructPix2Pix learns from a source image, instruction and edited target. The two paths have different input contracts. [Current image LoRA admission](../../src/LocalGPT/Services/ModelTrainingService.ImageLora.cs#L151) · [Current image-editing bridge](../../src/LocalGPT/Runtime/Python/localgpt_runtime_bridge.py#L459)

Diffusers 0.35.2 samples the edited target latent and applies the VAE scale before adding scheduler noise. It uses the original image latent mode without scaling or noise. The eight-channel UNet receives the two four-channel tensors in that order, with the instruction embedding as text conditioning. The released edit pipeline exposes separate text and image guidance and supports reloading Diffusers LoRA weights. Its full fine-tuning example expands a four-channel base input layer, while this adaptation fixture starts with an existing eight-channel layer and preserves it when applying attention LoRA. [Pinned training script](https://github.com/huggingface/diffusers/blob/v0.35.2/examples/instruct_pix2pix/train_instruct_pix2pix.py#L805-L856) · [Pinned edit pipeline](https://github.com/huggingface/diffusers/blob/v0.35.2/src/diffusers/pipelines/stable_diffusion/pipeline_stable_diffusion_instruct_pix2pix.py)

## Checkpoints and fixture scope

The official InstructPix2Pix checkpoint is `timbrooks/instruct-pix2pix` at Hub revision `31519b5cb02a7fd89b906d88731cd4d6a7bbf88d`. Its Hub card lists the MIT license. The pinned Hub metadata lists 2,132,628,550 bytes for the FP16 UNet, VAE and text encoder or 4,265,122,777 bytes for default-weight files of those same safetensors, before optional weights and metadata. No licensed tiny pretrained edit snapshot surfaced in the checked Hub results. The SSD fixture initializes a compact eight-input and four-output edit UNet locally and saves it with a reproducible manifest. The test uses no external model weights or dataset. [Official pinned snapshot](https://huggingface.co/timbrooks/instruct-pix2pix/tree/31519b5cb02a7fd89b906d88731cd4d6a7bbf88d) · [Hub file metadata](https://huggingface.co/api/models/timbrooks/instruct-pix2pix?blobs=true)

The fixture gives two original synthetic shape pairs to the optimizer and reserves a different shape family for evaluation. Each source and target keeps the same geometry and background while the instructed shape changes color. The PowerShell harness runs two CPU optimizer steps on one Torch thread and then starts a fresh process. Its recorded checks compare fixed-seed baseline and reloaded adapter output, compare a changed source image under the same prompt and seed, verify the baseline remains intact, and separately exercise the existing bridge with the unmodified synthetic edit checkpoint. [Fixture](../../tests/Test-GraftInstructPix2PixFixture.ps1)

## Original 32 × 32 Apple silicon fixture

The fixture passed with one CPU Torch thread and two optimizer steps on CPython 3.12.10, PyTorch 2.8.0, Diffusers 0.35.2, Transformers 4.56.2, PEFT 0.17.1, Pillow 11.3.0 and safetensors 0.8.0. It verified the declared eight-to-four channel shape, finite training loss and a saved nonzero update. All 2,048 trainable parameters belonged to the UNet attention adapters. The seeded local checkpoint occupied 489,884 bytes and its file manifest digest was `41bf71a709f739821daaa6ecf0fe7dcd323be86362c715f3374ca7ff7a10335b`. The reloaded adapter digest was `fac0ee9037adc014b22e8bda16a8542cdf9bd9624a65923d19ab954802895cb0`.

| Observation | Result |
| --- | --- |
| Fixed-seed baseline pixel SHA-256 | `a4a1f39a969092476a1dcaf38f860df4fa7a13d3b613d2dcc6592c4719f3b9e2` |
| Same instruction and seed with a different source | `3f15ecce166431309de87d6028a642fc8e64cdfb7a1ef0db4b6700cb07ab786a` |
| Same original source, instruction and seed after independent adapter reload | `7911f8fcc742c45179f178bde71e0ba6866419cecc2947e0d73b525a43106215` |
| Frozen held-out synthetic denoising MSE | 1.2330570 at baseline and 1.2259641 with the adapter |
| Ordinary managed Python image-edit bridge | Completed with the unmodified synthetic checkpoint and wrote a 32 × 32 PNG |

The baseline reproduced after the adapter load. Diffusers reported no text-encoder LoRA keys because the fixture saves only the UNet adapter. The ordinary bridge also emitted existing warnings from its generic Diffusers arguments. The checkpoint uses seeded initialization, so the results establish conditioning, weight updates and reload plumbing. Editing quality, pretrained compatibility and production admission remain open.

## Approved managed training and serving

The model catalog admits the pinned `StableDiffusionInstructPix2PixPipeline` architecture with eight UNet input channels, four output channels and four VAE latent channels. `localgpt.training.image-edit-lora.run` stages the approved original and edited target using their exact hashes, checks held-out families, and opens an ordinary managed training attempt. The image worker applies the same spatial transform to both images and independently reloads its safetensors adapter. The normal image-generation recipe uses its existing four-channel conditioning path.

`localgpt.training.image-edit-lora.deploy-test` requires separate approval for the exact adapter, checkpoint, original and instruction of one held-out pair. The existing `localai.image.edit.workspace` tool accepts `graftImageEditLoraTestDeploymentId` to select this test, using its frozen CPU render settings. The caller supplies the same original and instruction. The regular image-edit request still serves the base for its selected installation. Revocation checks cover pending and in-flight work, and the isolated image cache has the exact approval record as part of its identity.

The retained PowerShell regression now executes the packaged production worker and verifies a fresh-process reload. On the same tiny 32 × 32 seeded checkpoint it trained 2,048 parameters. The regenerated adapter SHA-256 was `89f5cf514e41fafe012de53f11925a867c84e5a129ed62fd2db7d3e9a3007600`. The packaged worker's held-out denoising MSE was 1.1433607 for the base and 1.1032895 for the adapter. The separate source control continued to change decoded pixels, and the baseline reproduced after reload.

### Compiled workflow on the 64 × 64 seeded fixture

Three separate Release fixture processes shared the same isolated SSD profile. They exercised the production DX handlers, scheduler, embedded Python.NET runtime, and managed artifact publisher on one Torch thread. They did not restart or change either installed application.

| Observation | Result |
| --- | --- |
| Managed training and reload | Attempt `49d32bbe-f6cb-4b93-b907-5905c2dbf903` completed two steps and trained 2,048 parameters. Unapproved training, cross-split image reuse and stale target hashes were refused. |
| Paired held-out result | Denoising MSE was 1.1164505 for the base and 1.0982010 for the adapter. The recorded status stayed `QualityUnqualified`. |
| Exact serving | Adapter SHA-256 `C1780694365C4243FCB326925899D04FDA46BD6EDC32C9C1AD0C4907F359236F` served PNG SHA-256 `D89E88922D1570EF594EA90FB8414060F91AF3CA2A9630B340B8B96096EFC7C0`, identical to the independently verified held-out PNG. The ordinary base PNG was `14D75E1078597B4F3B24979C901F71565A313AD1FE1BD3F69DAF4B0F68A7C45B`. A different source or instruction and an unapproved activation were refused. |
| Publisher-bound handoff | LocalGPT's media delivery store returned the identical 11,150-byte PNG through bounded reads to the authorized fixture peer. It attached the adapter, checkpoint and deployment identities, and refused bytes to another peer. |
| Restart and rollback | The next process resolved the same adapter and PNG, refused changed checkpoint metadata even with a warm cache, and revoked the test. The second restart still refused test serving. The ordinary base PNG remained identical. |
| Existing image-generation recipe | The four-channel seeded `GraftImageLora` fixture completed training, serving and rollback with isolated application paths. The ordinary and adapted outputs remained distinct. |

Release compilation passed with four existing nullable warnings, with documentation and unrelated native toolchain provisioning deferred. A second managed run advertised both image capabilities and reproduced the selected edit recipe, exact adapter and both PNG hashes. The embedded Python test processes emitted one semaphore cleanup warning at shutdown. The isolated Publisher-bound reads established the producer contract. No live signed 1-Wire edit delivery or installed UI approval was exercised here.

## Official checkpoint qualification

The official pinned repository metadata confirms `StableDiffusionInstructPix2PixPipeline`, an eight-input and four-output conditional UNet, four VAE latent channels, an Euler ancestral scheduler, and a Stable Diffusion safety checker. Only metadata was retrieved. The managed worker uses the canonical safetensors filenames at this revision. A later FP16-only acquisition must also select the `fp16` variant explicitly for the shared loader and serving path. [Pinned model manifest](https://huggingface.co/timbrooks/instruct-pix2pix/blob/31519b5cb02a7fd89b906d88731cd4d6a7bbf88d/model_index.json) · [Pinned UNet](https://huggingface.co/timbrooks/instruct-pix2pix/blob/31519b5cb02a7fd89b906d88731cd4d6a7bbf88d/unet/config.json) · [Pinned VAE](https://huggingface.co/timbrooks/instruct-pix2pix/blob/31519b5cb02a7fd89b906d88731cd4d6a7bbf88d/vae/config.json)

Full checkpoint loading and edit quality require an approved resource window and a frozen dataset with sufficient source families. Evaluate the intended change and preservation of unaffected regions against the same source, instruction, seed and guidance in both arms. Preserve the checkpoint's safety settings. The ordinary generic InstructPix2Pix bridge lets the pipeline derive its dimensions from the source. The opt-in test preprocesses the source to the exact recorded verification dimensions and reuses the recorded text and image guidance.
