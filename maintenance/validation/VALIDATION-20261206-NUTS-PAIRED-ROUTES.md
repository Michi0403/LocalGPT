# Paired NUTS routing and release checks · 6 December 2026

The development screen did not establish a route that beats the configured Council router. The neural policy remained inactive. The previous frozen neural comparison completed 306 Councils and found 75 exact guest outputs, with zero admissible functional measurements. The approved-context comparison remains a separate frozen experiment. [Neural trial](VALIDATION-20261206-NUTS-SOURCE-COUNCIL-TRIAL.md) · [Approved context](VALIDATION-20261206-NUTS-CONTEXTUAL-TRIAL.md) · [Routing transfer implementation and prior research](VALIDATION-20261206-NUTS-ROUTING-TRANSFER-RESEARCH.md)

## Paired development runs

The three plans fixed the task families, candidate model digests, guest stdout oracles, and budgets before dispatch. Ordinary production Council services and the Hyperlight Python guest ran in isolated profiles against LocalGPT `3507e7fd82bbf8bd4d69973f13ee5538367cb026`. Each guest required an admitted single committed source whose content hash matched the stored review and project revision. A zero-exit guest with a stdout discrepancy is an observed miss. A timed-out Council or a guest exit without a stdout verdict remains unmeasured on this endpoint.

| Plan | Families | Context and deadline per Council | Configured selections |
| --- | --- | --- | --- |
| Initial | Timber receipt rollup, signed inventory prefix | 12,000 tokens, 330 seconds, one parallel model | RX 7900 XTX 30B, M1 Max 14B |
| Expanded context | Chronological overlap, minimal checkout coins | 24,000 tokens, 330 seconds, one parallel model | RTX 3060 3B, RX 7900 XTX 30B |
| Parallel hardware | Reservation peak occupancy | 24,000 tokens, 540 seconds, up to four models | RX 7900 XTX 14B |

The initial plan includes the four responding hosts. The MacBook Neo endpoint was unavailable for this screen. The RTX 3060 served `qwen2.5-coder:3b`, the Steam Deck served `qwen2.5-coder:7B`, and RX 7900 XTX served both `qwen2.5-coder:14b` and `qwen3-coder:30b`. The M1 Max and RX 7900 XTX 14B routes advertised the same model digest. The machine receipt retains the full digest, plan hash, Council and guest IDs, source hash, expected and observed stdout hashes, and terminal state for every slot. [Machine receipt](VALIDATION-20261206-NUTS-PAIRED-ROUTES.receipts.json)

| Route | Councils | Exact stdout | Wrong stdout | Guest exit without a verdict | Council timeout | Completed without bound guest |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| RTX 3060 3B | 4 | 0 | 1 | 2 | 1 | 0 |
| M1 Max 14B | 4 | 0 | 0 | 0 | 4 | 0 |
| RX 7900 XTX 14B | 5 | 3 | 1 | 1 | 0 | 0 |
| RX 7900 XTX 30B | 2 | 1 | 0 | 0 | 1 | 0 |
| Steam Deck 7B | 2 | 0 | 1 | 0 | 1 | 0 |
| Configured router | 5 | 0 | 0 | 0 | 4 | 1 |

All 22 plan slots reached a terminal state. Ten hash-bound guests ran and seven yielded a stdout verdict, including four exact results. The final configured Council recorded a committed source. Its stored review ended after six author attempts and negative inspections from two distinct reviewers. The final draft had no file to bind to the guest. The experiment observed zero pairs with two guest verdicts. The fresh product-level frozen trial remains open.

All four configured timeouts ended before a first admission observation. Three of the four M1 runs had already recorded committed source by timeout. The 22 runs produced 16 positive first admission observations and zero negative ones. The wider context budget alone yielded zero paired verdicts. In the parallel-hardware screen, the configured router and candidate selected the same host and model revision for the source role, which gives the pair zero attributable route switches. Pinned development arms also narrowed the participant roster. The held-out comparator requires the same other-role assignments and prepared first planning request within each pair.

## Restart and approvals

Each isolated profile was opened in two different LocalGPT server processes. Both `/health` and `/` returned HTTP 200 on each boot. The sandbox service reopened six, three, and one guest receipts in the first, second, and third profiles respectively. Guest and scoped database evidence hashes matched across each restart. These checks cover receipt persistence. There was no qualifying active route to exercise in a post-restart ordinary Council.

Codex testing declined 11 scoped full-artifact requests, answered one guidance request, and cleared two older test-request copies in the expanded profile through their approval cards. All three profiles ended with zero pending requests. The source-only probes used the separately bound isolated Python guest. The corresponding decisions remained durable. No activation decision exists in any of the three isolated profiles.

## Routing research

The current evaluator captures first source-manifest admission before downstream source authoring. Its active scope contained 22 admitted positives and six negatives from prior runs. All six negatives belonged to the historical RTX 1.5B route outside this screen's five-route pool. The trainer needs both labels for the exact eligible scope and separate development families. Missing guest verdicts and Council timeouts stay unmeasured. Use observed in-roster admission failures for training and compare functional output independently of those training labels. Calibration on manifest admission alone cannot establish that the generated program runs correctly.

Use a small development panel in which the full configured Council reaches the evaluator in both arms. Record provider-stage completion and queue timing, reserve inference capacity for the configured control, and keep the scheduler, context budget, application binary and full roster fixed within each pair. The existing `source-planning-input-v1` mode then requires matching prepared input and fixed other roles. Count verified route switches separately, credit zero routing gain for same-route pairs, and bound the potential improvement before using fresh task families for the product comparison. Include the strongest fixed route at the same resource budget as a development diagnostic. M1 and RX 14B can also support a separate latency study with a shared quality floor and the same model digest. [FrugalGPT](https://arxiv.org/abs/2305.05176) · [RouteLLM](https://arxiv.org/abs/2406.18665)

The current ranker assigns a global score to each route identity. Task-conditioned features are justified if development data shows different routes consistently winning different families. Collect that evidence using only features available before dispatch. For a held-out claim, retain 50 unseen families plus the required negative control and three paired repetitions. At 50 families the current conservative bound subtracts roughly 38.4 percentage points from the observed family-average difference. Retain the existing practical and uncertainty thresholds. A qualifying result can proceed through activation approval and later ordinary use after application restart. The approved-context intervention keeps its own conditions and outcome oracle.

## Build and integration checks

The default Windows LocalGPT release build hit the WinUI path limit at 260 characters for two dependency projection DLLs. LocalGPT `ac0dc779` shortened the checkout-local Windows NuGet package leaf and taught the clean script both cache locations. The default cache configuration then passed the Windows release compile gate. LocalGPT used the existing `AllowMissingDevExpressLicense` switch on this host. PublisherStudio `2611284b` passed its Windows release compile gate. The fresh Windows x64 release binaries for LocalGPT 8.3.8 and PublisherStudio 5.2.9 each returned HTTP 200 on `/health` and `/` in disposable profiles.

Both apps cross-published self-contained hosts for Linux x64 and ARM64, macOS ARM64, and Windows ARM64 through the maintained publishing targets. ELF, Mach-O, and PE headers matched the requested architectures. This run exercised Windows x64 natively. Native Linux and macOS installer and startup verification remains open. The neural and planner comparison regressions, frozen manifest (51 families and 306 slots) and training-input checks passed. The training-input checks used an isolated Python environment with `tokenizers` installed. The Mac launcher source check and simulated notarization ordering passed. The pinned Windows, Linux and Mac prerequisite bundles came from the successful toolchain workflow. [GitHub toolchain run](https://github.com/Michi0403/LocalGPT/actions/runs/47680669792)

The maintained Windows x64 release scripts produced QA bundles for LocalGPT 8.3.8 with Setup 5.0.3 and PublisherStudio 5.2.9. Independent verification matched all 18 LocalGPT and 11 PublisherStudio checksum entries. Both app and setup ZIPs had canonical roots, safe relative paths, matching source and version markers, and all CRCs passed. App executables started directly from the sealed archives. Each returned HTTP 200 on `/health`, `/`, and `/help-docs/index.html`. The LocalGPT installer archive overlay test preserved the unrelated data sentinel.

The latest LocalGPT `main` (`aae06d1a`) and PublisherStudio `main` (`55b82ab8`) were merged into local integration revisions `4330561a` and `77bacb8e`. The LocalGPT merge used the release-validated 8.3.8 Pages archive to match the application version required by the Pages workflow. The archive is the sole tracked delta from its package inputs. PublisherStudio retained its checked-in 5.2.9 Pages snapshot when merging the incoming 5.2.8 archive, so its integrated tree matches the package inputs. Both post-merge PowerShell compatibility and fingerprint gates passed. LocalGPT also passed the repository PowerShell boundary gate and the cleanup preview included the shorter NuGet cache. The machine receipt identifies the tested inputs. This qualification record was added after packaging, so a definitive release requires a fresh build from its exact release revision. The GitHub branches and release versions remain at their prior state while CR10 is open.
