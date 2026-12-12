# Direct NUTS and workbook results

Snapshot from 2026-12-12 12:32 UTC. [Run identities, native Council evidence and release checks](VALIDATION-20261212-ARM64-RENEWAL.md) accompany these tables. The direct runs and native assessments have different provider paths and effective token budgets.

The tables count each completed route, profile and task once, using the final attempt’s verdict. In-progress files are excluded. The audit checks each task against its plan, rejects duplicate identities, then compares each gradable workbook object with the [predeclared answers](NUTS-ACORN-WORKBOOK-STOCK-V1.json). It checks the sheet name, row order, numeric cell values and SUM descriptor. A valid proposal still needs signed delivery, receiver verification and a successful reopen.

| Run | Scored / planned | Unfinished files | Outcomes |
| --- | ---: | ---: | --- |
| Full NUTS | 3,784 / 56,800 | 0 | 1457 Correct, 13 ProviderHttpFailure, 103 RepetitionStopped, 5 TimedOut, 2206 WrongAnswer |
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
| Mac | `gemma2:9b` | 139 | 95 | 0 | 0 | 0 | 234 |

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
| Mac | `gemma2:9b` | 25088 | 800 | 10 | 11 | 0 | 0 | 0 | 21 |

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
