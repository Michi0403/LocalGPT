# CPU LoRA training and paired serving

On 6 December 2026 LocalGPT trained a fresh LoRA adapter for `HuggingFaceTB/SmolLM2-135M-Instruct`, saved checkpoint 12, reloaded the adapter and produced merged weights. Both the original and trained models failed every serving case. The pilot supports checkpoint and serving provenance. It provides no evidence of improved DX tool use or abstention. [Machine receipt](VALIDATION-20261206-NUTS-SOURCE-LORA.receipts.json)

| Frozen criterion | Base | Trained |
|---|---:|---:|
| Correct function and typed arguments, two families × two seeds | 0/4 | 0/4 |
| Exact JSON null when no tool applies, two seeds | 0/2 | 0/2 |
| Valid whole-response JSON | 0/6 | 0/6 |
| Reached the 72-token allowance | 5/6 | 3/6 |

## Training

Nine local source files matched the cached download identities for revision `12fd25f77366fa6b3b4b768ec3050bf629380bac`. Codex authored and reviewed six examples across Council team inventory, regex catalog search and JSON inspection, and reserved source-generation capabilities for development. The managed dataset recorded `OperatorReviewed`. Codex was the sole reviewer. The three preparation attempts produced identical dataset hashes.

The harness used the source application's registered DX client, Human Collaboration decision component and deferred invocation services with an isolated SQLite profile. Codex testing consumed a separate, exact-request approval for preparation and training. The harness called the production component handler directly. Two CPU attempts using the installed CUDA build of PyTorch stopped at memory admission with 404 and 795 MiB available against a 1,993 MiB estimate. For the third attempt, the QA profile used an offline PyTorch 2.15.0+cpu wheel from the host cache and the installed text-training dependencies. The trainer retained its admission check.

Attempt `cfa9aa3b-be08-4827-98c0-73c39bc2dad6` completed all 12 scheduled FP32 steps over two epochs in 68 seconds and exited with code 0. The development loss fell from 3.635 to 2.738 and reproduced after adapter reload. Each model produced an invalid tool call on the application's separate development case. No effect was executed.

## Conversion and independent serving

Both arms used the same pinned llama.cpp FP16 converter. It omitted the source rotary frequency base of 100,000. Restoring that value on both arms preserved each file's 272 tensor payloads. The final GGUFs matched on inference and tokenizer metadata and all tensor names, shapes and types. Training changed 210 of the 272 tensors.

The panel and typed whole-response criteria were frozen before training and inference. It comprised terminal palette discovery (`rail-gauge`), chat presentation-state discovery (`signboard`) and abstention (`pocket-card`). The 51-case neural evaluation remained separate. Each case used seeds 41 and 53, alternating arm order with one generation per arm per slot. An import-only diagnostic preceded the run and generated zero responses.

All 12 requests completed against the two verified model manifests on a separate CPU-only Ollama 0.40.21 loopback instance with a two-thread bound and identical settings. Every request reported zero GPU memory. Six paired comparisons tied on failure. The pilot used direct model serving, involved no production Council, and resulted in no activation or CR10 transfer claim. After evaluation, both QA listeners and all identified pilot runtimes had exited.
