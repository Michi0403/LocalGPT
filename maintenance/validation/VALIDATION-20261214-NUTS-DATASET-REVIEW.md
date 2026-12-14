# Review a proposed NUTS dataset before requesting training

**LocalGPT 8.7.9 · Bumbling Badger** is a test candidate. The [operator guide](../../docs/guide/chat-and-council.md#checking-a-dataset-before-training) describes the new read-only option in `localgpt.nuts.inspect`.

## What was measured

On December 14 the installed profile had ten observations, eight ordinary run consent records and zero graded observations. The [read-only inventory](../../tests/OneWireInteraction/LearningInventory.cs) found no committed program, guest training plan, guest verdict, scored workbook envelope, typed worksheet, balance outcome, workbook readback, policy or trial. There were no neural journal records or Council learning decisions. The direct provider calibration is a separate measurement. The installed profile has no dataset for this comparison yet.

The operator check loads the proposed evidence, reservations and historical splits from one deferred SQLite transaction. It runs the same scope, provenance, split and recipe checks as training. It returns counts and the digest of the ordered dataset. This leaves observations, approvals and policy unchanged. Approval is still required for training, which checks the inputs again. Equivalent wordings need human review. Two different prompt hashes alone cannot establish independence.

## Regressions and controls

| Check | Result |
| --- | --- |
| [Dataset inspection](../../tests/NutsNeural/DatasetReview.cs) | Reversing the selection produced the same digest and counts while another connection held SQLite's writer. Cancellation propagated. Disabled learning, duplicate records, missing validation flags, extra commands, unrecognized projects and an invalid recipe were rejected. |
| [Guest development and held-out tasks](../../tests/NutsNeural/Program.cs) | A changed guest receipt, reversed guest splits, a reserved family, historical overlap and mixed source contracts failed review. Valid ordinary and terminal-source fixtures matched the dataset digest produced by training. |
| Native Hyperlight | Six isolated Python guests per successful run. A separate repair left the first miss intact. A hit and three development runs followed. Approval in the disposable fixture produced the reviewed digest and current provenance after reload. The author and role inputs were fixtures. |
| [Workbook datasets](../../tests/CouncilLearning/WorkbookProposalReceipts.cs) | Envelope, typed-cell and original-balance datasets produced distinct candidates. Each digest matched its preview. Wrong evaluator and shared movements across splits were rejected. Delivery remained ungraded for the author. |
| Comparison and recovery | The author and planner trials passed. A change of runtime prevented qualification across 306 slots. The three-strategy fixture covered 456 guest receipts, 915 actions, draft exhaustion, incomplete work, late changes and rollback. |
| Paired application | Standard 1-Wire checks, four workbook profiles, both verification arrival orders and both signed interruption scenarios passed with [PublisherStudio 5.3.4](https://github.com/Michi0403/BlazorPublisher/commit/9b8d5591672bcc811d369ad805b6fd5d01d9b3b0). The inventory distinguished opted-out profiles and ungraded receiver evidence. |
| Other regressions | Direct continuation, writer exclusion, cancellation, host return, changed revision, missing pin, stale input and HTTP fault tests passed. The file exchange tests covered consent, concurrent use, restart, restoration, MLX and PEFT pairs, incompatible targets and lineage. |

The initial sandbox run could not query Apple's hypervisor availability and the HTTP fixture could not return its local 503. Both checks passed with the necessary host access and isolated test profiles. No installed model served these fixtures. No fixture contributes to the live benchmark, a learned policy or a public model score.

## Reproduce

The application built in Release with four nullable warnings and zero errors. Local documentation generation was disabled. The application and four dependent test outputs shared LocalGPT assembly SHA-256 `0870b99cc6a138c1d6c79a8dae87274b182eebe15fa1c44679b354767804c723`. Build the fixtures against that Release output.

```sh
for project in CouncilLearning NutsNeural OneWireInteraction NutsCaseAccounting LearningExchange
do
  dotnet build "tests/$project" -c Release -p:BuildProjectReferences=false -p:BuildLocalGptDocumentation=false
  dotnet "tests/$project/bin/Release/net10.0/$project.dll"
done
for mode in --planner-comparison --mixed-runtime --strategy-drafts
do
  dotnet tests/NutsNeural/bin/Release/net10.0/NutsNeural.dll "$mode"
done
pwsh -NoLogo -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher -IncludeStockReferences
pwsh -NoLogo -NoProfile -File tests/Test-SignedWorkbookOrder.ps1 -PublisherRoot ../BlazorPublisher
```

For native guests follow the [isolated Hyperlight procedure](VALIDATION-20261213-NUTS-GUEST-EVIDENCE.md#running-the-focused-tests). For a local profile, pass `--learning-counts` or `--learning-inventory` followed by the existing database path to OneWireInteraction. Neither mode launches the app or runs migrations. Keep the profile and all evidence local.

Next verify the same preview through the registered DX Functions UI and check how the operator can locate a missing prerequisite before assembling the dataset. Proceed to ordinary matched tasks only with the required consent, exact model revisions and independent evaluation families.
