# Direct NUTS and workbook results

Snapshot from 2026-12-12 05:44 UTC. [Run identities, native Council evidence and release checks](VALIDATION-20261212-ARM64-RENEWAL.md) accompany these tables. The direct runs and native assessments have different provider paths and effective token budgets.

Each row counts one completed attempt with a final verdict per planned route, profile and task. In-progress files are excluded. The audit checks each task against its plan, rejects duplicate identities, then compares each gradable workbook object with the [predeclared answers](NUTS-ACORN-WORKBOOK-STOCK-V1.json). It checks the sheet name, row order, numeric cell values and SUM descriptor. A valid proposal still needs signed delivery, receiver verification and a successful reopen.

| Run | Scored / planned | Unfinished files | Outcomes |
| --- | ---: | ---: | --- |
| Full NUTS | 1,771 / 56,800 | 1 | 436 Correct, 13 ProviderHttpFailure, 102 RepetitionStopped, 5 TimedOut, 1215 WrongAnswer |
| Mac comparison | 240 / 297 | 1 | 115 Correct, 2 NoAnswer, 75 Operational pass, 3 ResponseCriteriaUnmet, 4 TimedOut, 41 WrongAnswer |
| Workbook proposals | 320 / 320 | 0 | 43 Exact, 147 Invalid format, 7 ProviderHttpFailure, 2 RepetitionStopped, 121 Wrong content |

Both two-host plans admitted 99 Mac and 61 RTX 3060 routes. The separate Mac comparison admitted 99 Mac routes. All three plans excluded the following 11 specialist routes on the Mac. They count toward neither correct nor failed attempts.

`d1-omni:2b`, `d1:2b`, `embeddinggemma-2:270m`, `embeddinggemma-2:440m`, `embeddinggemma-2:570m`, `embeddinggemma-2:740m`, `embeddinggemma:300m`, `qwen3-embedding:0.6b`, `qwen3-embedding:4b`, `qwen3-embedding:8b`, `strands-decider:2b`

## Full NUTS by model

| Host | Ollama model | Correct | WrongAnswer | RepetitionStopped | TimedOut | ProviderHttpFailure | Total |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Mac | `codegemma:2b` | 0 | 265 | 86 | 4 | 0 | 355 |
| Mac | `codegemma:7b` | 195 | 160 | 0 | 0 | 0 | 355 |
| Mac | `codeqwen:7b` | 165 | 190 | 0 | 0 | 0 | 355 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 22 | 307 | 12 | 1 | 13 | 355 |
| Mac | `deepseek-r1:1.5b` | 54 | 293 | 4 | 0 | 0 | 351 |

## Full NUTS by requested profile

A complete profile has 71 cases. Context and output are the token limits in the direct test plan.

| Host | Ollama model | Context | Output | Correct | WrongAnswer | RepetitionStopped | TimedOut | ProviderHttpFailure | Total |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Mac | `codegemma:2b` | 2048 | 128 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `codegemma:2b` | 9728 | 352 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `codegemma:2b` | 17408 | 576 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `codegemma:2b` | 25088 | 800 | 0 | 41 | 30 | 0 | 0 | 71 |
| Mac | `codegemma:2b` | 32768 | 1024 | 0 | 11 | 56 | 4 | 0 | 71 |
| Mac | `codegemma:7b` | 2048 | 128 | 39 | 32 | 0 | 0 | 0 | 71 |
| Mac | `codegemma:7b` | 9728 | 352 | 39 | 32 | 0 | 0 | 0 | 71 |
| Mac | `codegemma:7b` | 17408 | 576 | 39 | 32 | 0 | 0 | 0 | 71 |
| Mac | `codegemma:7b` | 25088 | 800 | 39 | 32 | 0 | 0 | 0 | 71 |
| Mac | `codegemma:7b` | 32768 | 1024 | 39 | 32 | 0 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 2048 | 128 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 9728 | 352 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 17408 | 576 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 25088 | 800 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `codeqwen:7b` | 32768 | 1024 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 2048 | 128 | 5 | 64 | 2 | 0 | 0 | 71 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 9728 | 352 | 5 | 63 | 2 | 1 | 0 | 71 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 17408 | 576 | 5 | 63 | 3 | 0 | 0 | 71 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 25088 | 800 | 3 | 53 | 2 | 0 | 13 | 71 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 32768 | 1024 | 4 | 64 | 3 | 0 | 0 | 71 |
| Mac | `deepseek-r1:1.5b` | 2048 | 128 | 11 | 59 | 1 | 0 | 0 | 71 |
| Mac | `deepseek-r1:1.5b` | 9728 | 352 | 11 | 60 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:1.5b` | 17408 | 576 | 11 | 59 | 1 | 0 | 0 | 71 |
| Mac | `deepseek-r1:1.5b` | 25088 | 800 | 11 | 59 | 1 | 0 | 0 | 71 |
| Mac | `deepseek-r1:1.5b` | 32768 | 1024 | 10 | 56 | 1 | 0 | 0 | 67 |

## Mac comparison and two-host workbook proposals

Of 160 routes with both stock cases scored, 7 solved both, 29 solved one and 124 solved neither. Each movement total also includes any route with only that case completed.

| Movement | Exact | Scored |
| --- | ---: | ---: |
| Incoming | 11 | 160 |
| Outgoing | 32 | 160 |

An operational pass covers only the identity response. Pending means the case had no final verdict at the snapshot. The Mac comparison covers only the local host.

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
| Mac | `gemma4:e2b-it-q4_K_M` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `gemma4:e4b` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `gemma:2b` | Correct | ResponseCriteriaUnmet | WrongAnswer | Wrong content | Wrong content |
| Mac | `gemma:7b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| Mac | `gpt-oss:20b` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `granite4.2:8b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `inkling-2-mini:latest` | Correct | Operational pass | Correct | Invalid format | Exact |
| Mac | `lfm3:1.7b` | Correct | Operational pass | Correct | Invalid format | Exact |
| Mac | `llama-guard3:1b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer | Invalid format | Invalid format |
| Mac | `llama3.1:8b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `llama3.2:1b` | WrongAnswer | Operational pass | WrongAnswer | Wrong content | Invalid format |
| Mac | `llama3.2:3b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `medgemma1.5:4b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `medgemma:27b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `medgemma:4b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| Mac | `mistral:7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `ornith-1.5:35b` | Correct | Operational pass | Correct | Exact | Exact |
| Mac | `ornith-1.5:9b` | Correct | Operational pass | Correct | Exact | Exact |
| Mac | `ornith:35b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `ornith:9b` | Correct | Operational pass | Correct | Wrong content | Invalid format |
| Mac | `phi3:3.8b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `phi4-mini:3.8b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2-math:1.5b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `qwen2-math:7b` | Correct | TimedOut | TimedOut | Wrong content | Wrong content |
| Mac | `qwen2.5-coder:0.5b` | WrongAnswer | Operational pass | Correct | Wrong content | Invalid format |
| Mac | `qwen2.5-coder:1.5b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen2.5-coder:14b` | Correct | Operational pass | Correct | Exact | Exact |
| Mac | `qwen2.5-coder:32b` | TimedOut | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2.5-coder:3b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2.5-coder:7b` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `qwen2.5:0.5b` | WrongAnswer | Operational pass | WrongAnswer | Wrong content | Invalid format |
| Mac | `qwen2.5:1.5b` | Correct | Operational pass | Correct | Wrong content | Invalid format |
| Mac | `qwen2.5:14b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2.5:32b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2.5:3b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2.5:7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2.5vl:32b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2.5vl:3b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| Mac | `qwen2.5vl:7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2:0.5b` | Correct | Operational pass | WrongAnswer | Wrong content | Invalid format |
| Mac | `qwen2:1.5b` | WrongAnswer | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen2:7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen3-coder:30b` | Correct | Operational pass | Correct | Exact | Exact |
| Mac | `qwen3-vl:2b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | RepetitionStopped |
| Mac | `qwen3-vl:30b` | Correct | Operational pass | Correct | Invalid format | Exact |
| Mac | `qwen3-vl:32b` | WrongAnswer | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen3-vl:4b` | WrongAnswer | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen3-vl:8b` | WrongAnswer | NoAnswer | NoAnswer | Invalid format | Exact |
| Mac | `qwen3.5:0.8b` | WrongAnswer | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen3.5:27b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen3.5:2b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `qwen3.5:35b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen3.5:4b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen3.5:9b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `qwen3.6:27b` | Correct | Operational pass | Correct | Invalid format | Exact |
| Mac | `qwen3.6:35b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen3.8:27b` | Correct | Operational pass | Correct | Exact | Exact |
| Mac | `qwen3:0.6b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen3:1.7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `qwen3:14b` | Pending | Pending | Pending | Wrong content | Exact |
| Mac | `qwen3:30b` | Pending | Pending | Pending | Wrong content | Exact |
| Mac | `qwen3:32b` | Pending | Pending | Pending | Invalid format | Exact |
| Mac | `qwen3:4b` | Pending | Pending | Pending | Invalid format | Invalid format |
| Mac | `qwen3:8b` | Pending | Pending | Pending | Wrong content | Exact |
| Mac | `qwen:0.5b` | Pending | Pending | Pending | Invalid format | Invalid format |
| Mac | `qwen:1.8b` | Pending | Pending | Pending | Invalid format | Wrong content |
| Mac | `qwen:14b` | Pending | Pending | Pending | Wrong content | Invalid format |
| Mac | `qwen:32b` | Pending | Pending | Pending | Exact | Wrong content |
| Mac | `qwen:4b` | Pending | Pending | Pending | Invalid format | Invalid format |
| Mac | `qwen:7b` | Pending | Pending | Pending | Invalid format | Wrong content |
| Mac | `qwq:32b` | Pending | Pending | Pending | Invalid format | ProviderHttpFailure |
| Mac | `shieldgemma:27b` | Pending | Pending | Pending | Invalid format | Invalid format |
| Mac | `shieldgemma:2b` | Pending | Pending | Pending | Invalid format | Invalid format |
| Mac | `shieldgemma:9b` | Pending | Pending | Pending | Invalid format | Invalid format |
| Mac | `tinyllama:1.1b` | Pending | Pending | Pending | Invalid format | Invalid format |
| Mac | `translategemma:12b` | Pending | Pending | Pending | Wrong content | Wrong content |
| Mac | `translategemma:27b` | Pending | Pending | Pending | Exact | Exact |
| Mac | `translategemma:4b` | Pending | Pending | Pending | Wrong content | Wrong content |
| RTX | `codegemma:2b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `codegemma:7b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `codex-nuts-gguf-base:all57` | Outside run | Outside run | Outside run | ProviderHttpFailure | ProviderHttpFailure |
| RTX | `codex-nuts-gguf-lora:all57` | Outside run | Outside run | Outside run | ProviderHttpFailure | ProviderHttpFailure |
| RTX | `codex-nuts-rtx-20261210:base` | Outside run | Outside run | Outside run | Invalid format | Wrong content |
| RTX | `codex-nuts-rtx-20261210:lora` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `deepscaler:1.5b` | Outside run | Outside run | Outside run | Invalid format | Wrong content |
| RTX | `deepseek-coder-v2:16b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `deepseek-coder:6.7b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `deepseek-ocr:3b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `deepseek-r1:1.5b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `deepseek-r1:14b` | Outside run | Outside run | Outside run | Wrong content | Exact |
| RTX | `deepseek-r1:7b` | Outside run | Outside run | Outside run | Invalid format | Wrong content |
| RTX | `deepseek-r1:8b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `deepseek-v2:16b` | Outside run | Outside run | Outside run | Wrong content | Invalid format |
| RTX | `dolphin3:8b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `gemma3:12b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `gemma3:1b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `gemma3:270m` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `gemma3:27b` | Outside run | Outside run | Outside run | Exact | Wrong content |
| RTX | `gemma3:4b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `gemma4:12b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `gemma4:26b` | Outside run | Outside run | Outside run | Invalid format | Exact |
| RTX | `gemma4:e2b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `gemma4:e4b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `gpt-oss:20b` | Outside run | Outside run | Outside run | Wrong content | Exact |
| RTX | `lfm3:1.7b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `llama-guard3:1b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `llama-guard3:8b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `llama2-uncensored:7b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `llama2:13b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `llama2:7b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `llama3.1:8b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `llama3.2-vision:11b` | Outside run | Outside run | Outside run | ProviderHttpFailure | ProviderHttpFailure |
| RTX | `llama3.2:1b` | Outside run | Outside run | Outside run | Wrong content | Invalid format |
| RTX | `llama3.2:3b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `llama3:8b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `openthinker:7b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `phi3:14b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `phi3:3.8b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `phi4-mini-reasoning:latest` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `qwen2.5-coder:0.5b` | Outside run | Outside run | Outside run | Wrong content | Invalid format |
| RTX | `qwen2.5-coder:1.5b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `qwen2.5-coder:3b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `qwen2.5-coder:7b` | Outside run | Outside run | Outside run | Wrong content | Exact |
| RTX | `qwen2.5:0.5b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `qwen2.5:1.5b` | Outside run | Outside run | Outside run | Wrong content | Invalid format |
| RTX | `qwen3-coder:30b` | Outside run | Outside run | Outside run | Exact | Exact |
| RTX | `qwen3-vl:2b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `qwen3-vl:4b` | Outside run | Outside run | Outside run | Invalid format | Exact |
| RTX | `qwen3-vl:8b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `qwen3.5:0.8b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `qwen3.5:2b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `qwen3.5:4b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `qwen3.5:9b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
| RTX | `qwen3:0.6b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `qwen3:1.7b` | Outside run | Outside run | Outside run | Wrong content | Wrong content |
| RTX | `qwen3:14b` | Outside run | Outside run | Outside run | Wrong content | Exact |
| RTX | `qwen3:4b` | Outside run | Outside run | Outside run | Invalid format | Exact |
| RTX | `qwen3:8b` | Outside run | Outside run | Outside run | Wrong content | Exact |
| RTX | `tinyllama:1.1b` | Outside run | Outside run | Outside run | Invalid format | Invalid format |
