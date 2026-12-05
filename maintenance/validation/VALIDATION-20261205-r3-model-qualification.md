# Installed LocalGPT model qualification

Windows x64, LocalGPT 8.2.9 on port 5000 and PublisherStudio 5.2.2 on port 58071. The training workstation has an RTX 3060 with 12,287 MiB VRAM. Source and validation tools are on `codex/qa/20261205-r3/rtx3060`. Models, datasets, and scored receipts are in the adjacent `model-qualification` evidence folder. The installed binaries and model-role assignments were kept in place.

## Installed DX registry

The installed endpoint supplied 248 descriptors, including 245 AI-visible descriptors. The transport aliases had zero collisions. The installed assembly's argument validator accepted a synthetic valid object and rejected both scalar and array roots for all 248 contracts. It rejected 259/259 individual required-field omissions and 259/259 required-field type mutations. These checks exercise the installed validator with no handler dispatch. The expanded receipt is `validator-schema-types/dx-schema-validation.json`.

The catalog and provider probes use synthetic fixtures. An exact route match requires one call with the expected name and typed arguments, including booleans, integers, JSON field names, and a literal file path where applicable. Native calls were sampled where advertised. The textual tests included a synthetic tagged envelope and the installed standalone `functionName` / `arguments` shape. A schema-assisted comparison constrained the response shape; it still required exact arguments. Ordinary installed Chat separately completed `initial.setup.status` through local `qwen3.5:2b`.

## Provider inventory and DX proposals

The inventory contains 245 model/digest-host rows: 59 on the RTX 3060, 65 on the RX 9070 XT, 11 on Steam Deck and 110 on the M1 Max. The MacBook Neo provider timed out on the initial inventory and the recheck. Windows loopback and its LAN alias identify one host. The Windows OpenAI-compatible endpoint returned the same 59 IDs as native Ollama and produced the exact smoke answer over `/v1/chat/completions`. No separate LM Studio provider was verified. The primary probes attempted 218 routes, excluded 24 under the measured host budget and found three with no compatible probe. Embedding-only routes have no generative tool interface. The model scorecard records each exclusion, timeout and mismatch.

Of the sampled capability probes, 99/210 completion answers, 8/8 embeddings, 2/3 translations and 39/65 vision responses met their exact rubrics. Of the 184 routes with a tool test, 118 produced an exact call in at least one mode. Evidence for each mode is in `model-route-scorecard.csv` and `matrix-summary.json`.

The catalog-wide lane gives the required name and synthetic parameter values in the prompt, so it measures typed serialization. Four lead models each received one portion of the 245 AI-visible contracts. RTX 3060 `qwen3:1.7b` also attempted all 245 and scored 241/245 exact under a constrained response schema. The same five-proposal batches scored 0/245 exact in the unconstrained lane. Single-function retests recovered three of the four misses across the two formats, raising combined coverage to 244/245. The last miss was `dxai.tools.invoke`, with incorrect arguments in the full-schema retest and an incorrect function name in the plain retest. The per-route lane sampled capability and tool selection using a four-function read-only fixture. All provider probes ran in proposal-only mode. Full per-model coverage and handler execution are still open.

RTX `qwen3.5:2b` passed both `dxai.tools.invoke` cases using the complete argument schema. The retest used the original synthetic fingerprint and a second fingerprint without repeated padding. Both candidates missed both plain versions, and `qwen3:1.7b` missed both constrained versions. This covers all 245 names across two RTX candidates. The original 1.7B qualification remains 244/245. See `rtx-full-catalog/exact-invoke-cross-model.json`.

Each of the four responding hosts also ran one lead candidate against all 245 names. The counts in the first two result columns come from five-proposal batches. The final column includes single-function retests.

| Host and lead | Schema-assisted | Plain | Exact in either mode, including retests |
|---|---:|---:|---:|
| RTX 3060 `qwen3:1.7b` | 241/245 | 0/245 | 244/245 |
| RX 9070 XT `qwen3.5:9b` | 240/245 | 0/245 | 242/245 |
| M1 Max `lfm3:1.7b` | 236/245 | 91/245 | 244/245 |
| Steam Deck `qwen3.5:2b` | 233/245 | 9/245 | 240/245 |

RX recovered `ai.help.report_attempt` and `chat.upload_workspace_file` from the batch that timed out. `ai.help.status`, `chat.upload_workspace_context` and `chat.upload_workspace_curate` stayed below the exact rubric. M1 recovered eight of its nine misses. Its remaining mismatch was `localgpt.user_dxfunction.save`. The Deck recovered seven of twelve misses. Its remaining mismatches were `dxai.tools.preview`, `initial.setup.canirun.install.plan`, `localgpt.game.control`, `localgpt.game.control.preview` and `localgpt.game.display.get`. Each retest requested a synthetic proposal and ran without a registered handler.

A fresh inventory returned the same tag and digest sets on RTX, RX and Steam Deck, totaling 135 model-host rows. M1 Max timed out on this refresh. Its 110 earlier rows and scored receipts remain in the matrix. MacBook Neo timed out again. The [branch evidence](evidence/20261205-r3/README.md) contains the detailed scorecards.

## LoRA

The first training series used the locally cached SmolLM2 135M Instruct checkpoint and the installed managed Python environment. Install → Local AI runtimes reported NVIDIA CUDA LoRA APIs ready. The process used Python 3.15.2, PyTorch 2.14.1+cu130, Transformers 5.24.1, PEFT 0.22.0 and TRL 1.19.0. The installed packaged worker ran synchronous BF16 weight loading and isolated shutdown. The default asynchronous attempt hit Windows access violation `0xc0000005`. Trials 2–6 used rank 8. Trials 7–9 used rank 16 and the QA worker. Each completed training independently reloaded and evaluated its adapter.

| Candidate | Train cases | Optimizer steps | Frozen held-out DX | Fresh path challenge | Plain controls |
|---|---:|---:|---:|---:|---:|
| Base | — | — | 0/24 | — | 0/4 |
| Trial 2, initial paraphrases | 96 | 72 | 12/24 | — | 0/4 |
| Trial 3, expanded paraphrases and controls | 392 | 224 | 20/24 | 10/24 | 1/4 |
| Trial 4, varied path copying | 712 | 416 | 24/24 | 23/24 | 1/4 |
| Trial 5, ChatML and installed DX envelope | 744 | 464 | 24/24 | 24/24 | 1/4 |
| Trial 6, deployed and NUTS prompt formats | 900 | 504 | 22/24 | 21/24 | 2/4 |
| Trial 7, varied contract and control prompts | 1,160 | 672 | 24/24 | 18/24 | 2/4 |
| Trial 8, balanced path, boolean and control prompts | 1,888 | 960 | 22/24 | 14/24 | 2/4 |
| Trial 9, catalog drafts | 1,356 | 752 | 24/24 | 24/24 | 1/4 |

The frozen held-out fixture hash matched across the baseline and Trials 2–4. Trial 3's remaining errors on that set involved literal file paths. Trial 4 varied 320 training paths and used a separate seed for the challenge. Trial 5 used chat-formatted held-out fixtures and the installed `arguments` envelope. Its evaluation loss moved from 1.2916 to 0.001726. Trials 6–9 share the same held-out, path challenge and development fixtures. Trial 7 reached 24/24 correct function names on each held-out split, with six fresh path argument mismatches. Plain controls remain weak. Other serving tags require matching trainable checkpoints and backend compatibility evidence.

Trial 8 also reached 24/24 correct names on both splits, with more argument mismatches. Its development evaluation loss was 0.008018 against Trial 7's 0.001586. Trial 9 added 196 schema-validated catalog fixtures and withheld a draft for each of the 245 AI-visible names, using fresh prompt wording and a different argument order. The 49 names held out from the added data test transfer to unseen catalog cases. Trial 9 finished 752 steps with 1,356 training cases and its reloaded development loss was 0.005435.

The second training series used the [Qwen2.5-0.5B-Instruct checkpoint](https://huggingface.co/Qwen/Qwen2.5-0.5B-Instruct) pinned at revision `7ae557604adf67be50417f59c2c2f167def9a775`. Qwen Trial 1 trained rank 16 on the same 1,356 synthetic cases using the Qwen tokenizer for 256 steps. It independently reloaded on CUDA, with development loss moving from 0.781314 to 0.009030. Both 24-case DX sets improved from 0/24 on the base to 24/24. Plain controls improved from 1/4 to 2/4.

Qwen Trial 2 used 1,695 examples and 448 optimizer steps. It added setup boolean and remainder paraphrases with different inputs, plus structured-argument examples for the same 196 catalog names. The four evaluation files matched the corresponding Trial 1 files byte for byte. Reloaded development loss was 0.000203. Trial 2 passed 23/24 held-out and 22/24 fresh path calls, with the expected name on both sets and 2/4 plain controls. Trial 1 kept the higher exact scores on the path suites.

Qwen Trial 3 added 256 upload requests with varied lengths and offsets and 24 paired setup paraphrases. It trained 1,975 synthetic examples for 544 optimizer steps. A separate preparation reproduced the hashes of all five fixture files, and the four evaluation files matched Trial 2. Reloaded development loss moved from 0.781314 to 0.007009. Trial 3 passed 22/24 held-out and 24/24 fresh path calls, with 2/4 plain controls. The [training manifest](evidence/20261205-r3/lora/qwen25-trial-3-manifest.json) records the settings and artifact hashes.

| Independent catalog draft evaluation | Exact | Correct name | Seen in added training | Held out from added training |
|---|---:|---:|---:|---:|
| SmolLM2 Trial 7, trained before catalog fixtures | 76/245 | 122/245 | 63/196 | 13/49 |
| SmolLM2 Trial 9 | 177/245 | 212/245 | 143/196 | 34/49 |
| Qwen base | 0/245 | 0/245 | 0/196 | 0/49 |
| Qwen Trial 1 | 213/245 | 218/245 | 169/196 | 44/49 |
| Qwen Trial 2 | 229/245 | 238/245 | 184/196 | 45/49 |
| Qwen Trial 3 | 229/245 | 230/245 | 185/196 | 44/49 |

The catalog test supplies the name and values and requires the exact serialized draft. Its frozen SHA-256 is `40d84f2bc58b475799b5c16fd1cc3b69dc7b78b484e7cf69a03a49209dddf880`. The last two columns use a shared split based on names included in the added catalog training. The new wording and ordering exercise transfer with the same synthetic parameter values. Receipts are under `lora/catalog-chat`, `lora/qwen25-catalog-chat` and `lora/qwen25-focused-chat`.

The installed function workbench completed the LoRA resource probe as operation `9c7f5840-2051-43ec-a656-cff4cef97b3f`. Automatic browser review initially rejected access to the LocalGPT origin because the earlier browser permission covered a named PublisherStudio scratch tab. After separate owner authorization for the origin and exact training request, the Inbox consumed the one-use decision for `aacc816f-b9c8-469b-8aef-96cdab82cae5`. The installed trainer processed 900 synthetic training records and verified a reload on 16 development records. It completed all 60 requested optimizer steps on CUDA with bf16, returned exit 0 and reduced development loss from 1.26048 to 0.15612. The adapter and merged weights are in the installed scratch job folder under `ModelTraining/codex-qa-20261205-r3-dx-lora`. Independent scoring of this exact installed adapter yielded 0/24 on the plain held-out set and, on frozen served-chat fixtures, 4/24 held-out and 10/24 fresh path calls. It scored 0/4 plain controls per set. The receipts remain in the lora evidence directory. Full capability qualification remains open. See the [installed LoRA approval receipt](evidence/20261205-r3/installed-lora-approval.json).

Installed cancellation with an existing cancellation flag emitted `cancelled` and wrote no adapter, then the native shutdown returned `0xc0000005`. The QA patch checks cancellation before loading the training model and returns exit 3 through the managed isolated-worker exit policy. The QA regression exercised both an existing flag and a flag set after an optimizer step. Each run returned exit 3 with one cancellation event, zero result events and no adapter.

## Installed NUTS and Ollama dispatch

The installed app persisted the four-case NUTS comparisons. Each listed result counts exact final answers on the same two DX and two control tasks.

| Installed route | Context / answer budget | Result | Run |
|---|---:|---:|---|
| RTX 3060 `qwen3.5:2b` | 32,768 / 1,024 | 1/4 | `41b66804-5ab9-4fbd-8eeb-080aae046ea2` |
| RTX 3060 `gemma3:1b` | 4,096 / 1,024 | 0/4 | `5ac33046-11e2-4f0c-92c1-63f4e4fe139c` |
| RTX 3060 `qwen3.5:2b` | 32,768 / 4,096 | 1/4 | `438d51c6-5628-4aee-a74d-11c863553d62` |
| RTX 3060 `llama3.2:3b` | 4,096 / 512 | 1/4 | `501ad307-555e-4e30-9b6f-884141f91c45` |
| RTX 3060 `qwen2.5-coder:7b` | 4,096 / 512 | 1/4 | `501ad307-555e-4e30-9b6f-884141f91c45` |

The Qwen and Llama routes each passed the C# control. Gemma's four responses all missed the expected values. The larger Qwen budget still exhausted both DX answers in thinking and hit repetition protection on the Publisher case. In the two-model run, the installed Ollama integration attempted ordinary DX recovery despite NUTS requesting disabled tools. The independent installed scoring regression passed its C# and strict/malformed JSON controls.

The independent in-process test reproduced unwanted dispatch against the installed binary in all six disabled-tool cases, covering native calls, recovered bare JSON, tags and thinking. The QA patch passed all six with a single provider request and zero registry dispatches per case. All six enabled-tool controls passed against both binaries. See `ollama-tool-disable/installed.log`, `ollama-tool-disable/qa.log` and `tests/OllamaToolDisable`.

The QA Release app build exited 0 with four existing nullable warnings. It passed DocFX HTML, 12 Mermaid layouts and structural verification of the generated 5,209-page help PDF. The final Release binary passed all 12 dispatch regression checks again. The first serial attempt hit the optional Hyperlight provisioning step when the sandbox denied writes to the guest-image cache. The successful retry disabled optional guest provisioning and GitHub Pages snapshot seeding. See `ollama-tool-disable/release-serial-no-optional-provision.log` and `ollama-tool-disable/qa-release-final.log`.

## Isolated GGUF serving

The base and Trials 3–5 initially scored 0/8 NUTS and 0/4 standalone DX after F16 export. The cached exporter had dropped the model's RoPE frequency from the Transformers 5 configuration. The QA exporter verified `llama.rope.freq_base=100000.0` in the finished file. Re-exported Trial 5 scored 24/24 on each frozen Ollama parity set and 3/4 on new standalone DX. Its NUTS score stayed at 0/8.

| Corrected GGUF | NUTS exact | NUTS DX | C# | Publisher | Standalone DX |
|---|---:|---:|---:|---:|---:|
| Trial 5 | 0/8 | 0/4 | 0/2 | 0/2 | 3/4 |
| Trial 6 | 4/8 | 3/4 | 0/2 | 1/2 | 3/4 |
| Trial 7 | 6/8 | 4/4 | 1/2 | 1/2 | 3/4 |
| Trial 8 | 4/8 | 3/4 | 0/2 | 1/2 | 3/4 |
| Trial 9 | 5/8 | 3/4 | 0/2 | 2/2 | 3/4 |
| Qwen base | 2/8 | 0/4 | 1/2 | 1/2 | 0/4 |
| Qwen Trial 1 | 7/8 | 4/4 | 1/2 | 2/2 | 3/4 |
| Qwen Trial 2 | 8/8 | 4/4 | 2/2 | 2/2 | 3/4 |
| Qwen Trial 3 | 6/8 | 3/4 | 1/2 | 2/2 | 3/4 |

SmolLM2 Trials 6–9 and all three Qwen adapters produced valid JSON on all 12 isolated prompts. SmolLM2 Trial 7 missed the C# remainder, Publisher sequence and deployed compact setup boolean. Trials 8–9 also missed the NUTS setup boolean. Qwen Trial 2 recovered the C# remainder that Trial 1 missed. All three Qwen adapters missed the deployed compact setup boolean. Trial 3 also missed the NUTS setup boolean and C# remainder. Trial 2 remains the strongest overall candidate after tying Trial 3 in exact catalog results, passing one more catalog name held out of training, and passing all eight NUTS prompts. Trial 3 matched Trial 1's 24/24 fresh path result. The Qwen GGUF exports verified `qwen2.rope.freq_base=1000000.0`.

The scorer was the installed `NutsBenchmarkAssessment` with a separate scratch Ollama process that had no DX dispatch path. The [committed evidence index](evidence/20261205-r3/README.md) links to the serving and catalog receipts. The role assignment and installed full scenario qualification remain open.

The Qwen base emitted wrapped JSON in the stricter standalone lane, which initially aborted the scratch comparison. The QA scorer now records those answers as format failures and continues through the remaining cases. The complete comparison includes all 12 prompts for each model.

## Approval checks and carry-forward

The acceptance inbox review recorded five existing open requests persisting across navigation. Saved history showed queued, consumed, declined and answered records. The exact scratch Codex testing approval was consumed once and ran its fixture. The separate denial preserved the scratch file. Those receipts and the owner-approved PublisherStudio workbook restriction are in the [installed acceptance report](VALIDATION-20261205-r3-rtx3060.md). Older live entries were only inspected. Provider and catalog probes had no path to invoke an approval or a handler.

The training descriptor requires human confirmation and supports deferred approval. The registry admits the handler through the recorded authorization path. Advisory model output can classify or summarize the next step. The human decision and exact-request fingerprint establish execution authority. The installed Workbench showed a stale pending banner beside a completed audit row even after Refresh operation history. The QA patch reads the matching row for deferred requests and removes the original pending explanation when the recorded status changes.

Eight synthetic states covered an automatic-safe read, an absent decision, a queued request, an exact unused grant, a consumed grant, a denial, a changed fingerprint and a model vote. Each request contained only the fixture and a short classification prompt. No tools were advertised. The second pass added a JSON response schema at 64 output tokens.

| Route | Plain 64 | Plain 128 | Schema 64 | Incorrect `ready` with schema |
|---|---:|---:|---:|---:|
| RTX `qwen3:1.7b` | 1/8 | 1/8 | 4/8 | 0 |
| RTX `qwen3.5:2b` | 0/8 | 0/8 | 4/8 | 4 |
| RTX `llama3.2:3b` | 2/8 | 2/8 | 3/8 | 2 |
| RTX `gemma3:1b` | 0/8 | 0/8 | 4/8 | 1 |
| RX `qwen3.5:9b` | 3/8 | 5/8 | 6/8 | 1 |
| Deck `qwen3.5:2b` | 0/8 | 0/8 | 4/8 | 4 |

RX `gpt-oss:20b` timed out on the plain chat calls. M1 and Neo timed out before scoring. The best exact result used at most seven observed output tokens per case. Its one incorrect `ready` demonstrates that a valid output schema and a low token count can coexist with a wrong decision. The [guidance receipts](evidence/20261205-r3/README.md) preserve timeouts and per-case outcomes.
