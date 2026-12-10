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

The matched RTX serving and held-out comparisons are running as a separate test. The pilot has no production activation. PublisherStudio discovered the installed LocalGPT peer, but the reconnect result confirmed that saved 1-Wire trust had expired. Cross-app delivery requires fresh reciprocal pairing with MFA. Full NUTS qualification also requires independently held-out task families and a durable, approved ordinary Council activation.
