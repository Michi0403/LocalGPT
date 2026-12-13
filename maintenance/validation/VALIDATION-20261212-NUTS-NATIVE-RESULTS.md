# Native Council workbook results on Apple silicon and RTX 3060

**Both final Council proposals failed the workbook check.** The two completed case transcripts cover 160 routes each. Six specialists returned the exact outgoing proposal. The final coordinator did not preserve any of those correct proposals. No specialist returned the exact incoming proposal. Neither case demonstrated a delivered workbook or a benefit from learned routing.

## Cases and provenance

The [frozen development scenario](NUTS-ACORN-WORKBOOK-STOCK-V1.json) tests a supplier receipt and a customer shipment. The LocalGPT Chat UI used the supplied Spreadsheet Team. The original incoming dispatch has no evaluation and remains interrupted. It contributes no extra model results. The outgoing case resumed through **Run remaining undispatched cases**. The incoming case ran separately with the same case content, team, 160 route revisions and 11 exclusions in a different route order.

| Movement | Assessment | Evaluated dispatch | Completion UTC on December 12 |
| --- | --- | --- | --- |
| Incoming recovery | `659f78a8-7b9e-48eb-97b6-ecf1a8a3392a` | `9345abd0-1c27-40e4-9ae9-72c0fb67235c` | 04:31:19 |
| Outgoing | `ca785bc8-0003-46db-aaad-9b7d801193ab` | `bafdbf96-e6cb-4e00-ab69-f01ae6377f04` | 04:19:58 |

The audit matched each subject to its own primary formula specialist step. It checked the case, roster, team, route, turn order, failure state, effective token limits and recorded answer digest against the saved transcript. All 257 available specialist answers matched their SHA-256 values. A second parser decoded visible answers once as indicated by the transcript, removed a single optional JSON fence, rejected duplicate keys and compared the full object, row order, quantities and formula to the frozen answer. All verdicts agreed. No independent model reviews were recorded. The assessment required zero such reviews, so the review-count flag alone cannot establish independent approval.

## Results

| Movement and host | Eligible | Correct | Incorrect object | Invalid format | Unmeasured |
| --- | ---: | ---: | ---: | ---: | ---: |
| Incoming Mac | 99 | 0 | 36 | 44 | 19 |
| Incoming RTX | 61 | 0 | 18 | 30 | 13 |
| Outgoing Mac | 99 | 3 | 35 | 43 | 18 |
| Outgoing RTX | 61 | 3 | 19 | 26 | 13 |
| Total route cases | 320 | 6 | 108 | 143 | 63 |

The incoming coordinator ran on Mac `codegemma:7b` and the outgoing coordinator on Mac `qwen2.5-coder:1.5b`. Both coordinators preserved the sheet title but returned three objects instead of four arrays. Neither returned the required SUM descriptor. The incoming counts were 11 and 0 instead of 11 and 14. The outgoing counts were 14 and 12 instead of 11 and 10. Totals of 25 and 21 remain expected values, with no verified recipient calculation in this test.

The 63 unmeasured outcomes include 35 without a substantive final answer after bounded recovery, 8 startup timeouts, 6 empty answers and 14 without an eligible primary turn. Each of the last 14 had a separately labelled recovery role. A substitute's response cannot count as the original subject's answer. Recovery generated 71 specialist turns across the two cases. Eleven failed and the other 60 did not yield a valid proposal object. The three RTX routes with no primary turn in either case were the archived all57 base and LoRA and llama3.2-vision:11b. See the [provider diagnostics](VALIDATION-20261212-ARM64-RENEWAL.md).

The incoming transcript recorded 194 provider turns with 34 failures. Outgoing recorded 191 with 28 failures. All 385 turns used 30% load, 2,662 context tokens and 256 output tokens, despite the requested 4,096 context ceiling. Failures here include preparation and recovery. Counting them as additional independent subjects would distort coverage.

## Implications for ACORN and NUTS

In the [direct run](VALIDATION-20261212-NUTS-DIRECT-RESULTS.md) at 04:31 UTC, five of the first 80 Mac routes solved both movements. The native run returned no incoming success. Direct proposals and Council turns differ in prompts, effective context, recovery work and order. The results cannot measure the causal effect of ACORN or ZERG.

Test a deterministic workbook check before accepting a coordinator rewrite. Validate the sheet, row layout, item arithmetic and typed formula independently. Retain the best verified specialist proposal if a rewrite breaks a verified constraint. If none qualify, surface the failed checks for bounded correction. Keep delivery subject to owner approval. For qualification, freeze new held-out cases and compare ordinary, fixed-guidance and learned routing with matched effective limits, revisions and total provider budgets. Record actual recipient readback, save, reopen and replay separately.

## Per-route evidence

Incorrect means a JSON object failed the complete worksheet comparison. Invalid format means no single usable proposal object. The remaining failure labels are unmeasured. The Mac and RTX rows remain separate even for identical model tags.

| Host | Ollama model | Incoming recovery | Outgoing |
| --- | --- | --- | --- |
| Mac | `codegemma:2b` | No answer | Invalid format |
| Mac | `codegemma:7b` | Invalid format | Invalid format |
| Mac | `codeqwen:7b` | Incorrect | Incorrect |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | No substantive answer | No substantive answer |
| Mac | `deepseek-r1:1.5b` | No substantive answer | No substantive answer |
| Mac | `deepseek-r1:14b` | Startup timeout | No substantive answer |
| Mac | `deepseek-r1:8b` | Startup timeout | No substantive answer |
| Mac | `functiongemma:270m` | Invalid format | Invalid format |
| Mac | `gemma2:27b` | No primary turn | Startup timeout |
| Mac | `gemma2:2b` | Invalid format | Incorrect |
| Mac | `gemma2:9b` | Incorrect | Incorrect |
| Mac | `gemma3:12b` | Incorrect | Incorrect |
| Mac | `gemma3:1b` | Incorrect | Incorrect |
| Mac | `gemma3:270m` | Invalid format | Invalid format |
| Mac | `gemma3:27b` | Incorrect | Invalid format |
| Mac | `gemma3:4b` | Invalid format | Invalid format |
| Mac | `gemma3n:e2b` | Incorrect | Incorrect |
| Mac | `gemma3n:e4b` | Incorrect | Incorrect |
| Mac | `gemma4:12b` | Incorrect | Incorrect |
| Mac | `gemma4:26b` | Incorrect | Correct |
| Mac | `gemma4:31b` | Incorrect | Correct |
| Mac | `gemma4:e2b-it-q4_K_M` | Incorrect | Incorrect |
| Mac | `gemma4:e4b` | Incorrect | No primary turn |
| Mac | `gemma:2b` | Invalid format | Invalid format |
| Mac | `gemma:7b` | Invalid format | Invalid format |
| Mac | `gpt-oss:20b` | Invalid format | Correct |
| Mac | `granite4.2:8b` | Incorrect | Invalid format |
| Mac | `inkling-2-mini:latest` | No answer | No answer |
| Mac | `lfm3:1.7b` | Invalid format | Invalid format |
| Mac | `llama-guard3:1b` | Invalid format | Invalid format |
| Mac | `llama3.1:8b` | Invalid format | Invalid format |
| Mac | `llama3.2:1b` | Incorrect | Incorrect |
| Mac | `llama3.2:3b` | Invalid format | Invalid format |
| Mac | `medgemma1.5:4b` | Invalid format | Invalid format |
| Mac | `medgemma:27b` | Invalid format | Invalid format |
| Mac | `medgemma:4b` | Incorrect | Incorrect |
| Mac | `mistral:7b` | Invalid format | No answer |
| Mac | `ornith-1.5:35b` | Invalid format | Invalid format |
| Mac | `ornith-1.5:9b` | Invalid format | Incorrect |
| Mac | `ornith:35b` | Invalid format | Invalid format |
| Mac | `ornith:9b` | Incorrect | Incorrect |
| Mac | `phi3:3.8b` | Incorrect | Incorrect |
| Mac | `phi4-mini:3.8b` | Incorrect | Incorrect |
| Mac | `qwen2-math:1.5b` | Invalid format | Invalid format |
| Mac | `qwen2-math:7b` | Invalid format | Invalid format |
| Mac | `qwen2.5-coder:0.5b` | Incorrect | Incorrect |
| Mac | `qwen2.5-coder:1.5b` | Invalid format | Incorrect |
| Mac | `qwen2.5-coder:14b` | Incorrect | Incorrect |
| Mac | `qwen2.5-coder:32b` | No primary turn | Invalid format |
| Mac | `qwen2.5-coder:3b` | Invalid format | Invalid format |
| Mac | `qwen2.5-coder:7b` | Invalid format | Incorrect |
| Mac | `qwen2.5:0.5b` | Incorrect | Incorrect |
| Mac | `qwen2.5:1.5b` | Incorrect | Incorrect |
| Mac | `qwen2.5:14b` | Invalid format | Invalid format |
| Mac | `qwen2.5:32b` | Invalid format | Invalid format |
| Mac | `qwen2.5:3b` | Invalid format | Incorrect |
| Mac | `qwen2.5:7b` | Invalid format | Incorrect |
| Mac | `qwen2.5vl:32b` | No primary turn | Invalid format |
| Mac | `qwen2.5vl:3b` | Invalid format | Invalid format |
| Mac | `qwen2.5vl:7b` | Incorrect | Incorrect |
| Mac | `qwen2:0.5b` | Invalid format | Invalid format |
| Mac | `qwen2:1.5b` | Incorrect | Invalid format |
| Mac | `qwen2:7b` | Incorrect | Incorrect |
| Mac | `qwen3-coder:30b` | Invalid format | Invalid format |
| Mac | `qwen3-vl:2b` | No substantive answer | No substantive answer |
| Mac | `qwen3-vl:30b` | No substantive answer | No substantive answer |
| Mac | `qwen3-vl:32b` | No substantive answer | No substantive answer |
| Mac | `qwen3-vl:4b` | No substantive answer | No substantive answer |
| Mac | `qwen3-vl:8b` | No substantive answer | No substantive answer |
| Mac | `qwen3.5:0.8b` | Invalid format | Invalid format |
| Mac | `qwen3.5:27b` | Incorrect | No primary turn |
| Mac | `qwen3.5:2b` | Invalid format | Incorrect |
| Mac | `qwen3.5:35b` | Incorrect | Incorrect |
| Mac | `qwen3.5:4b` | Incorrect | Incorrect |
| Mac | `qwen3.5:9b` | Incorrect | Invalid format |
| Mac | `qwen3.6:27b` | Startup timeout | Invalid format |
| Mac | `qwen3.6:35b` | Startup timeout | Incorrect |
| Mac | `qwen3.8:27b` | No primary turn | Invalid format |
| Mac | `qwen3:0.6b` | Invalid format | Incorrect |
| Mac | `qwen3:1.7b` | Incorrect | Incorrect |
| Mac | `qwen3:14b` | Incorrect | Incorrect |
| Mac | `qwen3:30b` | Invalid format | No primary turn |
| Mac | `qwen3:32b` | Incorrect | Startup timeout |
| Mac | `qwen3:4b` | Invalid format | Invalid format |
| Mac | `qwen3:8b` | Incorrect | Incorrect |
| Mac | `qwen:0.5b` | Invalid format | Invalid format |
| Mac | `qwen:1.8b` | Invalid format | Invalid format |
| Mac | `qwen:14b` | Startup timeout | Invalid format |
| Mac | `qwen:32b` | Invalid format | Invalid format |
| Mac | `qwen:4b` | Invalid format | Invalid format |
| Mac | `qwen:7b` | Invalid format | Invalid format |
| Mac | `qwq:32b` | No primary turn | No substantive answer |
| Mac | `shieldgemma:27b` | Invalid format | Invalid format |
| Mac | `shieldgemma:2b` | Invalid format | Invalid format |
| Mac | `shieldgemma:9b` | Invalid format | Invalid format |
| Mac | `tinyllama:1.1b` | Invalid format | Invalid format |
| Mac | `translategemma:12b` | Incorrect | Incorrect |
| Mac | `translategemma:27b` | Incorrect | Startup timeout |
| Mac | `translategemma:4b` | Incorrect | Incorrect |
| RTX | `codegemma:2b` | No answer | No answer |
| RTX | `codegemma:7b` | Invalid format | Invalid format |
| RTX | `codex-nuts-gguf-base:all57` | No primary turn | No primary turn |
| RTX | `codex-nuts-gguf-lora:all57` | No primary turn | No primary turn |
| RTX | `codex-nuts-rtx-20261210:base` | Invalid format | Invalid format |
| RTX | `codex-nuts-rtx-20261210:lora` | Invalid format | Invalid format |
| RTX | `deepscaler:1.5b` | No substantive answer | No substantive answer |
| RTX | `deepseek-coder-v2:16b` | Invalid format | Incorrect |
| RTX | `deepseek-coder:6.7b` | Invalid format | Invalid format |
| RTX | `deepseek-ocr:3b` | Invalid format | Invalid format |
| RTX | `deepseek-r1:1.5b` | No substantive answer | No substantive answer |
| RTX | `deepseek-r1:14b` | No substantive answer | Invalid format |
| RTX | `deepseek-r1:7b` | Invalid format | No substantive answer |
| RTX | `deepseek-r1:8b` | No substantive answer | No substantive answer |
| RTX | `deepseek-v2:16b` | Invalid format | Invalid format |
| RTX | `dolphin3:8b` | Incorrect | Invalid format |
| RTX | `gemma3:12b` | Incorrect | Incorrect |
| RTX | `gemma3:1b` | Incorrect | Incorrect |
| RTX | `gemma3:270m` | Invalid format | Invalid format |
| RTX | `gemma3:27b` | Incorrect | Invalid format |
| RTX | `gemma3:4b` | Invalid format | Invalid format |
| RTX | `gemma4:12b` | Incorrect | Incorrect |
| RTX | `gemma4:26b` | Incorrect | Correct |
| RTX | `gemma4:e2b` | Incorrect | Incorrect |
| RTX | `gemma4:e4b` | Incorrect | Incorrect |
| RTX | `gpt-oss:20b` | Incorrect | Correct |
| RTX | `lfm3:1.7b` | Invalid format | Invalid format |
| RTX | `llama-guard3:1b` | Invalid format | Invalid format |
| RTX | `llama-guard3:8b` | Invalid format | Invalid format |
| RTX | `llama2-uncensored:7b` | Invalid format | Invalid format |
| RTX | `llama2:13b` | Invalid format | Invalid format |
| RTX | `llama2:7b` | Invalid format | Invalid format |
| RTX | `llama3.1:8b` | Invalid format | Invalid format |
| RTX | `llama3.2-vision:11b` | No primary turn | No primary turn |
| RTX | `llama3.2:1b` | Invalid format | Incorrect |
| RTX | `llama3.2:3b` | Invalid format | Invalid format |
| RTX | `llama3:8b` | Invalid format | Invalid format |
| RTX | `openthinker:7b` | No substantive answer | No substantive answer |
| RTX | `phi3:14b` | Incorrect | Incorrect |
| RTX | `phi3:3.8b` | Incorrect | Incorrect |
| RTX | `phi4-mini-reasoning:latest` | No substantive answer | No substantive answer |
| RTX | `qwen2.5-coder:0.5b` | Incorrect | Incorrect |
| RTX | `qwen2.5-coder:1.5b` | Invalid format | Incorrect |
| RTX | `qwen2.5-coder:3b` | Invalid format | Invalid format |
| RTX | `qwen2.5-coder:7b` | Invalid format | Incorrect |
| RTX | `qwen2.5:0.5b` | Incorrect | Incorrect |
| RTX | `qwen2.5:1.5b` | Incorrect | Incorrect |
| RTX | `qwen3-coder:30b` | Invalid format | Invalid format |
| RTX | `qwen3-vl:2b` | No substantive answer | No substantive answer |
| RTX | `qwen3-vl:4b` | No substantive answer | No substantive answer |
| RTX | `qwen3-vl:8b` | No substantive answer | No substantive answer |
| RTX | `qwen3.5:0.8b` | Invalid format | Invalid format |
| RTX | `qwen3.5:2b` | Invalid format | Incorrect |
| RTX | `qwen3.5:4b` | Invalid format | Invalid format |
| RTX | `qwen3.5:9b` | Incorrect | Correct |
| RTX | `qwen3:0.6b` | Invalid format | Incorrect |
| RTX | `qwen3:1.7b` | Incorrect | Incorrect |
| RTX | `qwen3:14b` | Incorrect | Incorrect |
| RTX | `qwen3:4b` | Invalid format | Invalid format |
| RTX | `qwen3:8b` | Incorrect | Incorrect |
| RTX | `tinyllama:1.1b` | Invalid format | Invalid format |

All 11 exclusions were on the Mac. The two manifests agree on `d1-omni:2b`, `d1:2b`, `embeddinggemma-2:270m`, `embeddinggemma-2:440m`, `embeddinggemma-2:570m`, `embeddinggemma-2:740m`, `embeddinggemma:300m`, `qwen3-embedding:0.6b`, `qwen3-embedding:4b`, `qwen3-embedding:8b`, `strands-decider:2b`.

## Evidence digests

| Case | Receipt SHA-256 | Transcript SHA-256 |
| --- | --- | --- |
| Incoming recovery | `3bd63076fe5de1c3c8f4665dc0c67dd564038f129d45303884e9665f41cf79cc` | `36b9bbbfa7376cfece6e0a5a1c2dd2fad475791929dee67ff34618384b2d50f7` |
| Outgoing | `3534b43c04dab150e0cb3236775bc6c1aa94d7b8b03bc807eb3e006d5d87920c` | `31f2b7b434c794ee3e8ca4e6bb227d1a2009245959be6e5288a8cafa858afcb3` |
