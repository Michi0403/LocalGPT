# Direct NUTS and workbook results

Snapshot from 2026-12-13 02:51 UTC. [Run identities, native Council evidence and release checks](VALIDATION-20261212-ARM64-RENEWAL.md) accompany these tables. The direct runs and native assessments have different provider paths and effective token budgets.

The tables count each completed route, profile and task once, using the final attempt’s verdict. In-progress files are excluded. The audit checks each task against its plan, rejects duplicate identities, then compares each gradable workbook object with the [predeclared answers](NUTS-ACORN-WORKBOOK-STOCK-V1.json). It checks the sheet name, row order, numeric cell values and SUM descriptor. A valid proposal still needs signed delivery, receiver verification and a successful reopen.

| Run | Scored / planned | Unfinished files | Outcomes |
| --- | ---: | ---: | --- |
| Full NUTS | 22,787 / 56,800 | 1 | 11792 Correct, 13 ProviderHttpFailure, 114 RepetitionStopped, 5 TimedOut, 10863 WrongAnswer |
| Mac comparison | 297 / 297 | 0 | 133 Correct, 2 NoAnswer, 91 Operational pass, 6 ResponseCriteriaUnmet, 4 TimedOut, 61 WrongAnswer |
| RTX 3060 comparison | 183 / 183 | 0 | 73 Correct, 55 Operational pass, 9 ProviderHttpFailure, 3 ResponseCriteriaUnmet, 43 WrongAnswer |
| Workbook proposals | 320 / 320 | 0 | 43 Exact, 147 Invalid format, 7 ProviderHttpFailure, 2 RepetitionStopped, 121 Wrong content |

Both two-host plans admitted 99 Mac and 61 RTX 3060 routes. The separate three-case comparisons admitted 99 Mac and 61 RTX routes. The two-host plans and Mac comparison excluded the same 11 specialist routes on the Mac. They count toward neither correct nor failed attempts.

`d1-omni:2b`, `d1:2b`, `embeddinggemma-2:270m`, `embeddinggemma-2:440m`, `embeddinggemma-2:570m`, `embeddinggemma-2:740m`, `embeddinggemma:300m`, `qwen3-embedding:0.6b`, `qwen3-embedding:4b`, `qwen3-embedding:8b`, `strands-decider:2b`

## Full NUTS by model

| Host | Ollama model | Correct | WrongAnswer | RepetitionStopped | TimedOut | ProviderHttpFailure | Total |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Mac | `codegemma:2b` | 0 | 265 | 86 | 4 | 0 | 355 |
| Mac | `codegemma:7b` | 195 | 160 | 0 | 0 | 0 | 355 |
| Mac | `codeqwen:7b` | 165 | 190 | 0 | 0 | 0 | 355 |
| Mac | `deepscaler:1.5b-preview-q4_K_M` | 22 | 307 | 12 | 1 | 13 | 355 |
| Mac | `deepseek-r1:1.5b` | 55 | 296 | 4 | 0 | 0 | 355 |
| Mac | `deepseek-r1:14b` | 185 | 170 | 0 | 0 | 0 | 355 |
| Mac | `deepseek-r1:8b` | 256 | 99 | 0 | 0 | 0 | 355 |
| Mac | `functiongemma:270m` | 0 | 355 | 0 | 0 | 0 | 355 |
| Mac | `gemma2:27b` | 290 | 65 | 0 | 0 | 0 | 355 |
| Mac | `gemma2:2b` | 150 | 204 | 1 | 0 | 0 | 355 |
| Mac | `gemma2:9b` | 215 | 140 | 0 | 0 | 0 | 355 |
| Mac | `gemma3:12b` | 280 | 75 | 0 | 0 | 0 | 355 |
| Mac | `gemma3:1b` | 20 | 335 | 0 | 0 | 0 | 355 |
| Mac | `gemma3:270m` | 15 | 340 | 0 | 0 | 0 | 355 |
| Mac | `gemma3:27b` | 280 | 75 | 0 | 0 | 0 | 355 |
| Mac | `gemma3:4b` | 215 | 140 | 0 | 0 | 0 | 355 |
| Mac | `gemma3n:e2b` | 150 | 205 | 0 | 0 | 0 | 355 |
| Mac | `gemma3n:e4b` | 190 | 165 | 0 | 0 | 0 | 355 |
| Mac | `gemma4:12b` | 247 | 105 | 3 | 0 | 0 | 355 |
| Mac | `gemma4:26b` | 252 | 101 | 2 | 0 | 0 | 355 |
| Mac | `gemma4:31b` | 284 | 71 | 0 | 0 | 0 | 355 |
| Mac | `gemma4:e2b-it-q4_K_M` | 250 | 105 | 0 | 0 | 0 | 355 |
| Mac | `gemma4:e4b` | 201 | 154 | 0 | 0 | 0 | 355 |
| Mac | `gemma:2b` | 65 | 290 | 0 | 0 | 0 | 355 |
| Mac | `gemma:7b` | 170 | 185 | 0 | 0 | 0 | 355 |
| Mac | `gpt-oss:20b` | 285 | 70 | 0 | 0 | 0 | 355 |
| Mac | `granite4.2:8b` | 280 | 75 | 0 | 0 | 0 | 355 |
| Mac | `inkling-2-mini:latest` | 300 | 55 | 0 | 0 | 0 | 355 |
| Mac | `lfm3:1.7b` | 256 | 99 | 0 | 0 | 0 | 355 |
| Mac | `llama-guard3:1b` | 0 | 355 | 0 | 0 | 0 | 355 |
| Mac | `llama3.1:8b` | 225 | 130 | 0 | 0 | 0 | 355 |
| Mac | `llama3.2:1b` | 70 | 285 | 0 | 0 | 0 | 355 |
| Mac | `llama3.2:3b` | 145 | 210 | 0 | 0 | 0 | 355 |
| Mac | `medgemma1.5:4b` | 15 | 339 | 1 | 0 | 0 | 355 |
| Mac | `medgemma:27b` | 290 | 65 | 0 | 0 | 0 | 355 |
| Mac | `medgemma:4b` | 185 | 170 | 0 | 0 | 0 | 355 |
| Mac | `mistral:7b` | 190 | 165 | 0 | 0 | 0 | 355 |
| Mac | `ornith-1.5:35b` | 290 | 65 | 0 | 0 | 0 | 355 |
| Mac | `ornith-1.5:9b` | 295 | 60 | 0 | 0 | 0 | 355 |
| Mac | `ornith:35b` | 315 | 40 | 0 | 0 | 0 | 355 |
| Mac | `ornith:9b` | 270 | 85 | 0 | 0 | 0 | 355 |
| Mac | `phi3:3.8b` | 115 | 240 | 0 | 0 | 0 | 355 |
| Mac | `phi4-mini:3.8b` | 164 | 191 | 0 | 0 | 0 | 355 |
| Mac | `qwen2-math:1.5b` | 0 | 355 | 0 | 0 | 0 | 355 |
| Mac | `qwen2-math:7b` | 165 | 190 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5-coder:0.5b` | 100 | 255 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5-coder:1.5b` | 200 | 155 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5-coder:14b` | 275 | 80 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5-coder:32b` | 240 | 115 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5-coder:3b` | 275 | 80 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5-coder:7b` | 225 | 130 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5:0.5b` | 100 | 255 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5:1.5b` | 190 | 165 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5:14b` | 315 | 40 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5:32b` | 330 | 25 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5:3b` | 85 | 270 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5:7b` | 270 | 85 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5vl:32b` | 330 | 25 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5vl:3b` | 90 | 265 | 0 | 0 | 0 | 355 |
| Mac | `qwen2.5vl:7b` | 215 | 140 | 0 | 0 | 0 | 355 |
| Mac | `qwen2:0.5b` | 15 | 340 | 0 | 0 | 0 | 355 |
| Mac | `qwen2:1.5b` | 120 | 235 | 0 | 0 | 0 | 355 |
| Mac | `qwen2:7b` | 60 | 295 | 0 | 0 | 0 | 355 |
| Mac | `qwen3-coder:30b` | 315 | 40 | 0 | 0 | 0 | 355 |
| Mac | `qwen3-vl:2b` | 35 | 27 | 5 | 0 | 0 | 67 |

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
| Mac | `deepseek-r1:1.5b` | 32768 | 1024 | 11 | 59 | 1 | 0 | 0 | 71 |
| Mac | `deepseek-r1:14b` | 2048 | 128 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:14b` | 9728 | 352 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:14b` | 17408 | 576 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:14b` | 25088 | 800 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:14b` | 32768 | 1024 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:8b` | 2048 | 128 | 4 | 67 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:8b` | 9728 | 352 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:8b` | 17408 | 576 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:8b` | 25088 | 800 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `deepseek-r1:8b` | 32768 | 1024 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `functiongemma:270m` | 2048 | 128 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `functiongemma:270m` | 9728 | 352 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `functiongemma:270m` | 17408 | 576 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `functiongemma:270m` | 25088 | 800 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `functiongemma:270m` | 32768 | 1024 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:27b` | 2048 | 128 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:27b` | 9728 | 352 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:27b` | 17408 | 576 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:27b` | 25088 | 800 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:27b` | 32768 | 1024 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:2b` | 2048 | 128 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:2b` | 9728 | 352 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:2b` | 17408 | 576 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:2b` | 25088 | 800 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:2b` | 32768 | 1024 | 30 | 40 | 1 | 0 | 0 | 71 |
| Mac | `gemma2:9b` | 2048 | 128 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:9b` | 9728 | 352 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:9b` | 17408 | 576 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:9b` | 25088 | 800 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma2:9b` | 32768 | 1024 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:12b` | 2048 | 128 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:12b` | 9728 | 352 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:12b` | 17408 | 576 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:12b` | 25088 | 800 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:12b` | 32768 | 1024 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:1b` | 2048 | 128 | 4 | 67 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:1b` | 9728 | 352 | 4 | 67 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:1b` | 17408 | 576 | 4 | 67 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:1b` | 25088 | 800 | 4 | 67 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:1b` | 32768 | 1024 | 4 | 67 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:270m` | 2048 | 128 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:270m` | 9728 | 352 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:270m` | 17408 | 576 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:270m` | 25088 | 800 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:270m` | 32768 | 1024 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:27b` | 2048 | 128 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:27b` | 9728 | 352 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:27b` | 17408 | 576 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:27b` | 25088 | 800 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:27b` | 32768 | 1024 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:4b` | 2048 | 128 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:4b` | 9728 | 352 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:4b` | 17408 | 576 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:4b` | 25088 | 800 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma3:4b` | 32768 | 1024 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e2b` | 2048 | 128 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e2b` | 9728 | 352 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e2b` | 17408 | 576 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e2b` | 25088 | 800 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e2b` | 32768 | 1024 | 30 | 41 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e4b` | 2048 | 128 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e4b` | 9728 | 352 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e4b` | 17408 | 576 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e4b` | 25088 | 800 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `gemma3n:e4b` | 32768 | 1024 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:12b` | 2048 | 128 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:12b` | 9728 | 352 | 50 | 20 | 1 | 0 | 0 | 71 |
| Mac | `gemma4:12b` | 17408 | 576 | 48 | 23 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:12b` | 25088 | 800 | 50 | 20 | 1 | 0 | 0 | 71 |
| Mac | `gemma4:12b` | 32768 | 1024 | 49 | 21 | 1 | 0 | 0 | 71 |
| Mac | `gemma4:26b` | 2048 | 128 | 51 | 20 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:26b` | 9728 | 352 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:26b` | 17408 | 576 | 49 | 22 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:26b` | 25088 | 800 | 50 | 20 | 1 | 0 | 0 | 71 |
| Mac | `gemma4:26b` | 32768 | 1024 | 52 | 18 | 1 | 0 | 0 | 71 |
| Mac | `gemma4:31b` | 2048 | 128 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:31b` | 9728 | 352 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:31b` | 17408 | 576 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:31b` | 25088 | 800 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:31b` | 32768 | 1024 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e2b-it-q4_K_M` | 2048 | 128 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e2b-it-q4_K_M` | 9728 | 352 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e2b-it-q4_K_M` | 17408 | 576 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e2b-it-q4_K_M` | 25088 | 800 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e2b-it-q4_K_M` | 32768 | 1024 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e4b` | 2048 | 128 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e4b` | 9728 | 352 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e4b` | 17408 | 576 | 41 | 30 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e4b` | 25088 | 800 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `gemma4:e4b` | 32768 | 1024 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `gemma:2b` | 2048 | 128 | 13 | 58 | 0 | 0 | 0 | 71 |
| Mac | `gemma:2b` | 9728 | 352 | 13 | 58 | 0 | 0 | 0 | 71 |
| Mac | `gemma:2b` | 17408 | 576 | 13 | 58 | 0 | 0 | 0 | 71 |
| Mac | `gemma:2b` | 25088 | 800 | 13 | 58 | 0 | 0 | 0 | 71 |
| Mac | `gemma:2b` | 32768 | 1024 | 13 | 58 | 0 | 0 | 0 | 71 |
| Mac | `gemma:7b` | 2048 | 128 | 34 | 37 | 0 | 0 | 0 | 71 |
| Mac | `gemma:7b` | 9728 | 352 | 34 | 37 | 0 | 0 | 0 | 71 |
| Mac | `gemma:7b` | 17408 | 576 | 34 | 37 | 0 | 0 | 0 | 71 |
| Mac | `gemma:7b` | 25088 | 800 | 34 | 37 | 0 | 0 | 0 | 71 |
| Mac | `gemma:7b` | 32768 | 1024 | 34 | 37 | 0 | 0 | 0 | 71 |
| Mac | `gpt-oss:20b` | 2048 | 128 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `gpt-oss:20b` | 9728 | 352 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `gpt-oss:20b` | 17408 | 576 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `gpt-oss:20b` | 25088 | 800 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `gpt-oss:20b` | 32768 | 1024 | 57 | 14 | 0 | 0 | 0 | 71 |
| Mac | `granite4.2:8b` | 2048 | 128 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `granite4.2:8b` | 9728 | 352 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `granite4.2:8b` | 17408 | 576 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `granite4.2:8b` | 25088 | 800 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `granite4.2:8b` | 32768 | 1024 | 56 | 15 | 0 | 0 | 0 | 71 |
| Mac | `inkling-2-mini:latest` | 2048 | 128 | 60 | 11 | 0 | 0 | 0 | 71 |
| Mac | `inkling-2-mini:latest` | 9728 | 352 | 60 | 11 | 0 | 0 | 0 | 71 |
| Mac | `inkling-2-mini:latest` | 17408 | 576 | 60 | 11 | 0 | 0 | 0 | 71 |
| Mac | `inkling-2-mini:latest` | 25088 | 800 | 60 | 11 | 0 | 0 | 0 | 71 |
| Mac | `inkling-2-mini:latest` | 32768 | 1024 | 60 | 11 | 0 | 0 | 0 | 71 |
| Mac | `lfm3:1.7b` | 2048 | 128 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `lfm3:1.7b` | 9728 | 352 | 50 | 21 | 0 | 0 | 0 | 71 |
| Mac | `lfm3:1.7b` | 17408 | 576 | 52 | 19 | 0 | 0 | 0 | 71 |
| Mac | `lfm3:1.7b` | 25088 | 800 | 52 | 19 | 0 | 0 | 0 | 71 |
| Mac | `lfm3:1.7b` | 32768 | 1024 | 52 | 19 | 0 | 0 | 0 | 71 |
| Mac | `llama-guard3:1b` | 2048 | 128 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `llama-guard3:1b` | 9728 | 352 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `llama-guard3:1b` | 17408 | 576 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `llama-guard3:1b` | 25088 | 800 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `llama-guard3:1b` | 32768 | 1024 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `llama3.1:8b` | 2048 | 128 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `llama3.1:8b` | 9728 | 352 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `llama3.1:8b` | 17408 | 576 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `llama3.1:8b` | 25088 | 800 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `llama3.1:8b` | 32768 | 1024 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:1b` | 2048 | 128 | 14 | 57 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:1b` | 9728 | 352 | 14 | 57 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:1b` | 17408 | 576 | 14 | 57 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:1b` | 25088 | 800 | 14 | 57 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:1b` | 32768 | 1024 | 14 | 57 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:3b` | 2048 | 128 | 29 | 42 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:3b` | 9728 | 352 | 29 | 42 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:3b` | 17408 | 576 | 29 | 42 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:3b` | 25088 | 800 | 29 | 42 | 0 | 0 | 0 | 71 |
| Mac | `llama3.2:3b` | 32768 | 1024 | 29 | 42 | 0 | 0 | 0 | 71 |
| Mac | `medgemma1.5:4b` | 2048 | 128 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `medgemma1.5:4b` | 9728 | 352 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `medgemma1.5:4b` | 17408 | 576 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `medgemma1.5:4b` | 25088 | 800 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `medgemma1.5:4b` | 32768 | 1024 | 3 | 67 | 1 | 0 | 0 | 71 |
| Mac | `medgemma:27b` | 2048 | 128 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:27b` | 9728 | 352 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:27b` | 17408 | 576 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:27b` | 25088 | 800 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:27b` | 32768 | 1024 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:4b` | 2048 | 128 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:4b` | 9728 | 352 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:4b` | 17408 | 576 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:4b` | 25088 | 800 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `medgemma:4b` | 32768 | 1024 | 37 | 34 | 0 | 0 | 0 | 71 |
| Mac | `mistral:7b` | 2048 | 128 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `mistral:7b` | 9728 | 352 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `mistral:7b` | 17408 | 576 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `mistral:7b` | 25088 | 800 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `mistral:7b` | 32768 | 1024 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:35b` | 2048 | 128 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:35b` | 9728 | 352 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:35b` | 17408 | 576 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:35b` | 25088 | 800 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:35b` | 32768 | 1024 | 58 | 13 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:9b` | 2048 | 128 | 59 | 12 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:9b` | 9728 | 352 | 59 | 12 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:9b` | 17408 | 576 | 59 | 12 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:9b` | 25088 | 800 | 59 | 12 | 0 | 0 | 0 | 71 |
| Mac | `ornith-1.5:9b` | 32768 | 1024 | 59 | 12 | 0 | 0 | 0 | 71 |
| Mac | `ornith:35b` | 2048 | 128 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `ornith:35b` | 9728 | 352 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `ornith:35b` | 17408 | 576 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `ornith:35b` | 25088 | 800 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `ornith:35b` | 32768 | 1024 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `ornith:9b` | 2048 | 128 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `ornith:9b` | 9728 | 352 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `ornith:9b` | 17408 | 576 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `ornith:9b` | 25088 | 800 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `ornith:9b` | 32768 | 1024 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `phi3:3.8b` | 2048 | 128 | 27 | 44 | 0 | 0 | 0 | 71 |
| Mac | `phi3:3.8b` | 9728 | 352 | 22 | 49 | 0 | 0 | 0 | 71 |
| Mac | `phi3:3.8b` | 17408 | 576 | 22 | 49 | 0 | 0 | 0 | 71 |
| Mac | `phi3:3.8b` | 25088 | 800 | 22 | 49 | 0 | 0 | 0 | 71 |
| Mac | `phi3:3.8b` | 32768 | 1024 | 22 | 49 | 0 | 0 | 0 | 71 |
| Mac | `phi4-mini:3.8b` | 2048 | 128 | 32 | 39 | 0 | 0 | 0 | 71 |
| Mac | `phi4-mini:3.8b` | 9728 | 352 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `phi4-mini:3.8b` | 17408 | 576 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `phi4-mini:3.8b` | 25088 | 800 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `phi4-mini:3.8b` | 32768 | 1024 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:1.5b` | 2048 | 128 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:1.5b` | 9728 | 352 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:1.5b` | 17408 | 576 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:1.5b` | 25088 | 800 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:1.5b` | 32768 | 1024 | 0 | 71 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:7b` | 2048 | 128 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:7b` | 9728 | 352 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:7b` | 17408 | 576 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:7b` | 25088 | 800 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `qwen2-math:7b` | 32768 | 1024 | 33 | 38 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:0.5b` | 2048 | 128 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:0.5b` | 9728 | 352 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:0.5b` | 17408 | 576 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:0.5b` | 25088 | 800 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:0.5b` | 32768 | 1024 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:1.5b` | 2048 | 128 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:1.5b` | 9728 | 352 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:1.5b` | 17408 | 576 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:1.5b` | 25088 | 800 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:1.5b` | 32768 | 1024 | 40 | 31 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:14b` | 2048 | 128 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:14b` | 9728 | 352 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:14b` | 17408 | 576 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:14b` | 25088 | 800 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:14b` | 32768 | 1024 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:32b` | 2048 | 128 | 48 | 23 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:32b` | 9728 | 352 | 48 | 23 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:32b` | 17408 | 576 | 48 | 23 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:32b` | 25088 | 800 | 48 | 23 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:32b` | 32768 | 1024 | 48 | 23 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:3b` | 2048 | 128 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:3b` | 9728 | 352 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:3b` | 17408 | 576 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:3b` | 25088 | 800 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:3b` | 32768 | 1024 | 55 | 16 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:7b` | 2048 | 128 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:7b` | 9728 | 352 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:7b` | 17408 | 576 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:7b` | 25088 | 800 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5-coder:7b` | 32768 | 1024 | 45 | 26 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:0.5b` | 2048 | 128 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:0.5b` | 9728 | 352 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:0.5b` | 17408 | 576 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:0.5b` | 25088 | 800 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:0.5b` | 32768 | 1024 | 20 | 51 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:1.5b` | 2048 | 128 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:1.5b` | 9728 | 352 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:1.5b` | 17408 | 576 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:1.5b` | 25088 | 800 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:1.5b` | 32768 | 1024 | 38 | 33 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:14b` | 2048 | 128 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:14b` | 9728 | 352 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:14b` | 17408 | 576 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:14b` | 25088 | 800 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:14b` | 32768 | 1024 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:32b` | 2048 | 128 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:32b` | 9728 | 352 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:32b` | 17408 | 576 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:32b` | 25088 | 800 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:32b` | 32768 | 1024 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:3b` | 2048 | 128 | 17 | 54 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:3b` | 9728 | 352 | 17 | 54 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:3b` | 17408 | 576 | 17 | 54 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:3b` | 25088 | 800 | 17 | 54 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:3b` | 32768 | 1024 | 17 | 54 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:7b` | 2048 | 128 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:7b` | 9728 | 352 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:7b` | 17408 | 576 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:7b` | 25088 | 800 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5:7b` | 32768 | 1024 | 54 | 17 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:32b` | 2048 | 128 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:32b` | 9728 | 352 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:32b` | 17408 | 576 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:32b` | 25088 | 800 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:32b` | 32768 | 1024 | 66 | 5 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:3b` | 2048 | 128 | 18 | 53 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:3b` | 9728 | 352 | 18 | 53 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:3b` | 17408 | 576 | 18 | 53 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:3b` | 25088 | 800 | 18 | 53 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:3b` | 32768 | 1024 | 18 | 53 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:7b` | 2048 | 128 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:7b` | 9728 | 352 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:7b` | 17408 | 576 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:7b` | 25088 | 800 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `qwen2.5vl:7b` | 32768 | 1024 | 43 | 28 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:0.5b` | 2048 | 128 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:0.5b` | 9728 | 352 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:0.5b` | 17408 | 576 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:0.5b` | 25088 | 800 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:0.5b` | 32768 | 1024 | 3 | 68 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:1.5b` | 2048 | 128 | 24 | 47 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:1.5b` | 9728 | 352 | 24 | 47 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:1.5b` | 17408 | 576 | 24 | 47 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:1.5b` | 25088 | 800 | 24 | 47 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:1.5b` | 32768 | 1024 | 24 | 47 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:7b` | 2048 | 128 | 12 | 59 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:7b` | 9728 | 352 | 12 | 59 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:7b` | 17408 | 576 | 12 | 59 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:7b` | 25088 | 800 | 12 | 59 | 0 | 0 | 0 | 71 |
| Mac | `qwen2:7b` | 32768 | 1024 | 12 | 59 | 0 | 0 | 0 | 71 |
| Mac | `qwen3-coder:30b` | 2048 | 128 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen3-coder:30b` | 9728 | 352 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen3-coder:30b` | 17408 | 576 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen3-coder:30b` | 25088 | 800 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen3-coder:30b` | 32768 | 1024 | 63 | 8 | 0 | 0 | 0 | 71 |
| Mac | `qwen3-vl:2b` | 2048 | 128 | 35 | 27 | 5 | 0 | 0 | 67 |

### Matched DeepSeek R1 8B tasks on the Mac

At 11:27 CET on December 12, the first two profiles had both completed the same 71 tasks with one attempt each. The 9,728 context and 352 output profile solved 59 additional tasks and retained all four earlier successes. Summed task time fell by about 60%.

| Requested context / visible output | Correct | Wrong object | Invalid format | Summed time | Calls at combined generation limit |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2,048 / 128 | 4 | 0 | 67 | 81.2 min | 67 of 71 at 2,176 |
| 9,728 / 352 | 63 | 7 | 1 | 32.1 min | 1 of 71 at 2,400 |
| 17,408 / 576 | 63 | 7 | 1 | 33.8 min | 1 of 71 at 2,624 |

The installed policy adds a 2,048-token thinking reserve. The usage counts come from the installed launcher log for this model and context. They are aggregate observations without a per-task identifier. All 71 tasks have now completed at 17,408 / 576. Each correctness and format verdict matched 9,728 / 352. The larger profile took 100.82 seconds longer in total. The [compiled feedback replay](https://github.com/Michi0403/LocalGPT/blob/358357730a1f0ebea41aab955db6adae17e25a6e/maintenance/validation/VALIDATION-20261212-ACORN-GRAFT-NUTS-FEEDBACK.md) independently checked how the updated app reports these saved verdicts.

The 9,728 / 352 profile is a strong candidate for a held-out test on this route. Context and visible output changed together, task order was fixed and system load varied. These are development results. They cannot isolate the cause, establish a universal preset or demonstrate an improvement from training or learned routing.

### Five matched profiles for DeepSeek R1 and Gemma 2 on the Mac

The complete matched set has 71 task ordinals, each scored at five requested profiles on each model. We checked membership of the correct set at each ordinal, including a retry on the last Gemma 2B profile. Each final outcome counts once. The figures in parentheses below are summed task minutes from the installed receipts. They share the Mac with other work and do not measure isolated throughput.

| Model | 2,048 / 128 | 9,728 / 352 | 17,408 / 576 | 25,088 / 800 | 32,768 / 1,024 |
| --- | ---: | ---: | ---: | ---: | ---: |
| DeepSeek R1 8B | 4 (81.24) | 63 (32.15) | 63 (33.83) | 63 (35.83) | 63 (35.16) |
| Gemma 2 27B | 58 (3.53) | 58 (10.86) | 58 (12.17) | 58 (11.31) | 58 (3.12) |
| Gemma 2 2B | 30 (0.46) | 30 (0.47) | 30 (0.52) | 30 (0.57) | 30 (0.79) |

- DeepSeek retained the same 63 successes at all four larger profiles. Raising the budget again beyond 9,728 / 352 recovered no additional cases in this set.
- Both Gemma models kept their respective correct sets across all five profiles. Exactly 26 tasks passed on both models, 32 only on 27B, four only on 2B and nine on neither. The four unique 2B passes were ordinals 3, 4, 6 and 44. Taking the best response in hindsight would yield 62 of 71. A real selection policy still has to identify those cases before seeing scores.
- Test smaller-model fallback with an independent verifier on new task families and a fixed total budget. Compare it with the same base route, the configured rules and the learned selection policy. Freeze the criteria first, separate retries from extra verified completions, and require no lost successes. Do not encode the four ordinals in routing.
- The [installed workbook retest](https://github.com/Michi0403/LocalGPT/blob/4cc938ebcd037ef7f34eccbdc7fd4927d9344138/maintenance/validation/VALIDATION-20261212-APPROVAL-RETRY.md) also passed the ordinary spreadsheet editor check after reopening. It showed both inputs, the correct sheet tab and Total 25. This separate delivery does not change the frozen workbook scores.

### Matched Gemma profiles and provider budgets

The ten Mac routes for Gemma 2, Gemma 3 and Gemma 3n completed 3,550 scored cases across five requested profiles. Within each route, **the same task ordinals passed at all five settings**. There were no gained or lost passes when increasing both budgets. The repeated cases share the same 71 tasks.

| Mac pair | Both correct | First only | Second only | Both missed |
| --- | ---: | ---: | ---: | ---: |
| Gemma 3 12B and Gemma 3 27B | 50 | 6 | 6 | 9 |
| Gemma 2 27B and Gemma 3 27B | 50 | 8 | 6 | 7 |
| Gemma 2 9B and Gemma 3 4B | 34 | 9 | 9 | 19 |

Gemma 3 12B and 27B both solved 56 of 71 per profile. Their summed task times over 355 cases each were 11.73 and 24.67 minutes respectively. The 12B route is a reasonable starting point for a future held-out comparison, with 27B as a verifier candidate. Six recoveries are possible in hindsight in each direction. These timing observations include other activity on the Mac. No learned selector was exercised.

The installed launcher reported 71 provider usage entries per requested context for each of those two Gemma 3 models. At 2,048 context both hit the 128 output limit once. At 32,768 context their largest outputs were 872 and 313 respectively, with no change in correct sets. For Gemma 4 12B the first 63 logged calls at 2,048 allocated context included 62 outputs above the nominal visible limit of 128, three at 2,176. The installed policy adds a 2,048 thinking reserve on that route. These are aggregate provider counts without task IDs. They cannot establish visible answer length or individual causes of failure. Keep the separately observed native Council turn context of 2,662 distinct from its 4,096 maximum and these direct profiles.

### Gemma 4 12B on the Mac

All 355 planned cases have final verdicts. The same 47 of 71 task ordinals passed at all five settings, and 50 passed at least once. None of the larger requested profiles recovered a missed case from the smallest profile. Two profiles lost previously correct answers. There is no measured reason here to escalate the budget on this route.

| Requested context / visible output | Correct | Repetition stopped | Attempts | Summed minutes | Provider usage records | Median output | At combined limit |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2,048 / 128 | 50 | 0 | 72 | 10.89 | 71 | 203 | 3 at 2,176 |
| 9,728 / 352 | 50 | 1 | 72 | 10.00 | 70 | 202 | 3 at 2,400 |
| 17,408 / 576 | 48 | 0 | 71 | 10.42 | 71 | 217 | 4 at 2,624 |
| 25,088 / 800 | 50 | 1 | 72 | 11.30 | 70 | 200 | 3 at 2,848 |
| 32,768 / 1,024 | 49 | 1 | 74 | 13.23 | 70 | 200 | 3 at 3,072 |

Attempts and elapsed time come from the task files. Each row has 71 final verdicts. The installed launcher reported 352 aggregate usage records for this model across these contexts, compared with 361 recorded task attempts. These populations cannot be joined per task. The first 71 provider records at 2,048 allocated context included 70 outputs above the nominal visible limit of 128, consistent with the separate thinking allowance. Provider output counts alone cannot diagnose a format error or determine which task reached a limit. Keep the native Council results separate.

### Gemma 4 26B on the Mac

The 26B route completed 355 cases in 365 attempts. Of 71 task ordinals, 49 passed at every profile and 52 passed at least once. The largest profile recovered one miss from the smallest and retained its 51 successes. Ordinal 32 was wrong in the first three profiles, stopped for repetition at the fourth and passed once at 32,768 / 1,024. This single recovery warrants a held-out check before any change in routing. Increasing context and visible output together makes their individual effects uncertain.

| Requested context / visible output | Correct | Repetition stopped | Attempts | Summed minutes | Provider usage records | Median output | At combined limit |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2,048 / 128 | 51 | 0 | 74 | 12.67 | 71 | 243 | 5 at 2,176 |
| 9,728 / 352 | 50 | 0 | 73 | 12.20 | 71 | 269 | 3 at 2,400 |
| 17,408 / 576 | 49 | 0 | 73 | 12.65 | 71 | 263 | 3 at 2,624 |
| 25,088 / 800 | 50 | 1 | 73 | 12.63 | 70 | 254.5 | 4 at 2,848 |
| 32,768 / 1,024 | 52 | 1 | 72 | 12.39 | 70 | 250.5 | 4 at 3,072 |

The installed launcher reported 353 aggregate usage records. The counts include thinking and cannot be linked to specific attempts. At 2,048 allocated context all 71 logged outputs exceeded the nominal 128 visible tokens. At 32,768 allocated context four of 70 reached the combined generation limit. These counts do not identify the reason for the recovery.

At the largest profile the 12B and 26B models solved 46 tasks in common. Three passed only on 12B, six only on 26B and 16 on neither. In hindsight the union covered 55 tasks. Demonstrating a learned gain requires independent selection and verification under the same total budget on new tasks.

### Matched Gemma 4 31B and E2B results on the Mac

Each route finished 355 cases with one attempt per case. The 31B route solved 57 tasks at the smallest profile. One of those tasks failed at 9,728 / 352. The remaining profiles restored the same 57 successes. The quantized `gemma4:e2b-it-q4_K_M` route solved exactly the same 50 tasks at every profile. Neither route gained a new correct task over its smallest profile.

| Requested context / visible output | 31B correct | E2B correct | Both | Only 31B | Only E2B | Neither |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 2,048 / 128 | 57 | 50 | 46 | 11 | 4 | 10 |
| 9,728 / 352 | 56 | 50 | 45 | 11 | 5 | 10 |
| 17,408 / 576 | 57 | 50 | 46 | 11 | 4 | 10 |
| 25,088 / 800 | 57 | 50 | 46 | 11 | 4 | 10 |
| 32,768 / 1,024 | 57 | 50 | 46 | 11 | 4 | 10 |

The launcher reported 71 provider usage records per route and allocated context. Median output stayed at 158 tokens on 31B and 264 on E2B across all profiles. At 2,048 context, 55 of 71 and 71 of 71 respectively exceeded the visible 128-token target. Neither reached the combined 2,176-token limit. These counts include the thinking allowance and are aggregate observations.

E2B also merits testing as a first choice alongside 12B. Across all profiles, E2B scored 250 of 355 in 21.54 summed task minutes and 12B scored 247 in 55.85 minutes. Both scored 50 of 71 at 2,048 / 128, yet only 39 of those successes overlapped. Each solved 11 that the other missed. A blanket replacement would lose successes. Test a fallback decision on fresh task families with independent verification, a fixed total budget and the same retry allowance. The five profiles reuse the same 71 tasks, and timing includes concurrent work. No learned routing benefit is established by this comparison.

### GPT-OSS 20B, Gemma 4 E4B and original Gemma routes on the Mac

Each route finished all 355 cases with a single attempt each. Correctness is matched by task ordinal. Time sums the task receipts while other jobs were also using the Mac. The last column uses the installed provider's 71 observed usage records at 2,048 allocated context for each model.

| Ollama route | Correct per 71 at the five ascending profiles | Summed minutes | Median / peak output at 2,048 |
| --- | --- | ---: | ---: |
| `gpt-oss:20b` | 57, 57, 57, 57, 57 | 24.32 | 122 / 1,149 |
| `gemma4:e4b` | 40, 40, 41, 40, 40 | 5.17 | 7 / 621 |
| `gemma:2b` | 13, 13, 13, 13, 13 | 1.35 | 12 / 111 |
| `gemma:7b` | 34, 34, 34, 34, 34 | 3.87 | 16 / 31 |

GPT-OSS and both original Gemma routes preserved their respective correct sets across every profile. For E4B the second profile gained one task but lost one, despite its unchanged score. The third profile gained one without losing any against the first. The last two profiles reverted to the original correct set.

For GPT-OSS and E4B the 2,048-context estimates included 2,176 output tokens with the thinking allowance. The observed outputs exceeded the nominal visible limit of 128 in 30 and 10 of the 71 usage records respectively. No observed output reached 2,176. These are aggregate provider observations, independent of the native Council's turn budgeting.

At 9,728 / 352, GPT-OSS and DeepSeek R1 8B passed 54 tasks in common. Three more passed only on GPT-OSS, nine only on DeepSeek, and five on neither. A perfect choice in hindsight would yield 66 of 71. Test a selective fallback on held-out families with an independent verifier, charging for both generation and review. A second call on every task could spend much more for at most three extra correct answers over DeepSeek on this development set.

### Granite 4.2 8B on the Mac

Across all five complete profiles, from 2,048 / 128 through 32,768 / 1,024, Granite 4.2 8B solved the same 56 of 71 tasks in each profile. All 355 task receipts have one attempt each.

The launcher recorded 71 provider calls for each of the five allocated contexts. Median output stayed at 291 tokens. Two calls per context hit the combined generation limit, respectively 2,176, 2,400, 2,624, 2,848 and 3,072 tokens. These usage records include thinking. They cannot establish which individual tasks hit a limit.

At each of the five settings, Gemma 3 12B also scored 56 of 71. The two routes passed 45 tasks in common. Each solved 11 that the other missed, leaving four unsolved by either. Choosing the better answer in hindsight covers 67 of 71. To test that opportunity, evaluate a verifier on new task families and charge both routes against the same budget. No model selection or learned gain is credited here.

### Inkling 2 Mini and format-based fallback on the Mac

The installed `inkling-2-mini:latest` route solved the same 60 of 71 tasks in each of five profiles. All 355 receipts have a single attempt. At every setting it produced 10 well-formed wrong replies and one invalid format per 71 tasks. More output tokens did not recover any misses. Across 71 provider records per allocated context, median output was 219 tokens. One call at each setting reached the combined limit including thinking. The output count exceeded the nominal visible budget on 70, 14, 6, 3 and 2 calls respectively. Those are provider aggregates without task IDs.

#### Offline replay using the saved direct responses

For each profile, match by task ordinal. Keep the primary reply when its installed `nutsResponseFormatValid` flag is true. Otherwise take the paired fallback reply. Check correctness only after selecting. Each profile repeats the same 71 tasks.

| Primary | Fallback | Primary correct | Fallback calls per 71 | Correct after replay | Previously correct answers lost |
| --- | --- | ---: | ---: | ---: | ---: |
| Inkling 2 Mini | Gemma 3 12B | 60 | 1 | 61 | 0 |
| Gemma 3 12B, first four profiles | Inkling 2 Mini | 56 | 2 | 58 | 0 |
| Gemma 3 12B, largest profile | Inkling 2 Mini | 56 | 1 | 57 | 0 |

At 9,728 / 352, summed task minutes were 11.88 for Inkling alone and 11.91 with the one fallback. Gemma alone took 2.09 minutes and 2.49 with its two fallbacks. Replay adds the recorded time for requested fallback calls only and cannot measure model loading, changeover or queue delays in a live Council.

A stricter experiment accepted only a bare JSON object after one HTML decode, rejecting duplicate fields. This would send 70 Gemma responses to Inkling at every setting, discarding 55 correct primary replies and losing nine of their successes even though the total rose to 61. Keep support for single valid JSON fences. Score lost successes and extra calls separately.

In hindsight the two models cover 70 tasks. DeepSeek R1 8B also solved the remaining task at 9,728 / 352 and above. This three-model union uses known answers. No selector has demonstrated 71 successes. The one-call recovery is a development result for a fixed rule selected after inspecting the data. Test it against single-model and learned routing on independent tasks with equal total budgets and ordinary application delivery before attributing a gain to ACORN or ZERG.

### LFM3 and Llama results on the Mac

All five routes below completed 355 direct cases with one attempt each. The format and content counts use the installed evaluator's final response flag. Every row accounts for 355 cases. These scores assess structured responses on this task set.

| Route | Correct | Invalid format | Valid object with wrong content | Summed minutes |
| --- | ---: | ---: | ---: | ---: |
| `lfm3:1.7b` | 256 | 27 | 72 | 39.99 |
| `llama-guard3:1b` | 0 | 355 | 0 | 0.56 |
| `llama3.1:8b` | 225 | 5 | 125 | 3.26 |
| `llama3.2:1b` | 70 | 55 | 230 | 0.77 |
| `llama3.2:3b` | 145 | 15 | 195 | 1.28 |

The four Llama routes each preserved their own correct set across all five profiles. All 355 Llama Guard responses missed the required format. Keep those outcomes in the frozen roster. Future routing should separately validate whether a route can serve the requested role. This test cannot measure moderation quality.

LFM3 illustrates why the comparison tracks lost successes. Moving from 2,048 / 128 to 9,728 / 352 preserved a total of 50 correct answers but exchanged four successes for four other tasks. Each of the three largest settings recovered four and lost two relative to the smallest. A net increase of two does not satisfy the existing zero-loss criterion.

| Requested context / visible output | LFM3 correct | Invalid format | Correct after Inkling fallback | Primary / replay minutes | Median provider output |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2,048 / 128 | 50 | 8 | 58 | 8.00 / 9.89 | 546 |
| 9,728 / 352 | 50 | 7 | 56 | 8.10 / 11.00 | 555 |
| 17,408 / 576 | 52 | 4 | 56 | 7.74 / 9.12 | 520 |
| 25,088 / 800 | 52 | 4 | 56 | 8.00 / 9.40 | 520 |
| 32,768 / 1,024 | 52 | 4 | 56 | 8.15 / 9.54 | 520 |

Using the same format-only rule as above, offline replay selected Inkling 2 Mini for the 27 invalid LFM3 outputs and recovered 26 across the repeated profiles. None of the 72 well-formed content errors triggered this rule. Inkling alone still solved 60 of 71 at each setting. Replay excludes switching overhead. These are development results on the same 71 tasks.

The launcher recorded 71 usage samples per route per allocated context. LFM3 peak outputs reached 2,176, 2,400, 2,624, 2,848 and 3,072 tokens respectively, including the thinking allowance. The highest output across all four Llama routes was 67 tokens. Increasing the output budget alone has no demonstrated benefit for those four routes on this set.

### MedGemma and Mistral on the Mac

Each route below completed five profiles of 71 tasks. Each preserved its own set of correct answers across all five. The scores measure structured replies to the Council baseline. They provide no evidence of clinical accuracy.

| Model | Correct | Invalid format | Valid object with wrong content | Repetition stopped | Attempts |
| --- | ---: | ---: | ---: | ---: | ---: |
| `medgemma1.5:4b` | 15 | 324 | 15 | 1 | 356 |
| `medgemma:27b` | 290 | 5 | 60 | 0 | 355 |
| `medgemma:4b` | 185 | 16 | 154 | 0 | 355 |
| `mistral:7b` | 190 | 13 | 152 | 0 | 355 |

For MedGemma 1.5 4B, 51 of 71 logged calls at 2,048 / 128 reached the requested output limit, compared with one of 70 at 32,768 / 1,024. The count of correct responses stayed at three per profile. Of the 324 invalid replies, 39 contained a single fenced JSON object surrounded by extra text under a conservative offline check. The check required exactly two fence markers, an empty or JSON label, unique object fields, standard JSON numbers and no braces or brackets outside the fence. It did not establish the correct values. Retain the original failures and test an explicit request for a corrected response before considering broader format acceptance.

For MedGemma 27B the launcher reported a median output of 17 and a maximum of 27 tokens at every allocated context. Mistral's median was 12, with peaks of 128, 352, 454, 454 and 454. Across its five profiles Mistral produced 152 valid objects with incorrect content and only 13 malformed replies. Format repair alone would leave most failures untouched.

At each requested profile, MedGemma 27B and Inkling 2 Mini solved 49 tasks in common. Nine passed only on MedGemma and 11 only on Inkling. Both missed two. This comparison uses the known outcomes, so it provides no measured gain from learned routing.

### Ornith 1.5 on the Mac

Across five profiles, `ornith-1.5:35b` solved the same 58 of 71 tasks each time and `ornith-1.5:9b` solved the same 59. Each route made 355 attempts. Both solved 55 tasks per profile, 35B alone solved three, 9B alone solved four and both missed nine. All 60 wrong 9B replies passed the format check. For 35B, 45 wrong replies passed it and 20 failed it.

The launcher recorded 71 calls per allocated context for each model. Median output stayed at 91 tokens for 35B and 92 for 9B. At each of the four larger settings three 35B calls reached the combined output limit including thinking. The 9B maximum stayed at 464. These are aggregate measurements without task attribution.

Applying the earlier format rule to saved 35B replies selected tasks 1, 3, 17 and 50 at every setting. On those four, 9B recovered two and Inkling 2 Mini recovered all four. That gives 60/71 and 62/71 respectively in offline replay, with no correct answers displaced. At 9,728 / 352 the recorded task times sum to 5.58 minutes for 35B alone, 6.27 with 9B fallback and 6.93 with Inkling fallback. Live switching and queue costs remain unmeasured. Test this rule on independent tasks before attributing a gain to ACORN. The five profiles repeat the same four opportunities.

### Ornith 35B on the Mac

At the first 40 complete routes, `ornith:35b` led the direct test with 315/355, followed by `inkling-2-mini:latest` with 300/355. These are five runs of the same 71 tasks. Ornith solved the same 63 in every profile and took 80.05 minutes summed across all 355 attempts. Compared with `ornith-1.5:35b` at 28.10 minutes, 56 tasks passed on both, seven only on Ornith, two only on Ornith 1.5 and six on neither. The separate workbook assessment recorded invalid format on both Ornith 35B cases. Keep task-specific qualification separate.

The launcher recorded 71 calls at each allocated context, with 624 median output tokens throughout. Peak output was 1,925 at 2,048 context. At the four larger allocations, respectively two, one, one and one calls reached the combined generation limit including thinking. The aggregates do not identify individual tasks.

Of 40 wrong answers, seven failed the format check and 33 passed it. Task 14 failed the check at every setting. Task 45 failed it only at 2,048 / 128 and 9,728 / 352. The larger profiles returned well-formed wrong answers for task 45. An offline replay that consulted Inkling only after an invalid format therefore recovered two tasks at each smaller setting and one at each larger setting. This gives 65/71 using two fallback calls or 64/71 using one. A lower format error count hid a content error and removed a useful retry opportunity. Include this case when testing a semantic verifier. Keep the 63/71 direct scores unchanged and reserve independent cases for measuring learned decisions.

### Ornith 9B and the two Publisher panel tasks on the Mac

`ornith:9b` solved the same 54 of 71 tasks in every profile, taking 61.72 minutes across 355 attempts. Compared with `ornith-1.5:9b` at 29.98 minutes, 51 tasks passed on both, three only on Ornith, eight only on Ornith 1.5 and nine on neither. The launcher recorded 71 calls per allocated context with 120 median output tokens throughout. Peak output was 1,918 at the smallest allocation. One call at each larger allocation reached the combined generation limit including thinking. The provider totals cannot identify those calls by task.

Of 85 wrong replies, 80 passed the format check. All five malformed replies came from task 59, the first Publisher panel case. Inkling 2 Mini also failed the format check there every time. Ornith 35B and Ornith 1.5 9B returned well-formed wrong replies on that case at all five settings. None of those three alternatives recovered it in offline replay. On task 60, the second panel case, Ornith 9B always passed the format check and always missed the answer. A format-only retry would skip that case.

Among the first 41 complete Mac routes through Ornith 9B, 14 solved task 59 at all five settings, 27 solved task 60 at all five, and 12 solved both throughout. Include Granite 4.2 8B and Gemma 3 12B from that intersection in a prospective test with new panel requests. These two direct tasks repeat across profiles. They do not establish learned routing gains or successful delivery in PublisherStudio.

### Matched Qwen and Phi profiles on the Mac

The 02:36 UTC snapshot covers 63 complete Mac routes. Of 22,365 final cases, 11,442 were correct, 2,829 had invalid format, 7,967 had wrong content and 127 ended without a graded answer. The 22,490 calls include retries on those final cases. One more case had an unfinished attempt. The two failure categories for graded answers sum to the original 10,796 WrongAnswer receipts. Rechecking the required values independently agreed with every recorded verdict. Five successes included additional top-level properties allowed by the benchmark.

At 9,728 context and 352 output tokens the paired counts below refer to the same 71 tasks. Each of these five routes had the same set of successful task identities across all five budgets.

| First route | Second route | Both correct | First only | Second only | Neither correct |
| --- | --- | ---: | ---: | ---: | ---: |
| `qwen2.5:32b` | `qwen2.5vl:32b` | 64 | 2 | 2 | 3 |
| `qwen2.5:32b` | `qwen2.5:14b` | 61 | 5 | 2 | 3 |
| `qwen2.5-coder:3b` | `qwen2.5-coder:14b` | 47 | 8 | 8 | 8 |

Both 32B routes scored 330/355 with zero format failures. A retry triggered by malformed output could recover none of their errors. Choosing correctly between two well-formed alternatives requires a verifier. Simply counting the union of successes would give the selector access to the answer key. The two coder routes each scored 275/355, with 1.73 and 7.27 summed minutes respectively under concurrent load. Use these observations to choose development comparisons. Measure the effect on new families under the same conditions.

The 1.5B Qwen2 Math route had 355 malformed answers. The 7B route solved 165 tasks and had five malformed answers. From the smallest to the next budget Phi 3 3.8B went from 27 to 22 correct and Phi 4 Mini 3.8B went from 32 to 33. A universal increase in token limits would lose some existing successes.

### Workbook eligibility in LocalGPT 8.4.3

Offline replay of the 320 terminal stock cases found 99 ACORN envelopes. The new typed checks would stop 34 before approval. Of 65 eligible for review, 43 were exact and 22 still contained incorrect answers. All 43 exact results survived. This replay used the proposed worksheet names with no operator override and sent no requests to PublisherStudio.

### Additional attempts and answer recovery

A separate read at 02:46:55 UTC covered 22,763 completed cases and 22,891 calls. The initial attempts solved 11,779 cases. Final attempts solved 11,780. All 128 retries followed a repetition stop. The second attempt recovered one correct answer, returned 14 wrong answers, timed out once and stopped for repetition 112 times. Together these additional calls accounted for 2,291.287 seconds of recorded attempt time.

In the completed workbook run, 43 of 320 were correct on the first attempt and the same 43 were correct at the end. Five additional calls consumed 104.289 seconds. Three returned wrong answers and two stopped for repetition again.

These observations describe recovery under the existing policy. A trial of guided repair or a change of route needs an independent comparison with the same available budget. The direct cases include no proof of a workbook delivery or an ordinary learned decision.

### Candidate packaging checkpoint

[LocalGPT release verification 48974047641](https://github.com/Michi0403/LocalGPT/actions/runs/48974047641) passed all three jobs on `4cc938eb`. GitHub returned the documentation and verification artifacts for Linux x64, Windows x64 setup and application, and unsigned Apple silicon DMG and PKG. This check covers LocalGPT only. Installed candidate checks, release signing and media acceptance remain open.

## Mac and RTX comparisons and direct workbook proposals

Of 160 routes with both stock cases scored, 7 solved both, 29 solved one and 124 solved neither. Each movement total also includes any route with only that case completed.

| Movement | Exact | Scored |
| --- | ---: | ---: |
| Incoming | 11 | 160 |
| Outgoing | 32 | 160 |

The first three outcome columns come from the separate Mac and RTX runs with matching prompts and requested limits. The last two columns come from the direct workbook run. An operational pass covers only the identity response. [Matched model digests and independent checks](VALIDATION-20261212-ARM64-RENEWAL.md#completed-mac-comparison-and-matched-rtx-routes) explain how the rows were reconciled.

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
| Mac | `qwen3:14b` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `qwen3:30b` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `qwen3:32b` | Correct | Operational pass | Correct | Invalid format | Exact |
| Mac | `qwen3:4b` | WrongAnswer | Operational pass | Correct | Invalid format | Invalid format |
| Mac | `qwen3:8b` | Correct | Operational pass | Correct | Wrong content | Exact |
| Mac | `qwen:0.5b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `qwen:1.8b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Wrong content |
| Mac | `qwen:14b` | Correct | Operational pass | WrongAnswer | Wrong content | Invalid format |
| Mac | `qwen:32b` | Correct | Operational pass | WrongAnswer | Exact | Wrong content |
| Mac | `qwen:4b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `qwen:7b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Wrong content |
| Mac | `qwq:32b` | Correct | Operational pass | Correct | Invalid format | ProviderHttpFailure |
| Mac | `shieldgemma:27b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer | Invalid format | Invalid format |
| Mac | `shieldgemma:2b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer | Invalid format | Invalid format |
| Mac | `shieldgemma:9b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer | Invalid format | Invalid format |
| Mac | `tinyllama:1.1b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Invalid format |
| Mac | `translategemma:12b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| Mac | `translategemma:27b` | Correct | Operational pass | Correct | Exact | Exact |
| Mac | `translategemma:4b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| RTX | `codegemma:2b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer | Invalid format | Invalid format |
| RTX | `codegemma:7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| RTX | `codex-nuts-gguf-base:all57` | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure |
| RTX | `codex-nuts-gguf-lora:all57` | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure |
| RTX | `codex-nuts-rtx-20261210:base` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Wrong content |
| RTX | `codex-nuts-rtx-20261210:lora` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `deepscaler:1.5b` | Correct | Operational pass | WrongAnswer | Invalid format | Wrong content |
| RTX | `deepseek-coder-v2:16b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| RTX | `deepseek-coder:6.7b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `deepseek-ocr:3b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `deepseek-r1:1.5b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `deepseek-r1:14b` | Correct | Operational pass | Correct | Wrong content | Exact |
| RTX | `deepseek-r1:7b` | Correct | Operational pass | WrongAnswer | Invalid format | Wrong content |
| RTX | `deepseek-r1:8b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `deepseek-v2:16b` | Correct | Operational pass | WrongAnswer | Wrong content | Invalid format |
| RTX | `dolphin3:8b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `gemma3:12b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| RTX | `gemma3:1b` | WrongAnswer | Operational pass | WrongAnswer | Wrong content | Wrong content |
| RTX | `gemma3:270m` | WrongAnswer | Operational pass | WrongAnswer | Wrong content | Wrong content |
| RTX | `gemma3:27b` | Correct | Operational pass | Correct | Exact | Wrong content |
| RTX | `gemma3:4b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| RTX | `gemma4:12b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `gemma4:26b` | Correct | Operational pass | Correct | Invalid format | Exact |
| RTX | `gemma4:e2b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| RTX | `gemma4:e4b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| RTX | `gpt-oss:20b` | Correct | Operational pass | Correct | Wrong content | Exact |
| RTX | `lfm3:1.7b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `llama-guard3:1b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer | Invalid format | Invalid format |
| RTX | `llama-guard3:8b` | WrongAnswer | ResponseCriteriaUnmet | WrongAnswer | Invalid format | Invalid format |
| RTX | `llama2-uncensored:7b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `llama2:13b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `llama2:7b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `llama3.1:8b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `llama3.2-vision:11b` | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure | ProviderHttpFailure |
| RTX | `llama3.2:1b` | WrongAnswer | Operational pass | WrongAnswer | Wrong content | Invalid format |
| RTX | `llama3.2:3b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `llama3:8b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| RTX | `openthinker:7b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `phi3:14b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| RTX | `phi3:3.8b` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `phi4-mini-reasoning:latest` | Correct | Operational pass | WrongAnswer | Invalid format | Invalid format |
| RTX | `qwen2.5-coder:0.5b` | Correct | Operational pass | Correct | Wrong content | Invalid format |
| RTX | `qwen2.5-coder:1.5b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `qwen2.5-coder:3b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| RTX | `qwen2.5-coder:7b` | Correct | Operational pass | Correct | Wrong content | Exact |
| RTX | `qwen2.5:0.5b` | WrongAnswer | Operational pass | WrongAnswer | Wrong content | Wrong content |
| RTX | `qwen2.5:1.5b` | WrongAnswer | Operational pass | Correct | Wrong content | Invalid format |
| RTX | `qwen3-coder:30b` | Correct | Operational pass | Correct | Exact | Exact |
| RTX | `qwen3-vl:2b` | WrongAnswer | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `qwen3-vl:4b` | Correct | Operational pass | Correct | Invalid format | Exact |
| RTX | `qwen3-vl:8b` | WrongAnswer | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `qwen3.5:0.8b` | WrongAnswer | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `qwen3.5:2b` | WrongAnswer | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `qwen3.5:4b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `qwen3.5:9b` | Correct | Operational pass | Correct | Invalid format | Invalid format |
| RTX | `qwen3:0.6b` | Correct | Operational pass | WrongAnswer | Wrong content | Wrong content |
| RTX | `qwen3:1.7b` | Correct | Operational pass | Correct | Wrong content | Wrong content |
| RTX | `qwen3:14b` | Correct | Operational pass | Correct | Wrong content | Exact |
| RTX | `qwen3:4b` | Correct | Operational pass | Correct | Invalid format | Exact |
| RTX | `qwen3:8b` | Correct | Operational pass | Correct | Wrong content | Exact |
| RTX | `tinyllama:1.1b` | WrongAnswer | Operational pass | WrongAnswer | Invalid format | Invalid format |
