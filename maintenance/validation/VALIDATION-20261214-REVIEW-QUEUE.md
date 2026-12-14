# Council review queue visibility

LocalGPT 8.7.8 · Forgetful Ferret is a test candidate. The December 14 macOS check paired it with [PublisherStudio 5.3.4 at 9b8d5591](https://github.com/Michi0403/BlazorPublisher/commit/9b8d5591672bcc811d369ad805b6fd5d01d9b3b0). The [operator guide](../../docs/guide/chat-and-council.md#checking-whether-a-council-action-is-queued) describes how to recognize an interrupted save.

## What the card shows

| Pending source review or connected plugin action | Card in Chat and Approvals & team |
| --- | --- |
| The card survived a restart without its action | No action queued yet. The operator is warned that a decision can apply later. |
| A matching action is waiting and has never started | Action queued. The decision is still pending. |
| The run, correlation, function, status or execution history disagrees | Check the action before approving. |
| Resolved card, feedback request or unrelated action | No queue note. |

The EF Core snapshot joins the unique approval ID and reads queue flags alongside the untracked card. It leaves action parameters in the database. The note reports linkage and pending state only. It cannot certify the payload, authorize execution or verify a delivery. A second refresh follows a committed action insert. An older response cannot replace a newer snapshot on the same panel.

## Local verification

- The application built in Release with four nullable warnings and zero errors. The test host built with zero warnings and errors. The fixture and application assembly SHA-256 matched at `91c6fc1bdcca656331192362aab5f5126dda4b52ec3c956f5bb6547f4093c529`. Documentation generation was disabled for the local build.
- [Eleven controls](../../tests/OneWireInteraction/ReviewQueuePresentation.cs) exercised the real EF Core query and rendered the compiled Razor card with Blazor's HTML renderer and substitutes for DevExpress layout controls. Both pending and full snapshots retained the expected message and decline control. Saved requests and their public JSON stayed unchanged. Equal timestamps, a three-card page and a cancelled read passed. This check covers the markup and data path. It leaves a live browser check for the installed candidate.
- The [signed scenarios](VALIDATION-20261214-SIGNED-WORKBOOK-REVIEW.md) retained the conflict hold. One profile found a pending workbook action after restart. The other found the card alone. A stale decline and a late queue write produced no delivery or learning credit. The [source review test](../../tests/OneWireInteraction/CouncilApprovalHandoff.cs) saw one notification after commit across the first insert and duplicate submission. All 15 cold hosts passed, including refused, consumed and conflicting decisions.
- Standard 1-Wire checks, four workbook qualification profiles with independent stock references and both arrival orders of the workbook proof and dispatch passed. The fixtures used disposable stores. No installed model, approval or policy was changed.

## Saved decisions after a delayed write

The saved form was cached by request ID alone. A refresh could display an older reason or reuse scope alongside a newer decision version. The editor now loads only when viewing saved decisions. A clean form follows the new version. A modified form keeps the draft visible for copying, blocks submission and offers an explicit reload. A late save or discard from a previous form cannot clear the current draft. The service continues to check the original version before writing.

The [signed interruption test](../../tests/OneWireInteraction/SignedWorkbookInterruption.cs) rendered the saved decline first with no action and then with a matching action closed without starting. An attempted action showed a different warning. A separate component check exercised two successive version changes, an intervening queue refresh, a stale save guard and a delayed discard. No approval was issued. These checks cover the compiled notice and editor methods outside a browser.

The follow-up Release application and host both used LocalGPT assembly SHA-256 `10302e2fad6a139c60d22fb199439869f0d74f98ba94b73d199d10519cfbe365`. The application build retained four nullable warnings and the host built without warnings. The full set of local checks above passed again.

## Reproduce

With both Release applications and the PublisherStudio NativeDelivery fixture built, run from the LocalGPT checkout.

```sh
dotnet build tests/OneWireInteraction -c Release -p:BuildProjectReferences=false -p:BuildLocalGptDocumentation=false
dotnet tests/OneWireInteraction/bin/Release/net10.0/OneWireInteraction.dll
pwsh -NoLogo -NoProfile -File tests/Test-SignedWorkbookOrder.ps1 -PublisherRoot ../BlazorPublisher
pwsh -NoLogo -NoProfile -File tests/Test-CouncilReviewRecovery.ps1
pwsh -NoLogo -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher -IncludeStockReferences
```

Continue with the [checkpoint](ACORN-ZERG-CHECKPOINT.md#next-actions). Check the open editor across a second browser session when the candidate can be tested interactively. Keep the live calibration independent from these synthetic checks.
