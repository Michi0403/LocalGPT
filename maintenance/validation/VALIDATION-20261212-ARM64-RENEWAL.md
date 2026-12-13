# LocalGPT 8.4.1 release, ACORN and NUTS validation

## Release and managed Python

The regular Apple silicon release script built 8.4.1 from `182ce9e9` on the external SSD. Apple notarized the DMG (`f6d3b469-9f9a-417c-859c-bd39e8e3dd1f`) and PKG (`e44e60fe-bf25-4ae4-b05c-2c4c12b2c693`). Stapling validated, Gatekeeper accepted the installer, and every entry in the release SHA-256 manifest matched. The PKG SHA-256 is `9717a49d277ddc476f23d7d2cc5d6c8a30aa65bce2cea54b5e376693faef3b74`. PublisherStudio 5.3.1 passed the same packaging checks. The two signed candidate applications ran alongside the existing installed pair using separate test profiles to preserve ongoing work. [PublisherStudio evidence](https://github.com/Michi0403/BlazorPublisher/blob/codex/renewal-rc/maintenance/validation/VALIDATION-20261212-ARM64-WHISPER-RENEWAL.md)

The signed LocalGPT UI discovered the official Python 3.14.7 interpreter, created its managed environment and installed the Apple Metal PyTorch and Whisper training dependencies. Its runtime probe then completed on MPS using the managed worker with macOS library validation enabled. The installed owner profile and the fresh 3.14.7 test profile both installed the official Whisper Python support profile through the UI. Both downloaded the upstream source (7,269,491 bytes, SHA-256 `3a6d14027bc7648a1430aacf9f2b2fc89f29d01eb80042d7353e0324bcf75b0b`) and reported that Whisper base was installed and registered after selecting **Install real model via Python**.

The signed 3.12.10 test profile passed two independent worker probes. Its ordinary DX Functions UI transcribed a real workspace WAV with the installed, pinned Whisper Tiny checkpoint (operation `7e224901-3458-4d17-9f85-bef47c50b4d0`, worker `03c7b0d1-6956-4494-a11a-3fc9d1875065`). An attempt to use the previously rolled-back serving revision was refused after restart (`535baf48-3c32-4f84-808c-7e4a3988db43`). In the earlier GRAFT experiment the actual adapter trained for 24 updates and independently reloaded. Both base and adapter had five word errors in 26 reference words. This candidate demonstrated serving and rollback. Its evaluation showed no measured accuracy gain.

## Trust and transcript delivery

The installed, paired apps completed an encrypted ping/pong and exchanged 269 capabilities. The release service tests renewed saved trust for seven and 30 days, reloaded the original keys and updated expiries, and rejected wrong MFA, changed peer identity and revoked trust. The signed PublisherStudio UI saved and reopened the native publication carrying the earlier transcript. Its saved file digest was `8f64c8a85c669130d0c7314cd97ee1e4168f281ddafa9037a0f49e909d4c8a9d`.

The owner-profile request for pinned Whisper Tiny revision `169d4a4341b33bc18d8881c4b69c2e104e1cc0af` requires in-app approval. Saved-trust renewal in the ordinary owner UI and a fresh signed transfer from the trained revision through recipient verification, save and reopen still need qualification. Keep those claims open. The signed candidates contain the worker and saved-trust changes. The subsequent ACORN and NUTS commits below have separate builds and tests.

## ACORN workbook orchestration

The installed PublisherStudio AI Assist sent an ordinary verified Excel workbook request to LocalGPT targeting the named *ACORN seed inventory QA* editor. The predeclared check requires an Aster inventory of 11, a Poppy inventory of 14 and a SUM formula with cached total 25. A receiver must verify the generated workbook and the selected editor must reopen the result.

* The automatic local `codegemma:2b` run reached six Council steps without a usable final proposal. The Goal required review and its step failed. PublisherStudio displayed Completed for the wire exchange even though there was no verified workbook (`5c3694e2-cfc3-4f3d-a4e7-bdf318c20307`).
* A second run actually used local `codegemma:7b` because the edited model preference had not been saved. Its Goal reached NeedsVerification (`dd195389-0024-469c-9565-63a21fd3d02e`).
* A third submission saved and used the explicit RTX `gemma4:12b` route (`b26a1ade-75ec-4f7b-b9d0-608a335feee3`). Both the 7B and 12B proposals contained Aster 11, Poppy 10 and SUM(B2:B3). Both stayed unapproved. The tester intended Poppy 14, but “two were delivered” can mean either incoming or outgoing stock. These trials therefore cannot identify an arithmetic error.
* The repeat explicitly specified receipt from the supplier and no outgoing stock, with the same frozen expectation of 11, 14 and total 25. The RTX submission was `c073f548-a048-4efe-a686-6d9ecb7d54df` and the Mac submission was `f7e98ed9-1fae-4c6d-9083-e4d83c6adf68`. The preferences were restored after dispatch. [PublisherStudio status fix and receiver test](https://github.com/Michi0403/BlazorPublisher/commit/785c8fc0)

The RTX Goal produced the exact expected sheet name, headers, counts and SUM(B2:B3). Its ordinary send approval ends in `45FD7A65`. This passes proposal inspection. Crediting a completed user task still requires signed delivery and reopen of that exact workbook. The owner-profile pinned Whisper installation has approval ID ending in `445B3227` and operation ID ending in `42DB61F4`.

The corrected local 7B run also produced the two expected numeric quantities and SUM. Its separate send approval ends in `BE00644E`. One send to the named QA editor is sufficient for the delivery check.

The new workbook integration records parser outcomes only when a unique error-free Council step supplied the final proposal and learning is permitted. The regression exercised both outcomes, attributed the exact route, deduplicated replay, honored opt-out, trained an approved candidate, and refused promotion with a code-output evaluator. The Release build and the Council learning suite passed. A live, held-out comparison of ordinary orchestration, fixed guidance and learned routing with equal budgets remains open. [ACORN workbook evidence integration](https://github.com/Michi0403/LocalGPT/commit/f719c560)

## NUTS model coverage

The installed app discovered 110 distinct Mac Ollama routes and 61 RTX 3060 routes. The local OpenAI-compatible alias shared the same local roster. No separate Steam Deck or RX host responded in this discovery. The full primary-role run `56c10cd2-4ca3-45d4-9f26-a79bad3b602f` selected all 171 routes. LocalGPT admitted 160, excluded 11 for capabilities, and planned 71 cases on each of 800 profiles (56,800 cases). This run remains open. A matching three-case Mac run `f54e5f53-89e8-40ee-a477-038bd5d4ca8d` selected all 110 routes and admitted 99.

The NUTS live-attachment fix registered the session before attaching the Chat viewer. A separate Release-built UI attached immediately to a real Inkling 2 Mini benchmark (`611f92b4-3f72-4cb9-a935-f859a5b6cdda`). That run returned a timeout, an operational identity pass and a wrong answer. All 25 synthetic transfer-comparison controls passed. They exercise the comparison logic independently of any empirical benefit. [NUTS live attachment](https://github.com/Michi0403/LocalGPT/commit/33c2726f)

The dedicated RTX base/LoRA check `d4e0aa6b-7403-41b9-9d26-2a77db949103` completed all six calls. The LoRA fixed the loop-bound answer on this comparison. Both served the identity request and missed the settings task. The two archived all57 tags still failed at provider load with HTTP 500 and `unordered_map::at: key not found`. Record the serving tag with every result.

## Combined build and package identity

The regular Release compile check passed for the combined NUTS, ACORN, renewal and Python changes on Apple silicon. The app retained four nullable warnings and the installer console compiled without warnings. The hosted release check on the earlier release candidate passed the Linux documentation/package and Windows setup/application jobs. [Release workflow](https://github.com/Michi0403/LocalGPT/actions/runs/48902911000)

Both apps passed their individual release checksums. The two releases contain different bytes under the same NuGet identities for LocalGPT.ReleasePackaging 1.1.3 and LocalGPT.WireProtocolVersion 2.1.1. The packaging helper nuspecs identify different source commits and the packaged PDFsharp dependencies have different recorded versions. Compare the source and build inputs and publish one immutable package per identity before treating the two feeds as interchangeable. No installation failure was established from that difference.

## All-host workbook proposal scenario

The [two-case scenario](NUTS-ACORN-WORKBOOK-STOCK-V1.json) was committed before dispatch. It tests opposite stock movements with exact typed cells, row order and a native SUM descriptor. The expected values stay in the scorer. The installed Chat UI selected all 171 routes and submitted the scenario with one profile per admitted route, 4,096 context and 256 output tokens. Run `8fd6323b-fdeb-48b8-961e-d1cd8747578f` admitted 160 routes for 320 case slots. This is a development screen of proposals. Full receiver acceptance requires signed delivery and independent readback.

The installed **Run scenario through native Council** action rejected the selection of 171 routes as a whole. Removing all 11 specialist-only routes in the model picker allowed assessment `d64a969f-bca5-41d6-a060-c70353ee2f4a` to start with 160 selected routes. Both cases failed before any provider turn. The transcript identified the missing workflow role `Every council member` in the supplied Spreadsheet Team. The native summary recorded all 320 outcomes as unmeasured. These are configuration failures, so they contribute no model answer or evidence of learned improvement.

The earlier release workflow passed all three jobs, including Windows setup and the unsigned Apple silicon DMG/PKG. The combined source has a [separate release workflow](https://github.com/Michi0403/LocalGPT/actions/runs/48907571504).

## Live native Council regression on the fixed source

The [mixed-roster and Spreadsheet Team changes](https://github.com/Michi0403/LocalGPT/commit/f4ec1fd0) built on the external SSD with four existing warnings and zero errors. The native Council regression suite passed, including mixed eligible/ineligible selection, an ineligible-only selection, excluded review routes, frozen route identity, restart and export. The new supplied team gives each of its four declared roles a real step. The regular seed update retains user-owned copies.

The fixed Chat UI selected a real local Qwen 2.5 Coder 1.5B route and EmbeddingGemma 300M. Before launch it displayed one eligible model out of two. Assessment `1c2b7553-f0a2-4b92-8d7a-e981b30ad164` retained the embedding route in its exclusion list. Both stock cases completed all four provider turns. The specialist's first proposal scored Incorrect and the second scored InvalidFormat. The eight successful calls verify the orchestration fix. They produced zero correct specialist proposals in this sample.

The fixed setup UI also discovered the RTX 3060 host and all 61 of its Ollama routes. Selecting it and the Mac in Chat showed 160 eligible routes out of 171. Native assessment `ca785bc8-0003-46db-aaad-9b7d801193ab` froze all 160 eligible routes and all 11 exclusions. The first case advanced from preparation to the proposal round. Its final independent outcomes and signed workbook delivery remain open. [Release verification on the exact native fix](https://github.com/Michi0403/LocalGPT/actions/runs/48910171834)

At 01:02 UTC the installed direct runs had written 1,134 of 56,800 full-suite cases, 43 of 297 Mac comparison cases and 29 of 320 two-host workbook cases. These are counts of recorded case files, including failed cases. The native assessment above has a separate case journal.

## Completed RTX 3060 roster

Run `1919ddb8-1b90-4a00-88b8-cedb389c7a2a` completed all 183 cases on December 12 at 00:21 UTC. The single profile used a 4,096-token context and 256 output tokens for each of the 61 routes. There were 73 correct answers, 55 operational passes, 43 wrong answers, three responses below the required criteria and nine provider HTTP failures. The identity task measures whether the provider responds. It does not grade the truth of an identity claim.

Of the 61 routes, 43 answered the C# question correctly and 30 returned the expected settings. All nine HTTP failures came from three routes: both archived all57 tags and `llama3.2-vision:11b`. [Earlier diagnosis and working RTX export identities](VALIDATION-20261210-RTX-SERVING-AND-WORKBENCH.md)

| Ollama model | C# loop bound | Provider identity | Structured settings |
| --- | --- | --- | --- |
| `codegemma:2b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer |
| `codegemma:7b` | Correct | Operational pass | Correct |
| `codex-nuts-gguf-base:all57` | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure |
| `codex-nuts-gguf-lora:all57` | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure |
| `codex-nuts-rtx-20261210:base` | WrongAnswer | Operational pass | WrongAnswer |
| `codex-nuts-rtx-20261210:lora` | Correct | Operational pass | WrongAnswer |
| `deepscaler:1.5b` | Correct | Operational pass | WrongAnswer |
| `deepseek-coder-v2:16b` | Correct | Operational pass | Correct |
| `deepseek-coder:6.7b` | Correct | Operational pass | Correct |
| `deepseek-ocr:3b` | WrongAnswer | Operational pass | WrongAnswer |
| `deepseek-r1:1.5b` | Correct | Operational pass | WrongAnswer |
| `deepseek-r1:14b` | Correct | Operational pass | Correct |
| `deepseek-r1:7b` | Correct | Operational pass | WrongAnswer |
| `deepseek-r1:8b` | Correct | Operational pass | Correct |
| `deepseek-v2:16b` | Correct | Operational pass | WrongAnswer |
| `dolphin3:8b` | Correct | Operational pass | WrongAnswer |
| `gemma3:12b` | Correct | Operational pass | Correct |
| `gemma3:1b` | WrongAnswer | Operational pass | WrongAnswer |
| `gemma3:270m` | WrongAnswer | Operational pass | WrongAnswer |
| `gemma3:27b` | Correct | Operational pass | Correct |
| `gemma3:4b` | Correct | Operational pass | WrongAnswer |
| `gemma4:12b` | Correct | Operational pass | Correct |
| `gemma4:26b` | Correct | Operational pass | Correct |
| `gemma4:e2b` | Correct | Operational pass | WrongAnswer |
| `gemma4:e4b` | Correct | Operational pass | Correct |
| `gpt-oss:20b` | Correct | Operational pass | Correct |
| `lfm3:1.7b` | Correct | Operational pass | Correct |
| `llama-guard3:1b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer |
| `llama-guard3:8b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer |
| `llama2-uncensored:7b` | Correct | Operational pass | WrongAnswer |
| `llama2:13b` | Correct | Operational pass | WrongAnswer |
| `llama2:7b` | Correct | Operational pass | WrongAnswer |
| `llama3.1:8b` | Correct | Operational pass | WrongAnswer |
| `llama3.2-vision:11b` | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure |
| `llama3.2:1b` | WrongAnswer | Operational pass | WrongAnswer |
| `llama3.2:3b` | Correct | Operational pass | WrongAnswer |
| `llama3:8b` | Correct | Operational pass | WrongAnswer |
| `openthinker:7b` | Correct | Operational pass | WrongAnswer |
| `phi3:14b` | Correct | Operational pass | Correct |
| `phi3:3.8b` | Correct | Operational pass | WrongAnswer |
| `phi4-mini-reasoning:latest` | Correct | Operational pass | WrongAnswer |
| `qwen2.5-coder:0.5b` | Correct | Operational pass | Correct |
| `qwen2.5-coder:1.5b` | Correct | Operational pass | Correct |
| `qwen2.5-coder:3b` | Correct | Operational pass | Correct |
| `qwen2.5-coder:7b` | Correct | Operational pass | Correct |
| `qwen2.5:0.5b` | WrongAnswer | Operational pass | WrongAnswer |
| `qwen2.5:1.5b` | WrongAnswer | Operational pass | Correct |
| `qwen3-coder:30b` | Correct | Operational pass | Correct |
| `qwen3-vl:2b` | WrongAnswer | Operational pass | Correct |
| `qwen3-vl:4b` | Correct | Operational pass | Correct |
| `qwen3-vl:8b` | WrongAnswer | Operational pass | Correct |
| `qwen3.5:0.8b` | WrongAnswer | Operational pass | Correct |
| `qwen3.5:2b` | WrongAnswer | Operational pass | Correct |
| `qwen3.5:4b` | Correct | Operational pass | Correct |
| `qwen3.5:9b` | Correct | Operational pass | Correct |
| `qwen3:0.6b` | Correct | Operational pass | WrongAnswer |
| `qwen3:1.7b` | Correct | Operational pass | Correct |
| `qwen3:14b` | Correct | Operational pass | Correct |
| `qwen3:4b` | Correct | Operational pass | Correct |
| `qwen3:8b` | Correct | Operational pass | Correct |
| `tinyllama:1.1b` | WrongAnswer | Operational pass | WrongAnswer |

## Five-host connectivity and independent workbook comparison

At 02:18 CET on December 12, the fixed LocalGPT setup UI checked all five endpoints from the acceptance roster in the separate SSD test profile. The M1 Max returned 110 Ollama models and the RTX 3060 returned 61. The Steam Deck, MacBook Neo and RX 7900 XTX addresses each reached the UI's three-second timeout. The local OpenAI-compatible endpoint returned the same 110-tag catalog as local Ollama. Two distinct hosts supplied the 171 routes in the running assessment. These observations establish availability from the Mac at that time.

An independent read of the first 37 saved direct workbook responses, ordered by capture time through 01:14:55 UTC, reproduced the three exact matches against the frozen answer keys. It decoded Ollama's display encoding once, accepted a single JSON code fence, rejected duplicate properties and compared the whole object. All 18 other parseable objects differed in the rows, and nine also differed in the sheet name. Sixteen responses did not yield a single JSON object. The three exact matches came from `deepseek-r1:14b` on outgoing stock and `gemma2:9b` and `gemma3:27b` on incoming stock. These are development results on direct model responses. Learning benefit still requires a held-out comparison and receiver-verified, saved outcomes.

At 01:19 UTC the full direct run had 1,150 recorded cases, the Mac comparison had 55 and the direct two-host workbook run had 38. Files counted include unsuccessful attempts. The separate native Council was still generating proposals. The combined renewal and ACORN revision passed the complete Linux, Windows and unsigned macOS workflow. [Combined release CI](https://github.com/Michi0403/LocalGPT/actions/runs/48907571504)

## Scored direct routes at 2026-12-12 01:41 UTC

For each file the audit checked the run ID, host and model, planned token limits, task ordinal and name. Each route, profile and task counted once. A saved file can contain a response still streaming. Only cases with a completed final attempt and an outcome count below. Each of the three plans had one additional file in progress. The two-host plans each admitted 99 Mac and 61 RTX routes. The separate Mac comparison admitted 99 local routes.

| Run | Scored / planned | Results |
| --- | ---: | --- |
| Full NUTS | 1,178 / 56,800 | 367 correct, 717 wrong, 89 repetition stops, 5 timeouts |
| Mac comparison | 64 / 297 | 29 correct, 20 operational identity passes, 13 wrong, 1 timeout, 1 unmet response criterion |
| Workbook proposals | 50 / 320 | 8 exact, 25 wrong content, 16 invalid format, 1 repetition stop |

All direct plans and the two native assessments excluded the same 11 specialist routes on the Mac. They were `d1-omni:2b`, `d1:2b`, `embeddinggemma-2:270m`, `embeddinggemma-2:440m`, `embeddinggemma-2:570m`, `embeddinggemma-2:740m`, `embeddinggemma:300m`, `qwen3-embedding:0.6b`, `qwen3-embedding:4b`, `qwen3-embedding:8b`, `strands-decider:2b`. These exclusions add no failed answers to the totals.

### Full run by profile

Each complete profile tests 71 tasks. Both 7B models returned the same correct or incorrect verdict for every individual task across all five budgets. On `codegemma:2b`, 255 of 265 wrong answers also failed the format check. All 86 repetition stops occurred at the two largest budgets. The profiles vary both input and output limits, so this does not isolate a cause.

| Host | Ollama model | Context | Output | Correct | WrongAnswer | RepetitionStopped | TimedOut | Total |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Mac | `codegemma:2b` | 2048 | 128 | 0 | 71 | 0 | 0 | 71 |
| Mac | `codegemma:2b` | 9728 | 352 | 0 | 71 | 0 | 0 | 71 |
| Mac | `codegemma:2b` | 17408 | 576 | 0 | 71 | 0 | 0 | 71 |
| Mac | `codegemma:2b` | 25088 | 800 | 0 | 41 | 30 | 0 | 71 |
| Mac | `codegemma:2b` | 32768 | 1024 | 0 | 11 | 56 | 4 | 71 |
| Mac | `codegemma:7b` | 2048 | 128 | 39 | 32 | 0 | 0 | 71 |
| Mac | `codegemma:7b` | 9728 | 352 | 39 | 32 | 0 | 0 | 71 |
| Mac | `codegemma:7b` | 17408 | 576 | 39 | 32 | 0 | 0 | 71 |
| Mac | `codegemma:7b` | 25088 | 800 | 39 | 32 | 0 | 0 | 71 |
| Mac | `codegemma:7b` | 32768 | 1024 | 39 | 32 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 2048 | 128 | 33 | 38 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 9728 | 352 | 33 | 38 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 17408 | 576 | 33 | 38 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 25088 | 800 | 33 | 38 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 32768 | 1024 | 33 | 38 | 0 | 0 | 71 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 2048 | 128 | 5 | 64 | 2 | 0 | 71 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 9728 | 352 | 2 | 38 | 1 | 1 | 42 |

### Comparison and independent workbook grading

The first 25 Mac routes solved both workbook cases zero times. Eight solved one and 17 solved neither. A second parser compared the whole decoded JSON object to the [frozen scenario](NUTS-ACORN-WORKBOOK-STOCK-V1.json), rejecting duplicate properties and boolean quantities. It agreed with the app on all 49 responses that reached answer grading. One case stopped early for repetition. Provider identity only checks operational response criteria. Pending cells had no final outcome at this snapshot.

| Host | Ollama model | C# loop bound | Identity | Settings | Incoming | Outgoing |
| --- | --- | --- | --- | --- | --- | --- |
| Mac | `codegemma:2b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer | Invalid format | Invalid format |
| Mac | `codegemma:7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `codeqwen:7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | Correct | Operational pass | WrongAnswer | RepetitionStopped | Invalid format |
| Mac | `deepseek-r1:1.5b` | Correct | Operational pass | WrongAnswer | Invalid format | Wrong content |
| Mac | `deepseek-r1:14b` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `deepseek-r1:8b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `functiongemma:270m` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `gemma2:27b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `gemma2:2b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `gemma2:9b` | Correct | Operational pass | WrongAnswer | Exact | Invalid format |
| Mac | `gemma3:12b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `gemma3:1b` | WrongAnswer | Operational pass | WrongAnswer | Wrong content | Wrong content |
| Mac | `gemma3:270m` | WrongAnswer | Operational pass | WrongAnswer | Wrong content | Wrong content |
| Mac | `gemma3:27b` | Correct | Operational pass | Correct | Exact | Wrong content |
| Mac | `gemma3:4b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| Mac | `gemma3n:e2b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `gemma3n:e4b` | Correct | Operational pass | Correct | Invalid format | Wrong content |
| Mac | `gemma4:12b` | Correct | Operational pass | TimedOut | Invalid format | Exact |
| Mac | `gemma4:26b` | Correct | Operational pass | Correct | Invalid format | Exact |
| Mac | `gemma4:31b` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `gemma4:e2b-it-q4_K_M` | Correct | Pending | Pending | Wrong content | Exact |
| Mac | `gemma4:e4b` | Pending | Pending | Pending | Wrong content | Exact |
| Mac | `gemma:2b` | Pending | Pending | Pending | Wrong content | Wrong content |
| Mac | `gemma:7b` | Pending | Pending | Pending | Wrong content | Wrong content |

Both `codegemma:7b` and `codeqwen:7b` passed the three short checks and failed both workbook proposals. ACORN should use evidence for the specific task and role. A successful provider check alone cannot establish workbook competence. These development cases cannot qualify a learned policy. That comparison still needs separate data, matched routes and budgets, and independently verified delivered work.

## Native assessment recovery

The separate SSD test process and the two local package builds ended while the installed pair continued running. The cause was undetermined. Both builds restarted from the same checkouts. The test process reopened the same profile with two missing transient static asset directories mapped to equivalent cached output after comparing the asset manifests. This workaround affects the diagnostic profile only.

* Original assessment `ca785bc8-0003-46db-aaad-9b7d801193ab` recorded the incoming dispatch `286c22e0-83c0-414a-b6f9-21706a1185e0` without an evaluation. The UI showed Interrupted. **Run remaining undispatched cases** sent the outgoing case as `bafdbf96-e6cb-4e00-ab69-f01ae6377f04`. The interrupted dispatch remains unscored.
* The Chat UI started a separate incoming-only recovery `659f78a8-7b9e-48eb-97b6-ecf1a8a3392a` with dispatch `9345abd0-1c27-40e4-9ae9-72c0fb67235c`. Both manifests agree on all 160 eligible routes and revisions, the 11 exclusions, the incoming test, team, reviewer, 4,096 context tokens, 256 output tokens and 180-second timeout. The order of subject routes changed. Preserve these runs separately and do not infer a learning gain from the recovery.
* The reviewer picker displayed the same Qwen 2.5 Coder 1.5B label for both hosts. Selecting the Mac alone before adding the RTX back allowed an unambiguous selection, confirmed in the manifest. Displaying the host alongside each reviewer would remove this ambiguity.

The [native fix release workflow](https://github.com/Michi0403/LocalGPT/actions/runs/48910171834) passed Linux, Windows and unsigned Apple silicon packaging. The signed SSD installer checks and live owner-paired deliveries are separate acceptance steps.

## Effective Council budgets and live provider failures

The 4,096 context and 256 output settings in the native manifest are requested ceilings. Both completed small-roster receipts recorded **2,662 context and 256 output** on each of their four actual turns. Through 01:50 UTC the two active assessments also logged 2,662 context on all 118 request assemblies, including recovery work. In the native path `MultiModelCouncilRequest` defaults to 30% load. The hardware planner interpolates from the route minimum toward its maximum. With 2,048 and 4,096 the result rounds to 2,662. This is a material difference from simply reading the maximum in the editor.

Compare actual per-turn budgets, model revisions and task identities before attributing an outcome to routing. Show the effective limits next to the requested maximum in the assessment UI. Preserve host resource limits. A transport estimate above the allotted context is a warning. Without a provider response or receipt it cannot identify why a model failed.

At 01:50 UTC, 12 provider failures in the recovered process came from three RTX routes. Both archived `codex-nuts-gguf-base:all57` and `codex-nuts-gguf-lora:all57` returned HTTP 500 with `unordered_map::at: key not found` four times each. The four failures for `llama3.2-vision:11b` reported unknown model architecture `mllama`. This reproduces the earlier provider failures through native orchestration. The working export pair in the dedicated comparison has different identities. There were also 22 member warnings about no visible answer. These are counts of attempts across concurrent cases, including recovery. Neither all-host case had a final evaluation yet.

## Apple silicon installer payload comparison

The second LocalGPT package used [checkout fa656806](https://github.com/Michi0403/LocalGPT/commit/fa6568064aaaf46e2373ce3e7ccdd54e01314065) with the native roster fix. The arm64 app in the installer passed deep, strict code-signature verification. The version was 8.4.1 and its source stamp matched `58f439387358bcacfa1465ef063c21d37b476a06839f7a25cb77435bfefe0285`. The app contained the Hyperlight runtime manifest. The SHA-256 of LocalGPT.dll was `3a607bf06bffd874fb324e0f2831e3d321b4b6aa6e68fcd9f77f4576d0d753aa`. This payload check preceded ticket stapling.

The equivalent check on the [workbook status build of PublisherStudio 5.3.1](https://github.com/Michi0403/BlazorPublisher/blob/0e1016ccebe5b120159ffad69b8dfe9296efee6f/maintenance/validation/VALIDATION-20261212-ARM64-WHISPER-RENEWAL.md) passed after notarization. Both installers had arm64 launchers. Every regular app file in the corresponding portable tar archive matched by relative path, length and SHA-256. LocalGPT matched 4,225 files and PublisherStudio matched 2,128. Neither installer added regular app files. The temporary extractions were removed.

## Final signed 8.4.1 Apple silicon artifacts

The release script finished under `artifacts/.renewal-rc/final-release/8.4.1` on December 12. This is the build from `fa656806` with the native roster fix. The earlier 8.4.1 package near the top of this report predates that fix.

| Artifact | Accepted Apple submission | Final SHA-256 |
| --- | --- | --- |
| LocalGPT-8.4.1-osx-arm64-full.dmg | `c6c8a828-18c7-4217-9190-f243f4920b2e` | `c33b04680c24e764ed3651abd10e0b51137f4eb79a82015f373aad8d855527e3` |
| LocalGPT-8.4.1-osx-arm64-full.pkg | `b8cb75c9-8683-4d5a-8671-61d441ffed86` | `c63ec50e68050e55d3b97e8cb3242b9f83e6338a16d2eb2062463b6f7679be40` |

An independent check of the final directory matched all 16 SHA-256 entries. Both stapled tickets validated and the disk image passed strict signature verification. Gatekeeper accepted the installer as Notarized Developer ID. The installer service reported a trusted signing timestamp and notarization.

The Hyperlight 0.19.1 Apple silicon NuGet, portable ZIP and signed app each matched their own runtime manifest for the CLI and all eight guest images. The images cover Python, .NET JIT, PowerShell, Node, QuickJS, PHP, Java and Bash. The CLI digest changed during signing and the signed app recorded the corresponding digest. All eight guest images matched across the three distributions. This verifies package integrity. It leaves guest execution as a separate test.

The shared NuGet identity discrepancy persists in the final releases. The two ReleasePackaging 1.1.3 source commits have identical project trees (`8e833f35`), but differ in repository-wide build properties, targets and SDK configuration. The two WireProtocolVersion 2.1.1 project trees are also identical (`cbcd173e`). Their packaged assemblies still differ. Preserve the individual release manifests, and select one verified immutable build per package identity before publishing to a shared feed.

## First direct workbook pairs and host pressure

At 02:24 UTC the [direct route tables](VALIDATION-20261212-NUTS-DIRECT-RESULTS.md) showed 15 exact proposals in 78 scored cases. The first 39 Mac routes produced four exact incoming and 11 exact outgoing proposals. Only `ornith-1.5:35b` and `ornith-1.5:9b` passed both. Each of the four saved responses completed in one attempt. A separate check parsed them, compared their entire typed objects to the frozen answers and recalculated the quantities independently. Incoming had 11 and 14, giving 25. Outgoing had 11 and 10, giving 21. All four specified the SUM range B2:B3. The totals are calculated expectations. No native workbook was opened from these direct responses.

At the same snapshot both native cases still lacked final receipts. The 201 logged request assemblies all used 2,662 context tokens. Alongside the 12 earlier RTX provider failures, one Mac `gemma4:e4b` attempt reported HTTP 500 because the MLX Metal command buffer ran out of memory. A later host sample showed roughly 8 GiB of swap in use on this 32 GiB Mac. Memory pressure subsequently returned to normal with the original apps and test process still running. This observation establishes an allocation failure, without identifying which concurrent workload triggered it. Compare smaller and larger candidates at matched effective budgets and track peak memory alongside task outcomes.

The two Ornith results are development data. They establish candidates for a held-out comparison only. The owner-profile pinned Whisper installation and the one corrected RTX workbook send still awaited approval. There is no fresh signed receipt, verified reopen or promotion of a learned routing policy from this checkpoint.

## Workbook failure analysis across 64 Mac routes

The 03:23 UTC [snapshot](VALIDATION-20261212-NUTS-DIRECT-RESULTS.md) covers 128 direct proposals. Four routes solved both movements. The newly verified `qwen2.5-coder:14b` and `qwen3-coder:30b` joined both Ornith 1.5 routes. Each new pair took one attempt per case and independently matched the frozen sheet names, rows, numeric quantities and typed SUM range. Across all 64 routes, 6 incoming and 14 outgoing cases passed. The two prompts differ in wording as well as movement direction, so the difference cannot be attributed to movement direction alone.

The audit found 20 exact answers, 42 responses without one usable JSON object, one repetition stop and 65 wrong objects. The table assigns each wrong object to the first failing row check. Other mistakes, including incorrect sheet names, can coexist.

| First row check that failed | Objects | Detail |
| --- | ---: | --- |
| Required four-row shape | 40 | 17 lacked the rows property, 15 had fewer rows and 8 had extra rows. |
| Aster and Poppy rows | 16 | All had quantity errors. Aster was wrong in 4 and Poppy in 14, with 2 wrong on both. |
| Total row | 9 | Eight matched everything except the last row. Four of those eight used SUM formula text directly or inside the sum field. |

For the next held-out ACORN comparison, measure schema validity, arithmetic, formula representation and signed receiver acceptance separately. A targeted retry can explain which structural check failed without disclosing the expected quantities. Keep its extra provider call in the budget. The above results give a baseline for testing that intervention. They do not establish learned improvement.

At that checkpoint, the two still-running native assessments had 279 logged request assemblies including recovery, all at 2,662 context tokens. Neither case had a final receipt. Both owner actions were still pending.

## Native proposal evaluation completed on both hosts

The [native per-route audit](VALIDATION-20261212-NUTS-NATIVE-RESULTS.md) reconciled both completed transcripts and all 257 answer digests. The 320 route cases yielded 6 correct, 108 incorrect, 143 invalid and 63 unmeasured outcomes. All six correct proposals were for outgoing stock. Neither coordinator returned a qualifying result. The original interrupted incoming dispatch remains unscored. No learned improvement or delivery is credited.

The [direct snapshot](VALIDATION-20261212-NUTS-DIRECT-RESULTS.md) at 04:31 UTC reached 160 of 320 workbook cases and 168 of 297 Mac comparison cases. Five Mac routes solved both workbook cases, including `qwen3.8:27b`. Native and direct results use different effective budgets.

The full NUTS run finished all 355 cases for Mac `deepscaler:1.5b-preview-q4_K_M`. It recorded 22 correct, 307 wrong, 12 repetition stops, one timeout and 13 HTTP failures. All 13 failures occurred in tasks 59–71 of the 25,088 context and 800 output profile. The installed launcher log showed 13 consecutive Ollama HTTP 500 compute errors for that model. The first request began at 03:42:19.536 UTC and the last completed within the same second. The next 32,768 context and 1,024 output profile had no HTTP failures. The evidence does not establish a memory failure for this incident. Keep this burst separate from the earlier explicit Metal memory error. For future sweeps, test a bounded per-host backoff on consecutive server errors, preserving the original failures and recording any retries separately.

## Complete direct workbook screen on both hosts

The installed UI run `8fd6323b-fdeb-48b8-961e-d1cd8747578f` completed at 05:44:23 UTC on December 12. The terminal report SHA-256 is `7af85ae079ce9678c29029b58f4e85fa26ec3e3b620fbffa62c5f9f4371c81f8`. All 320 linked task files matched the report's route, task, attempt count, completion and verdict fields. The [per-route table](VALIDATION-20261212-NUTS-DIRECT-RESULTS.md) includes the same 11 Mac exclusions as the [native assessment](VALIDATION-20261212-NUTS-NATIVE-RESULTS.md). A separate strict parser checked both typed rows and the SUM descriptor against the frozen scenario. It independently recomputed 11 and 14 for incoming stock, 11 and 10 for outgoing stock. All 43 exact responses succeeded on the first attempt. Five other cases retried after repetition, for 325 attempts overall.

| Host | Routes | Incoming exact | Outgoing exact | Both | One | Neither |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| M1 Max | 99 | 9 | 23 | 6 | 20 | 73 |
| RTX 3060 | 61 | 2 | 9 | 1 | 9 | 51 |
| Total | 160 | 11 | 32 | 7 | 29 | 124 |

The 320 cases produced 43 exact proposals, 121 wrong objects, 147 invalid responses, 7 HTTP failures and 2 final repetition stops. Of the 121 wrong objects, 73 first failed the four-row layout, 32 had incorrect detail rows and 16 had correct detail rows but an incorrect total row. The RTX failures covered both cases for the two archived all57 tags and `llama3.2-vision:11b`. The remaining HTTP failure was the Mac `qwq:32b` outgoing case. The installed log recorded an Ollama HTTP 500 compute error for that model.

### Routes that solved both cases

| Host | Ollama model | Combined elapsed milliseconds |
| --- | --- | ---: |
| RTX 3060 | `qwen3-coder:30b` | 29,515 |
| M1 Max | `translategemma:27b` | 100,332 |
| M1 Max | `qwen3-coder:30b` | 120,054 |
| M1 Max | `qwen2.5-coder:14b` | 124,684 |
| M1 Max | `ornith-1.5:35b` | 176,419 |
| M1 Max | `qwen3.8:27b` | 226,159 |
| M1 Max | `ornith-1.5:9b` | 234,675 |

The direct report selected RTX `qwen3-coder:30b` for the formula specialist role. Its two cases were the fastest of the seven qualifying pairs in this run. Other jobs overlapped and the host rosters differed. These timings describe the observed calls and do not establish relative hardware speed.

The direct report's 160 model digests matched their native manifest entries. There were 131 distinct digests. Of 29 tags with the same digest on both hosts, 26 had matching exact-answer outcomes in both directions. The three differences were outgoing only. The RTX passed `qwen3-vl:4b` and `qwen3:4b` where the Mac failed, and the Mac passed `qwen3-vl:8b` where the RTX failed. This was a development run. The separate before-and-after revision verification for held-out runs was inactive.

### Independent review and orchestration limits

LocalGPT produced 36 profile recommendations for routes with at least one successful case. Each requested two Mac reviews, both linked to the correct task files. **Zero of 72 reviews validated.** CodeGemma 2B returned 36 invalid reviews. CodeGemma 7B returned 35 invalid reviews and one timeout. The configured minimums of 2,048 context and 128 output fit within the requested 4,096 and 256. The review parser rejects invalid JSON, duplicate or unknown fields, invalid scores or token limits and missing or oversized explanations. The report preserved a combined validation error, so the exact reason for each rejection is unknown.

All 36 recommendations showed the independent review requirement as met because the configured minimum review count was zero. Keep that eligibility flag separate from actual independent verification. Record the rejection category without logging review contents. Require successful reviewer qualification and held-out delivery evidence before crediting a routing gain.

Across matched route and movement identities, 5 proposals were exact in both paths, 38 only in direct execution and 1 only in the native specialist step (RTX `qwen3.5:9b`, outgoing). The remaining 276 include failed and unmeasured steps. Direct profiles specified 4,096 context and 256 output. All native turns used 2,662 and 256. The direct and native prompts, retry opportunities and role instructions also differ. Neither coordinator produced a correct workbook, and no signed delivery follows from this comparison.

## Completed Mac comparison and matched RTX routes

The installed Mac comparison `f54e5f53-89e8-40ee-a477-038bd5d4ca8d` finished on December 12 at 06:21:40 UTC. Its report SHA-256 is `c39aa9655e132ef6f8fb417d37ecab7ee7e41eeb423cdb87a1a1736b10456baa`. All 297 files matched the terminal report. The [per-route table](VALIDATION-20261212-NUTS-DIRECT-RESULTS.md) also includes the 183 cases from the earlier RTX comparison `1919ddb8-1b90-4a00-88b8-cedb389c7a2a`. Each of the 480 cases had one attempt. The two comparisons used the same three task prompts and the same requested 4,096 context and 256 output token limits.

| Host | Routes | Correct loop | Operational identity response | Correct settings | All three passed |
| --- | ---: | ---: | ---: | ---: | ---: |
| M1 Max | 99 | 73 | 91 | 60 | 53 |
| RTX 3060 | 61 | 43 | 55 | 30 | 25 |

A separate parser checked the final C# loop header against the fixed exercise and the settings object against the required positive integers, output limit and explanation. The parser agreed with all 310 recorded answer verdicts across both hosts. This check assessed loop semantics without compiling arbitrary responses. Identity success measures response criteria only. The Mac recorded 61 wrong answers, six identity responses below criteria, four timeouts and two empty answers. Both empty answers came from `qwen3-vl:8b`.

### Same model digest on both hosts

The stored digests matched the native roster for all 160 routes. Of the 131 distinct digests, 29 appeared on both hosts with the same model tag. Twenty-two of those 29 pairs returned the same three verdicts, including ten pairs passing all three. The table counts only the 29 shared digests. The runs happened at different times under different loads, so differences cannot be attributed to hardware alone.

| Check | Both passed | Mac alone | RTX alone | Neither passed |
| --- | ---: | ---: | ---: | ---: |
| Loop bound | 16 | 1 | 3 | 9 |
| Identity response | 26 | 0 | 1 | 2 |
| Settings | 14 | 1 | 2 | 12 |
| All three | 10 | 2 | 3 | 14 |

### Implications for ACORN selection

Of the 78 routes that passed all three short checks, 7 solved both direct workbook tasks, 25 solved one and 46 solved neither. All seven routes that solved both workbook tasks passed the three short checks. These are development results on the same roster. A short-check pass alone offers little assurance that a route will deliver a correct workbook.

The Mac comparison made 185 reviewer calls linked to the correct task files for 93 proposed profiles. CodeGemma 2B returned 93 invalid reviews. CodeGemma 7B returned 89 invalid reviews and timed out three times. The earlier RTX comparison had 54 invalid reviews. Across both comparisons and the separate direct workbook run, 307 reviews failed validation and 4 timed out. No valid review was recorded in 311 calls. The profile settings required zero valid reviews, explaining why the UI could still show the requirement as met. Report the valid review count separately and test reviewer qualification before relying on peer feedback. These runs establish no independent approval of a learned route.

## DeepSeek R1 8B output budget in full NUTS

At 09:32 UTC on December 12, the Mac `deepseek-r1:8b` route had finished the 2,048 context and 128 output profile. Four of 71 cases were correct. All other 67 completed a provider response but failed the format check. Each had one attempt.

The installed benchmark passes the requested visible output limit to the Ollama client. For explicit thinking the configured policy adds a 2,048-token reserve, giving a combined generation limit of 2,176 here. The direct benchmark leaves context fitting disabled. The local launcher log recorded 71 estimated context overruns for this model at 2,048 context. Of the 71 observed output counts, 67 reached exactly 2,176. In recorded order these 67 coincide with the 67 invalid formats. The usage lines identify the model and context, without individual task IDs, so the association is based on order. The 14B model also logged 71 estimated overruns at this setting, yet none of its 71 observed counts reached 2,176. An estimate alone does not identify a failed response.

On the first 16 identical 8B tasks at both budgets, the 2,048 / 128 profile yielded 4 valid objects, all correct. The 9,728 / 352 profile yielded 16 valid objects, 15 correct. The larger profile was still running. Both limits changed and the cases were run in the same order. This is a diagnostic comparison, with no evidence of a learned routing gain.

For a controlled follow-up, hold the model revision, context, task set and visible output constant while varying the thinking reserve. Record the provider finish reason and observed token counts with the task identity. Preserve the original invalid responses as failures and keep provider completion separate from a valid answer.
