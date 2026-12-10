# December 10, 2026 RTX serving and macOS workbench validation

## Windows changes on main

LocalGPT main advanced from `261f651e` to `155bf27b`. The update changes plugin authoring, compiler registration, and the isolated workbench. PublisherStudio main was already current at `981bb6dd`. The full Linux, Windows x64, and Apple silicon package workflow on `155bf27b` passed. The separate macOS installer protection workflow also passed. [Main package workflow](https://github.com/Michi0403/LocalGPT/actions/runs/48565657458) · [Installer protection workflow](https://github.com/Michi0403/LocalGPT/actions/runs/48544751591)

Both installed apps remained healthy during testing. The earlier LocalGPT startup failure followed installation of the Intel package on this Apple silicon Mac. The installed native 8.3.9 package had already started successfully. None of the Windows UI changes alter the native installer.

## External SSD build

With `dotnet build --artifacts-path` the documentation step selected the packaging helper's copied apphost from the application output. That directory lacked its DLL and the helper exited 154. Commit `e042e15d` queries the referenced helper project for its actual target path and resolves the executable beside it. The application builds successfully to a repository-specific output path, and the PDF helper merged 29 parts into a validated PDF of 5,292 pages. The final UI source produced the same page count and a file of 160,455,937 bytes. The local build reported four nullable diagnostics in unchanged source. The build omitted GitHub Pages snapshot seeding to preserve the owner's modified archive.

## Plugin editor and coding workbench

The update in `53d605df` puts captions above the inputs, exposes the starter controls at the editor, and keeps save or build feedback in the dialog while it is open. An overlapping saved toast had covered the Close button and left the dialog intercepting clicks aimed at the workbench. On the final build I verified the starter, save, and mouse-driven close. I then compiled and ran C++ in the embedded workbench by mouse and saw the expected stdout verdict.

The plugin dialog and project compiler form fit a 390 px viewport. The browser compiler fits with a stacked layout at 390 px and shows code and output side by side in the desktop workbench. The standalone C test produced 42 and correctly failed when the expected output was 41. The Hyperlight Python test produced 42, exited 0, and showed a passed stdout receipt. The project form saved the native .NET SDK, validated version 10.0.404, and selected the existing record after an attempt to add the same executable again. The local test profile was separate from the installed app.

The maintained NUTS accounting, neural, transfer, workspace, training-admission, and exact-scoring fixtures passed. A first workspace test invocation passed an MSBuild option as the fixture path. The rerun passed with the SSD output path explicitly supplied and the failed invocation's scratch folder was removed. [Topic branch package workflow](https://github.com/Michi0403/LocalGPT/actions/runs/48571487211)

## RTX training and artifact verification

The archived `all57` base and candidate each continued to fail with HTTP 500 and the runner's missing-key diagnostic. They have four special tokens and no ordinary vocabulary. Their tags and digests were preserved.

I ran the installed app's exact managed Python trainer code with MLX 0.32.5 and MLX LM 0.32.2. The base was the cached Qwen2.5 0.5B Instruct BF16 checkpoint. The attempt ran 80 iterations on 160 synthetic router examples with a separate 12-example validation split. The reloaded adapter passed its forward check. The fused candidate passed 20 of 20 held-out prompts in the local MLX preflight, compared with 1 of 20 for the base. The prompts use four families shared with training, so this pilot does not establish transfer to new task families.

RTX Ollama 0.40.21 refused standalone LoRA adapters. It also rejected the Qwen2 configuration in the direct safetensors import path. The pinned GGUF converter rounded the byte offset of the MLX safetensors header up to eight bytes, shifting the candidate's tensor data by six bytes. I stopped the isolated upload of that candidate before tag registration. The staged repair padded the header and removed the six zero bytes after the payload. The standard safetensors reader then validated the result and all 290 tensors were accounted for.

I converted both checkpoints with llama.cpp revision `10e9780154365b191fb43ca4830659ef12def80f` and quantized both with the checksum-verified macOS arm64 b13145 build. The F16 and Q4_K_M pairs each retain identical tokenizer metadata for 151,936 tokens and differ in exactly the 56 tensor payloads changed by training. [llama.cpp quantization documentation](https://github.com/ggml-org/llama.cpp/tree/master/tools/quantize)

| RTX QA artifact | Q4_K_M model layer SHA-256 |
| --- | --- |
| Base | `7e9b63fd1922f54b332d05d7b5f7b3275977f82974cce3ceed43f45d34654796` |
| Fused LoRA | `ee3c67d0ab80bcdd8b531ec9cd1bf6ebf3fd98db60f8abbfb798491f7dbdd74d` |

## Live qualification

The verified Q4_K_M baseline and candidate served HTTP 200 on the RTX using Ollama 0.40.21. Ollama advertised the exact uploaded layer for both. All 120 matched calls returned HTTP 200 across seeds 173, 257, and 389. The base passed 0 of 60 strict JSON routing cases. The candidate passed 15 of 60. All five sorting examples passed in every repeat. The other three case families failed. The Windows host was powered down before its Chat completion could be confirmed from the installed Mac app. The app did enumerate both new tags from the configured RTX route. The historical tags were preserved.

| RTX tag | Advertised model revision |
| --- | --- |
| `codex-nuts-rtx-20261210:base` | `fa9c20edc101396887d8b9d45422aee6a6551f146b70bdccca131ceea4f3dbd1` |
| `codex-nuts-rtx-20261210:lora` | `42592e1a5a2128563f92d70afe774d90f7d88c6b04e021e694d3e082f511aa0b` |

An isolated Mac llama.cpp test of the exact Q4_K_M files also reproduced 0 of 20 for the base and 5 of 20 for the candidate with unconstrained decoding. Repeating the test with JSON-object decoding gave 0 of 20 for the base and 20 of 20 for the candidate. The earlier raw F16 test yielded 3 of 20 and 5 of 20, respectively. All 15 unconstrained candidate failures were invalid JSON, and all 20 constrained base failures were incorrect values in valid JSON. Run the same frozen comparison in the deployed provider’s supported structured output mode and retain both decoding profiles in the evidence. Full qualification still requires fresh task families, an independent evaluator, and approved ordinary use after activation and restart.

I ran a separate four-case exact-answer assessment in installed LocalGPT’s Benchmark Council for inventory balance, architecture selection, loop arithmetic, and serial scheduling. The completed transcript recorded one shared profile of 4,096 context and 384 output tokens. Inkling 2 Mini passed 4 of 4 and Qwen2.5 0.5B passed 0 of 4. Ollama reported Inkling as a local nvfp4 MLX model. The assessment was left in the application and the original model and Council selections were restored. The installed app enumerated 110 Mac model tags. The saved Steam Deck Ollama address timed out, so the Deck contributed no observations.

PublisherStudio initially reported expired 1-Wire trust. I also used the wrong LocalGPT browser tab to check the identity, which was a disposable QA profile. The installed LocalGPT identity remained unchanged. After the owner reconnected the two installed apps, PublisherStudio logs recorded saved MFA-verified trust and a TCP peer connection. Each saved public fingerprint matched the other installed identity. The LocalGPT reciprocal MFA expiry still read expired when inspected, so an MFA-gated round-trip delivery and ordinary learning receipt remain unverified.

## Follow-up compiler diagnostic

The hosted starter built an unsigned .NET package when the validated SDK was selected. It originally returned only a generic failure when the form used a nonexistent default SDK. Commit `c9b0d950` returns the specific toolchain diagnostic in the plugin dialog and retains the generic message for unrelated exceptions. I reproduced the missing-default path on that commit. A fresh compile using the project’s DevExpress license preflight succeeded with four existing nullable warnings and zero errors. The topic workflow passed Linux, Windows x64, and Apple silicon packaging for `53d605df` before the diagnostic follow-up. [Topic branch package workflow](https://github.com/Michi0403/LocalGPT/actions/runs/48571487211)
