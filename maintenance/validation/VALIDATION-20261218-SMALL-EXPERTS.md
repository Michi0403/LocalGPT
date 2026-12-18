# Can Taco select a small expert from NUTS results?

**Keep selection manual for now.** The models cover different tasks, but choosing an expert from a single related example did not improve the score on held-out examples. This analysis replays saved answers. It does not measure a joint Council run, browser GGUFs, latency or a newly trained neural MoE.

## What the smaller models cover

Each task counts once. A model must pass on its first attempt at all five settings. A group covers a task when at least one member meets that entire requirement. The selector can see every answer in this first table, so the numbers describe potential coverage.

| Host | Limit per model | Best single model out of 71 | Small group | Covered out of 71 |
| --- | --- | --- | --- | ---: |
| M1 Max | 2B | lfm3:1.7b · 46 | lfm3:1.7b, qwen2.5-coder:1.5b, qwen3:1.7b | 61 |
| RTX 3060 | 2B | lfm3:1.7b · 58 | lfm3:1.7b, qwen2.5:1.5b, qwen3:1.7b | 64 |
| RX 7900 XTX | 2B | qwen2.5-coder:1.5b · 37 | qwen2.5-coder:1.5b, qwen2.5:1.5b, qwen3:1.7b | 55 |
| M1 Max | 4B | qwen3:4b · 58 | qwen3:4b, qwen2.5-coder:3b | 68 |
| RTX 3060 | 4B | lfm3:1.7b · 58 | qwen3:4b, qwen2.5-coder:3b | 68 |
| RX 7900 XTX | 4B | qwen3:4b · 59 | deepseek-r1:1.5b, qwen2.5:1.5b, qwen3:4b | 66 |

On the Mac, Qwen3 uniquely covered 13 tasks in the pair and Qwen2.5 Coder uniquely covered 10. Both missed game engine extension 1, PowerShell build 2 and release orchestration 2. The RTX pair missed those same three. The RX sample lacks the 3B Coder, so these rows cannot rank hardware.

## Can the selector predict the next answer?

Use the 33 task families with numbered examples 1 and 2. Hold out example 2 in every family, then reverse the split. Exclude the five unpaired tasks. Refit the single model and the group using only the visible side of each split. Within the selected group, prefer an expert that passed the visible example in that family. Break ties by total visible passes, then smaller nominal size, then model name. When no expert passed the visible example, use the same tie breakers across the group.

Each cell gives **routed / single** passes out of 33. The two directions reuse the same families.

| Host | Limit | Predict example 2 | Predict example 1 |
| --- | --- | ---: | ---: |
| M1 Max | 2B | 21 / 21 | 19 / 21 |
| RTX 3060 | 2B | 24 / 27 | 26 / 27 |
| RX 7900 XTX | 2B | 14 / 14 | 16 / 16 |
| M1 Max | 4B | 25 / 25 | 25 / 25 |
| RTX 3060 | 4B | 27 / 27 | 26 / 27 |
| RX 7900 XTX | 4B | 26 / 27 | 27 / 29 |

## Evidence and limits

Use the task names and five context/output pairs in the [Council snapshot](../../public-results/council-results.json). For Mac and RTX, use the original 56,800 task records, grouped by host, model, task and distinct requested setting. Require a completed, correct first attempt, one attempt in total, successful result and correct NUTS answer. The public aggregates alone cannot reconstruct those two hosts. For RX use the published calibration rows without recovery and require `00000` for the whole task.

Use explicit numeric B or M tags for size. The 4B pools have 41 Mac, 26 RTX and 10 RX candidates. Search every set of one to three eligible models, maximizing covered visible tasks, then minimizing total nominal size. Resolve remaining ties by fewer models then ordinal model names. The labels describe parameter counts, not measured memory requirements.

Before enabling automatic routing, collect more independent examples per family and test a second expert only after an objective check fails. For example, validate the proposed tool name and argument schema without executing the tool. A weight-level MoE would require compatible model internals, training examples and a separate evaluation of the resulting checkpoint.
