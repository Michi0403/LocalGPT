# NUTS guest strategy trial in LocalGPT 8.5.4

[The 8.5.4 candidate](https://github.com/Michi0403/LocalGPT/commit/dbc7e40daf2d55880d3dd02b4c84412725b4aa57) adds the [three-strategy trial](../../docs/guide/chat-and-council.md#comparing-three-guest-strategies) to the protected guest workflow. It reached main by fast-forward. **A learned improvement has not been demonstrated.** The native check used scripted author responses. The complete comparison used synthetic outcomes. The installed direct benchmark supplies neither.

## Contract and attribution

In `guest-revision-v1`, each family and repetition receives one permutation of ordinary, fixed and learned routing. The ordinary arm stops at the original guest. Fixed routing uses the configured Council and permits one reviewed revision after a mismatch. Learned routing selects the author through the frozen neural revision and permits the same repair. A block must share the planning input and other assigned roles. The selected model, revision and conditional action identify a strategy decision. A different result with unchanged actions cannot by itself show a benefit of learning.

The [protected journal](VALIDATION-20261213-NUTS-GUEST-EVIDENCE.md) binds the Council choice, committed source and original guest. A valid revision must use the exact task, selected author and proposed source. Requesting the proposal and running it are separate operator actions. Changing a draft does not earn revision credit. The trial does not run reviews or repairs automatically. The comparison counts one initial Council, one guest, at most one author request and at most one revised guest. Its clock includes review time. It keeps first-attempt labels separate from the final task outcome. Identified timeouts and certain terminal execution failures count against delivery without becoming stdout training labels.

The [shared evaluator](../../src/LocalGPT/Services/NutsStrategyComparison.cs) checks the frozen contract and measurements. The [offline replay](VALIDATION-20261213-NUTS-STRATEGIES.md) recomputes both pins from the ordered export against separately held approval digests. It uses the same scoring implementation, so agreement checks transport and reconstruction. Independent ground truth and actual cohort selection are separate requirements. Three-strategy trials cannot activate a policy.

## Native three-arm block

On December 13 the [native fixture](../../tests/NutsNeural/GuestStrategyFixture.cs) used a disposable profile with test Council selections, committed sources and scripted author responses. The proposal service, five Hyperlight Python executions, typed measurements and protected journal were real. The original source failed all three checks. Only the learned arm was supplied a correct revision.

| Arm | First result | Revised result | Actions | Elapsed ms |
| --- | --- | --- | ---: | ---: |
| Ordinary | Incorrect | None | 2 | 165 |
| Fixed | Incorrect | Incorrect | 4 | 326 |
| Learned | Incorrect | Verified | 4 | 582 |

The test refused an unrelated task, a different model revision and a duplicate proposal. Restart retained the evidence. A changed revision invalidated its contribution. Rollback closed the trial. The approved fixture plan digest was `3afcfa422599647da75a1453d6a35941a77f5dcb73d096bd63112a9d3e9d4923` and the assessment digest was `bc6c57ce246f7653b6dc8b39b63be0841738f59e912750f5aadba6e4e86d16e2`. A separate process counted **3 of 459 slots**, returned exit code 1 and emitted no gain estimates. Timing here measures the fixture path with scripted responses.

## Complete controls and regressions

| Check | Result |
| --- | --- |
| Synthetic full comparison | All 459 slots across 50 assessment families, one control and three repetitions were exported in ten pages. External replay reconstructed 150 changed decisions and met the thresholds for the deliberately favorable fixture. No activation was possible. |
| Incomplete paths | A separate nine-slot test retained an overrun, different planning input and pending revision as distinct cases. Approval replay was stable. Missing approval, an invalid time limit, an unsupported sandbox and a lowered gain threshold were refused. |
| Scoring | 25 paired and 45 three-strategy controls passed, including altered page data, missing coverage, replaced pins and the interval boundary below. |
| Existing guest evidence | Both 306-slot author and planner controls passed. Mixing guest runtime identities blocked qualification. Six additional native guests covered original grades, separate repair and a three-observation disposable training fit with provenance reload. |
| Runtime and persistence | The Hyperlight outcome suite passed eight terminal cases and two restart controls. Council learning, function catalog, accounting, paired evidence checks, workbook recovery and all eight workbook variants passed. |
| Other training | A fresh managed [small MLX test](VALIDATION-20261213-GRAFT-MLX-RELOAD.md) reproduced the base and adapter losses of 3.0777806 and 2.7133021. Ten receipt mutations and ten scorer tests passed. [Whisper](VALIDATION-20261213-GRAFT-WHISPER-RELOAD.md) still made five errors over 26 reference words in each arm. The [free-running Qwen comparison](VALIDATION-20261213-GRAFT-QWEN-MLX.md#free-running-follow-up-on-december-13) had no exact answers. The [signed video replay](VALIDATION-20261213-GRAFT-VIDEO-HANDOFF.md) preserved both original files and their deployment identities. |

## Planning a real trial

The minimum of 50 independent assessment families gives a simultaneous interval half-width of 0.438. A measured ten-percentage-point gain would still include zero. The [boundary controls](../../tests/NutsTransfer/StrategyControls.cs) used ten repetitions to make an exact 0.10 gain representable for any number of families. Each arm passed the extra mandatory control. The ordinary and fixed arms passed five times per assessment family and the learned arm passed six times.

| Independent assessment families | Simultaneous half-width | Total synthetic slots | Result at 0.10 |
| ---: | ---: | ---: | --- |
| 957 | 0.100026 | 28,740 | Lower bound below zero |
| 958 | 0.099974 | 28,770 | All three lower bounds above zero |

Changing the decision digest for one learned win to the fixed arm's digest in the larger fixture dropped the attributable gain below 0.10. The evaluator rejected that comparison. These counts describe the interval at an observed gain. They do not estimate the probability of passing a future trial. Use separate development results to choose the horizon before reserving assessment families. No held-out family was dispatched here.

## Reproduction and remaining work

Use the [isolated native setup](VALIDATION-20261213-NUTS-GUEST-EVIDENCE.md) with the matching Hyperlight runtime, a new empty directory per export and the Release build of `tests/NutsTransfer`. In that setup, the following commands print the fixture approval digests. Use the resulting pages with the [replay command](VALIDATION-20261213-NUTS-STRATEGIES.md#protected-guest-trial-in-854).

```sh
dotnet "$fixture/suite/NutsNeural.dll" --strategy-limits
dotnet "$fixture/suite/NutsNeural.dll" --guest-strategies "$fixture/synthetic"
dotnet "$fixture/suite/NutsNeural.dll" --native-guest-strategies "$fixture/native"
```

A choice with no committed program or original measurement is currently unmeasured. The [Council orchestration](../../src/LocalGPT/Services/MultiModelCouncilService.RunOrchestration.cs) records explicit failures and caller cancellations in different paths. Next, bind explicit terminal failures before the first guest to the selected run, protected planning input and measured effort. Check consent, trial ID, action order and timing, and reject any conflicting guest claim. Keep pending approval, caller cancellation, interruption and unknown evidence distinct. Never infer a failure from the absence of a source file. Reject missing or replaced proof. Retain the original evaluator semantics for existing trials.

Reserve fresh independent families, exact model revisions and budgets before an approved trial with ordinary model calls. Neither fixture qualifies a revision for deployment or supplies reviewed installed experience.
