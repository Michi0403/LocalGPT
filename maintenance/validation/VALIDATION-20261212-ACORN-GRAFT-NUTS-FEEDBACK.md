# ACORN, GRAFT and NUTS feedback checks

December 12, 2026 · Apple silicon · LocalGPT 8.4.1 candidate · development evidence

## What changed for users

The Council benchmark distinguishes invalid JSON from wrong content. Both remain failures. Opening a saved report reconstructs the distinction from unique matching task receipts in memory. Cases without reliable detail retain their general failure label. Provider failures, interruptions and missing evidence keep their own outcomes.

The training gap function exposes the format and content subsets of the existing capability gaps. A budget suggestion requires a measured pass on a previously malformed case, no lost passes and complete measurements for the same route, GPU setting, team and role. Ties in recovered count favor the smaller context and then the smaller output limit. Held-out results cannot supply these suggestions. Defaults, neural policies and training approvals do not change automatically.

ACORN accepts a single workbook JSON fence with case and whitespace variations. Empty fences, surrounding prose, ambiguous proposals and duplicate fields still fail. This check covers the proposal envelope only. The receiver must still validate the workbook, and a correct specialist answer can still be lost during synthesis.

GRAFT checks the Whisper split with the same word normalization used for scoring before loading model weights. Every transcript needs scorable words. Reload verification checks clip counts, reference totals, integer errors and the derived word error rate. The attempt records improvement, a tie or regression. This comparison alone leaves quality unqualified.

## Matched DeepSeek R1 8B results

The first three complete profiles of the [live direct run](VALIDATION-20261212-NUTS-DIRECT-RESULTS.md) used the same Mac route and the same 71 tasks with one attempt each. Each row is a separate profile. Times sum task durations.

| Context / visible output | Correct | Invalid format | Wrong content | Time | Calls at combined generation limit |
| --- | ---: | ---: | ---: | ---: | ---: |
| 2,048 / 128 | 4 | 67 | 0 | 81.2 min | 67 of 71 |
| 9,728 / 352 | 63 | 1 | 7 | 32.1 min | 1 of 71 |
| 17,408 / 576 | 63 | 1 | 7 | 33.8 min | 1 of 71 |

The two larger profiles had identical correctness and format verdicts for every task. All four initial successes survived. The middle profile solved 59 additional cases. The installed policy adds 2,048 thinking tokens. The smallest profile requested more combined generation tokens than its context before adding a prompt. Usage counts are aggregate observations without per-task IDs. They suggest budget pressure. The benchmark cannot isolate truncation, context, output, execution order or load.

The saved response preceding display already lacked a complete final JSON object in each of the 67 malformed cases. A second HTML decode restored none. Only one contained any parseable embedded object. Prose and arbitrary embedded objects stay ineligible. This finding does not address unrelated chat styling.

## Verification

The final Debug and Release builds and both .NET suites passed on macOS arm64 with SDK 10.0.404. Each build reported four nullable-reference warnings in unchanged code. Guest provisioning verified eight Hyperlight v0.19.1 guests and WABT. The regular Release build also merged 29 documentation parts with LocalGPT.ReleasePackaging and structurally verified 5,380 pages. The final recompile after the reviewer and report-loading changes omitted a second documentation render. The intermediate Pages archive is excluded from this source branch.

An offline replay projected the saved task ordinals, anonymized team and role groups, profile limits, timings and verdicts from run `56c10cd2-4ca3-45d4-9f26-a79bad3b602f`. The app's compiled assessment handled 213 verdicts across 34 team and role combinations. It identified 59 recovered cases across 33 combinations and suggested 9,728 / 352 in each. Removing the new annotations and rebuilding them from legacy flags produced identical role evidence. No owner records were rewritten. This replay used no new model calls.

The `NutsCaseAccounting` suite exercised stored results, the rendered audit, post-retry outcomes, interruption and recovery, rejection of incomplete comparisons, held-out exclusions and Whisper metric checks. It also checked 12 invalid independent reviews and one valid control. The historical 307 invalid responses and four timeouts across the earlier comparisons and workbook test remain unverified. Only new reviews can report the precise failed check.

The `CouncilLearning` suite exercised workbook parsing, attribution, consent, replay and fixture-based candidate training. All 14 speech regression tests passed with the managed Python interpreter. They cover split overlap, serving identity, revocation and cache separation using test doubles. These checks do not qualify a real trained revision.

## Remaining verification

Run fresh cases in counterbalanced order with stable host, route, model revision and task criteria. Vary context and visible output independently. Compare the fixed baseline with the approved learned policy and measure exact results and elapsed time. Track independent review, final synthesis and delivered workbook correctness separately.

The full NUTS run remained active during these checks. Real Whisper training, signed transcript receipt, PublisherStudio save, reopen and replay still need ordinary owner approval and verification. Image and video qualification remain separate. No learned improvement, activation or release approval follows from this report.
