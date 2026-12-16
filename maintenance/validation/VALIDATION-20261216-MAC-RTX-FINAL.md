# Mac and RTX NUTS calibration · final results

The frozen run started 11 December 2026 at 23:01 UTC and ended 16 December at 14:03 UTC. It took about 4 days and 15 hours. **All 56,800 planned positions have terminal records.** The 160 routes consist of 99 on the M1 Max and 61 on the RTX 3060. Each route covered 71 tasks at five paired context and output settings. These are calibration results. The same task appears more than once, and the model lists on the machines differ.

| Host | Final | Graded | Correct | Incorrect format | Wrong content | Ungraded |
|---|---:|---:|---:|---:|---:|---:|
| M1 Max | 35,145 | 34,871 | 18,943 | 5,941 | 9,987 | 274 |
| RTX 3060 | 21,655 | 20,525 | 9,506 | 4,483 | 6,536 | 1,130 |
| Both | 56,800 | 55,396 | 28,449 | 10,424 | 16,523 | 1,404 |

Of graded results, 51.36% passed. Across the whole plan, 50.09% have a verified correct result. The first figure describes answers we could grade. The second includes positions where we could not get a usable answer. Neither measures training gain.

## What remains unmeasured

- On the Mac, 256 generations stopped for repetition, 13 ended with HTTP errors and 5 timed out.
- On the RTX, 64 generations stopped for repetition and 1 had no answer. Three routes had 355 provider HTTP failures apiece. These are `codex-nuts-gguf-base:all57`, `codex-nuts-gguf-lora:all57` and `llama3.2-vision:11b`. Neither half of that base and adapter comparison produced a graded answer. Check serving and artifact identity before drawing conclusions about training. No cause was inferred from the status alone.

A final receipt closes a position. It does not imply a pass or authorize a retry. Keep the originals intact. Any approved repeat needs separate, linked evidence and must respect attempt limits. A different host or model revision belongs to a fresh comparison.

## What did a larger allowance change?

The table keeps the same model and task pairs at all five settings within each host. It excludes any pair missing a grade at even one setting. The two token quantities change together, so this cannot isolate the effect of thinking effort, context size or generation length.

| Context / output tokens | Mac correct out of 6,894 | RTX correct out of 4,095 |
|---|---:|---:|
| 2,048 / 128 | 3,742 | 1,779 |
| 9,728 / 352 | 3,789 | 1,906 |
| 17,408 / 576 | 3,802 | 1,932 |
| 25,088 / 800 | 3,802 | 1,936 |
| 32,768 / 1,024 | 3,791 | 1,948 |

On RTX, moving to the second setting gained 146 correct answers and lost 19. Of the gains, 128 had previously failed the format check. On Mac, the two middle-high settings tied. Increasing to the largest setting lost 26 successes and gained 15. Check individual models and latency before saving any preset.

There were 57,194 calls on final cases. The 394 comparable retries recovered 12 results and lost none, with about 2 hours 25 minutes of summed extra call time. These observations cannot establish what an untried retry would have done.

## Verification

The original 8.4.0 assessment reached its terminal report. Pinned 8.8.3 and 8.9.0 replay tools agreed byte for byte on the summary after matching plan, tasks and receipts. The private snapshot contains 56,800 task files, the plan and the report. No original prompts, generated replies, host addresses or model files are included here.

The [final public grid](https://github.com/Michi0403/LocalGPT/blob/267ddee82eb77e871a20da9501ff2824755de1ab/public-results/council-results.json) has SHA-256 `af8fe46c6565d247b249509c817f7f9e6beb61265644a44e9cd53cb49d66145a`. See the [interactive grid](https://localgptbymichi0403.legendarymichi.eu/#models) and [continuation guide](../../docs/guide/chat-and-council.md). The RX 7900 XTX is outside this plan.
