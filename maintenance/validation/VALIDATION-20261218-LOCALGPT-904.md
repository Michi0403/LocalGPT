# LocalGPT 9.0.4 development checks

The release freeze for 9.0.3 is commit `9884e4b8`. Changes after notarization belong to a new version. Resume incomplete uploads with the verified files for that version. Keep its commit, tag and notarized packages together.

## Low-parameter role coverage

Use [the public NUTS projection](../../public-results/council-results.json) through December 17, 2026. Compare the 20 complete RX routes on 71 tasks. Each task counts once if at least one selected route passed it first try at all five settings. Ignore incomplete recovery rows. Mac and RTX totals alone cannot identify task overlap.

| Selected models | Covered | Uncovered |
| --- | ---: | ---: |
| Qwen2.5 Coder 0.5B | 21 | 50 |
| Qwen2.5 1.5B and Qwen3 1.7B | 51 | 20 |
| The previous two with Qwen2.5 Coder 1.5B | 55 | 16 |
| Qwen3 4B | 59 | 12 |
| Qwen2.5 1.5B and Qwen3 4B | 65 | 6 |
| The previous two with Qwen3 1.7B | 66 | 5 |

For the 65-task pair, Qwen3 4B passed both initial setup cases. Qwen2.5 1.5B passed only the second. These are native measurements. Browser execution of this pair and a learned router were not tested. No browser-only combination in the snapshot demonstrates comparable coverage.

## How to repeat the checks

1. Open Install → Training studio → Small councils. Under Compare native specialists choose RX and select Qwen2.5 1.5B and Qwen3 4B. Expand the six gaps and each model's covered tasks.
2. In an isolated browser profile, save a compatible SmolLM2 GGUF. In Chat under Ask browser advisers, save a setup team, export it, review the reimport and load it in Training studio. Loading only changes the selection. Submit a public software question and inspect the response.
3. For a missed case, split the request into source lookup, a single output and a separate check. Use NUTS for the first attempt, ACORN for expected artifacts and ZERG for each execution attempt. Only prepare fine-tuning examples after reviewing repeated failures. Compare with held-out tasks on the target runtime.
4. Use the [two-model browser checks](../../build/taco-wasm/README.md) to verify OPFS, budgets, continued answers, file exchange and role isolation. A malformed recipe or missing digest must never cause execution.

Edge on Apple Silicon verified the two Qwen2.5 0.5B Q4_K_M imports, per-model evidence, Coder's 2,048 / 128 preset and an explicit switch to 256 after hitting the limit. The regular Instruct row has aggregate data only. It received no invented preset. The Ollama import test used a private empty library and confirmed both tags appeared as Q4_K_M. LM Studio was unavailable.
