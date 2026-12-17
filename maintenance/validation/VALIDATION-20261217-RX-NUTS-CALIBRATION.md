# Radeon RX 7900 XTX direct NUTS calibration

Interim review through 01:14 UTC on December 17, 2026. Ten RX routes have finalized all 355 positions each. The 71 distinct calibration tasks run at five requested token settings per model. The closed Mac and RTX run contributes 56,800 positions, and the separate RX series brings the combined total to **60,350 final positions**, of which **58,944 are graded**.

| Host | Final positions |
| --- | ---: |
| Mac M1 Max | 35,145 |
| Windows RTX 3060 | 21,655 |
| Windows Radeon RX 7900 XTX | 3,550 |
| **Total** | **60,350** |

The original run has 1,404 ungraded positions. The RX series adds two. The combined count covers direct NUTS calibration and excludes the separate stock workbook, disposable probe, harder tasks, held-out tests and training. [Mac and RTX final validation](VALIDATION-20261216-MAC-RTX-FINAL.md)

## RX results by model

| Model | First try / 355 | Retry passes | Retry calls | Format failures | Wrong answers | Ungraded | Median / P95 (s) | Observed allocation |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| `qwen2.5-coder:14b` | 275 | 0 | 0 | 5 | 75 | 0 | 0.377 / 1.134 | All VRAM, all five settings sampled |
| `codegemma:7b` | 190 | 0 | 0 | 20 | 145 | 0 | 0.192 / 0.312 | All VRAM, context capped at 8192 |
| `qwen2.5-coder:1.5b` | 185 | 0 | 0 | 15 | 155 | 0 | 0.109 / 0.149 | All VRAM, all five settings sampled |
| `qwen2.5:1.5b` | 180 | 0 | 0 | 5 | 170 | 0 | 0.112 / 0.182 | All VRAM, all five settings sampled |
| `deepseek-coder:6.7b` | 135 | 0 | 0 | 20 | 200 | 0 | 0.166 / 0.383 | All VRAM, context capped at 16384 |
| `qwen2.5-coder:0.5b` | 105 | 0 | 0 | 5 | 245 | 0 | 0.064 / 0.106 | All VRAM at the two sampled settings |
| `qwen3:0.6b` | 93 | 0 | 0 | 15 | 247 | 0 | 0.799 / 1.933 | All VRAM, all five settings sampled |
| `deepscaler:1.5b` | 48 | 0 | 3 | 155 | 150 | 2 | 2.426 / 14.285 | All VRAM, all five settings sampled |
| `gemma3:1b` | 25 | 0 | 0 | 71 | 259 | 0 | 0.151 / 0.259 | All VRAM, all five settings sampled |
| `codegemma:2b` | 2 | 0 | 0 | 345 | 8 | 0 | 2.381 / 4.424 | All VRAM, context capped at 8192 |
| **Total** | **1,238** | **0** | **3** | **656** | **1,654** | **2** | | |

`qwen2.5-coder:14b` passed both Adaptive Model Benchmark Coverage Auditor tasks on the first attempt at all five settings. The scoreboard lets readers select any completed model, search by task or Council role and inspect each token setting. The JSON uses one five-digit outcome string per task. Each character indexes the `outcomes` array, in `tokenPairs` order. [Task-by-task outcomes](../../src/LocalGPT.Public/wwwroot/rx-nuts-calibration.json)

## Method and coverage

- The saved scenario matches the original 71-task file byte for byte. Its SHA-256 is `617640070647c09e8569eab2d1723697662e53533290f17d9aaa9c8f91c4cd19`. The requests use context/output token pairs 2048/128, 9728/352, 17408/576, 25088/800 and 32768/1024, temperature zero, zero reviewers and a 180-second call timeout. The application allows up to three subject sends per position. The grader accepts a JSON object with optional single code fence, rejects duplicate keys and compares each expected property with exact JSON equality. Receipt latency includes the position's application-level attempts. [NUTS limits](VALIDATION-20261215-NUTS-LIMITS.md)
- The reviewed set contains 3,550 unique final position receipts and zero uncertain deliveries. The approved disposable probe on Ollama 0.33.3 confirmed a successful native request and ROCm placement of 25 out of 25 GPU layers. Runtime samples for the ten routes reported all VRAM, with coverage and caps shown above. The effective historical thinking settings and model revision digests remain unverified. Local manifest digests were recorded. The direct scenario has no explicit per-profile thinking setting, and the requested output tokens can differ from the native budget where Ollama reserves thinking tokens. [Chat routes](VALIDATION-20261215-CHAT-ROUTES.md)
- The RX inventory contains 65 locally verified installed names, of which 59 occur in the historical roster and six are RX-only. A further 61 historical names were unavailable on the RX at inventory time. This snapshot records ten complete routes. A shared tag establishes historical name overlap. Any future CPU offload, missing revision or RX-only route must retain its own qualification in comparison reports.
- The private ledger and receipts remain on the RX machine. Continue through the normal LocalGPT flow, one eligible model at a time, and reconcile before refreshing this aggregate. AMD ACORN/ZERG training and held-out evaluation remain pending and require separate evidence. [ACORN and ZERG checkpoint](ACORN-ZERG-CHECKPOINT.md)
