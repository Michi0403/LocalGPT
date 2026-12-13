# NUTS planning failures and Council recovery

December 13, 2026 on macOS arm64. [8.5.5](https://github.com/Michi0403/LocalGPT/commit/0ea2aae719581b321f2dede14b1ce8cf7abb4e5b) added protected terminal planning evidence. The [coordinator and arithmetic checks](https://github.com/Michi0403/LocalGPT/commit/c9c928e2ecd8315e8f9444bb7e5dec5cea6f1abe) exercised it outside the journal fixture. A further retry control exposed a problem. [8.5.6](https://github.com/Michi0403/LocalGPT/commit/3f10768b9f64fe7597e58ae63a10d02b53cd296a) fixes it. Use 8.5.6 or later for a fresh approved comparison. No installed policy or task was changed.

## What qualifies as a failure

The [planner](../../src/LocalGPT/Services/MultiModelCouncilService.FileWork.cs) can report a stop before it calls the draft gateway. It needs one selected author and planner role and an exhausted budget. The local validator or an identified provider failure must explain every attempt. The last rejection determines the disposition. The [terminal observer](../../src/LocalGPT/Services/NutsNeuralPolicyService.CouncilTerminal.cs) requires consent, a current approved `guest-revision-v2` freeze, a protected selection and first request, matching scope and time, and no outstanding review, deferred operation, draft or guest claim. It records a protected receipt once. The [audit](../../src/LocalGPT/Services/NutsNeuralPolicyService.GuestEvidence.cs) checks it again at assessment.

| Confirmed outcome | Delivery | Verified completions | Actions |
| --- | --- | ---: | ---: |
| Rejected manifests through the final planner attempt | Exhausted | 0 | 1 |
| Final planner transport failure | Failed | 0 | 1 |
| Final planner timeout | TimedOut | 0 | 1 |

A Council counts once. Inspection keeps the planner attempt count and wall time through the end of the Council. The receipt cannot create a guest stdout grade or authorize a revision. A cancelled request, absent response, conflicting source or invalid proof cannot fill a missing slot. Both three-strategy protocols remain evaluation only.

## Retry regression

The [coordinator test](../../tests/OneWireInteraction/CouncilPlanningOutcome.cs) loads the shipped compiler configuration in a disposable application, assigns the same test role to planning and generation, and exercises the file workflow, phase dispatcher, model participant and local manifest check. It uses a test selection marker, a scripted host health decision and an in-process HTTP handler. It never contacts a model, invokes a tool or submits a draft.

Two rejected manifests, two 503 replies and two 504 replies produced the three expected outcomes with retries declined. Without the trial marker the same rejected manifests produced no trial stop. When host recovery allowed one retry per failed 503, **8.5.5 sent four requests, reported two attempts and requested automatic tools on the two retries**. No real tools were available. The recovery path had inherited optional defaults and returned only the last step.

On 8.5.6 the same two planner rounds with a retry each produced four attempts for both 503 and 504. All requests kept automatic tools off. A separate limited phase kept its single allowed function on both calls. The governed system messages kept the selected route hidden. The original request determines the comparison input even when a retry uses different instructions. A retry without an attributable first failure cannot complete the stop. Previously issued receipts remain unchanged.

## Independent comparison

The [journal fixture](../../tests/NutsNeural/PlanningStopFixture.cs) exercises participant receipts, the attempt collector, controlled terminal signals and the real approval and assessment services against isolated test databases. Each synthetic plan reserved 50 assessment families, one mandatory control, three repetitions and three arms. It issued 456 fixture guest results and one complete block of three Council stops. In 8.5.6 the fixed arm in that block retried both failed calls with changed input. The first transmissions matched. Tests also covered missing consent, a pending human request, queued and executing deferred work, repeated submission, modified proofs and planning inputs, later source conflicts, restart and rollback.

| Test | 8.5.5 | 8.5.6 |
| --- | ---: | ---: |
| Observed synthetic slots | 459 | 459 |
| Ordinary, fixed, learned planning attempts in the stopped block | 2, 2, 2 | 2, 4, 2 |
| Total actions per arm, including controls | 305 | 305 |
| Synthetic assessment passes by arm | 0, 0, 149 | 0, 0, 149 |
| Changed learned decisions against fixed | 150 | 150 |
| Incomplete native block, observed slots | 3 | 3 |
| Native elapsed milliseconds, ordinary, fixed, learned | 165, 696, 328 | 336, 505, 498 |

The synthetic positive control deliberately favors the learned strategy. It exercises arithmetic only. Each native block used fixture Council selections and source commits, scripted revision proposals and five actual Hyperlight Python executions. The first check failed in all arms. The fixed revision remained wrong and the scripted learned revision passed. Actual action counts were 2, 4 and 4. With only three of 459 slots, the .NET reader returned exit code 1 and emitted no gains. No ordinary three-arm model cohort or learned improvement was established.

The [independent Python calculation](../../tests/Test-NutsStrategyReplay.ps1) reconstructed each plan and ordered evidence digest without calling the .NET evaluators. It checked coverage, controls, effort, matched decisions, family means, simultaneous intervals and threshold decisions against the CLI report. Both full and incomplete exports agreed for each version. Fifteen changed reports or pins were refused. Additional controls covered a failed mandatory control, identical decisions, an unmeasured slot, a fixed win, a fixed loss and reordered evidence. These checks cover arithmetic and export integrity. Independent task design and authentic operator approvals are still required.

| Fixture | Plan SHA-256 | Evidence SHA-256 |
| --- | --- | --- |
| 8.5.5 synthetic | `a919f03351e52d6c964d96214135e92ed9f7a916b4b24af5c3b181a6574e15db` | `e26ad51398d09cf0204d7ecc3fa72d84e9ff18b536af5842410750cca8a853f8` |
| 8.5.5 native | `9823c9b17c170bf826b964ba0b5561b8ea27e631172f42a2b987db92917fb0fa` | `cd3a4bea60619582ccd075ca5e86a15ddf9be88361cf6b4cd39459657e27ebd6` |
| 8.5.6 synthetic | `14fa004fba65ca9fa06fb1d63ffb3e8904b94f3855c35cc4c84ce2336498d6f1` | `b66ab16e3c6b261d50e6bb101a16dcc7760944333494b3a306251c4a8d21415a` |
| 8.5.6 native | `92fad044f29edce89f994cbf02935aaa928e78e359ffc408521a83420d6571f2` | `b3f565974bb8cb0adbd76d67476eef573fa74bc1b679a29bb8f4236850e780c4` |

## Reproducing the checks

Use the [disposable guest setup](VALIDATION-20261213-NUTS-GUEST-EVIDENCE.md#running-the-focused-tests) with a new directory, the matching packaged runtime, and Release builds of NutsTransfer and OneWireInteraction. Run the following in the isolated shell with `HOME` and `CFFIXED_USER_HOME` set to the absolute fixture path. Each run creates new IDs, times and pins.

```sh
dotnet "$fixture/suite/NutsNeural.dll" --strategy-stops "$fixture/full"
dotnet "$fixture/suite/NutsNeural.dll" --native-guest-strategies-v2 "$fixture/native"
LocalGptDatabase__Path="$fixture/qa.db" dotnet tests/OneWireInteraction/bin/Release/net10.0/OneWireInteraction.dll --planning-outcome "$fixture"
```

For each trial set `pages` to the corresponding export directory and keep the printed fixture pins separately. For operator data preserve the **freeze** and **assess** approval digests independently. Use the original field order and simple ASCII family identifiers for the independent byte reconstruction. The report belongs outside the page directory. An incomplete report can reproduce correctly.

```sh
code=0
dotnet tests/NutsTransfer/bin/Release/net10.0/NutsTransfer.dll --strategy-pages "$pages" "$planPin" "$evidencePin" > "$fixture/report.json" || code=$?
test "$code" -le 1 || exit "$code"
pwsh -NoProfile -File tests/Test-NutsStrategyReplay.ps1 -Directory "$pages" -PlanSha256 "$planPin" -EvidenceSha256 "$evidencePin" -Report "$fixture/report.json"
```

## Regression coverage and limits

Both Release builds passed locally with four existing nullable warnings. Both passed the 306-slot author and planner comparisons, 459-slot guest-only control, mixed runtime rejection, pending and late cases, 25 paired and 45 three-strategy checks, prospective manifest validation and 23 evidence scoring checks. The loopback harness passed 40 context controls including seven requests. Council learning, fault recovery, large function catalog, eight native Hyperlight outcomes and two restart controls passed. Six additional native guest runs covered original grades, separate repair and a three-observation disposable fit and reload. The Council revision check retained the original failure after restart.

PublisherStudio 5.3.3 created and reopened the native workbook. All eight paired workbook variants and the separate Goal recovery checks passed. The [video handoff](VALIDATION-20261213-GRAFT-VIDEO-HANDOFF.md) again preserved both archived MP4s and their deployment identities before and after restart. The [motion replay](VALIDATION-20261213-GRAFT-MOTION.md) still found zero target frames. The [Whisper comparison](VALIDATION-20261213-GRAFT-WHISPER-RELOAD.md) reproduced five errors over 26 words in each arm. Each new disposable [MLX training check](VALIDATION-20261213-GRAFT-MLX-RELOAD.md) reproduced losses of 3.0777806 and 2.7133021 with an independent CPU calculation, ten altered receipt controls and ten scorer tests. No deployed model improved on this evidence.

## Next terminal boundary

The [draft loop](../../src/LocalGPT/Services/MultiModelCouncilService.FileWork.cs) can return incomplete after an accepted draft. A missing path may still have recoverable assignments, a pending inspection, a recovery pass or an approval outstanding. First test one assigned file with a known exhausted author budget, no committed file and a durable draft identity. Distinguish that case from deferred work, cancellation, a recoverable partial draft and a late commit. Bind the input, chosen route, draft revision, actual attempts and closure to the approved trial. Preserve the draft for recovery and refuse ambiguous evidence. Keep historical evaluator semantics separate. Then qualify the [planned comparison](VALIDATION-20261213-NUTS-STRATEGY-TRIAL.md#planning-a-real-trial) against new independent families with the operator's approved route revisions and budgets.
