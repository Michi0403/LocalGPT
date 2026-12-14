# Signed workbook order control on December 14

LocalGPT 8.7.7 and [PublisherStudio 5.3.4 at db7b54ca](https://github.com/Michi0403/BlazorPublisher/commit/db7b54ca817e851b45d4b3d937029654ae77ae72) passed the paired test on macOS. The editor sent a protected request for two inventory rows in conflicting orders. The proposed worksheet remains on hold after a cold start. This is a regression check. It earns no assessment or refusal credit.

## What crossed the boundary

The [PublisherStudio fixture](https://github.com/Michi0403/BlazorPublisher/blob/db7b54ca817e851b45d4b3d937029654ae77ae72/tests/NativeDelivery/SignedWorkbookOrder.cs) registered an editor session and used the ordinary workbook request builder and Council envelope factory. It cleared the confirmation flag before signing. Two separate processes used temporary signing identities and paired with short-lived tickets. A private directory carried the public tickets and encrypted frame. The available Council capabilities and transport were simulated. No listener or installed profile was used.

The [LocalGPT fixture](../../tests/OneWireInteraction/SignedWorkbookOrder.cs) verified both changed correlation and changed confirmation were rejected. It authenticated the original frame and used the operation executor with a capture service at the Goal boundary. The team, peer, correlation, session, page, exact sheet name, movement rows, prompt and memory choices survived. The model response was a synthetic reversal of the two editor rows with correct quantities. The real workbook handoff recorded one failed balance check and kept the context and answer digests. Repeating the handoff created no second check or approval request.

Both peers revoked their temporary trust. A fresh LocalGPT process checked the archived frame digest and rejected the same frame under the revoked identity. It reloaded the original Goal, verified the stored proposal against the original digests and kept the review hold with no retry objective. The typed EF Core checks found no deferred invocation, learning observation or learning decision. No inference, delivery, remote deployment or policy change occurred.

## Other checks on the same applications

- The standard 1-Wire suite passed, including the seven signed memory combinations, three legacy checkpoint checks and trust renewal controls.
- All four [workbook qualification profiles](VALIDATION-20261214-STOCK-FAMILY-PREPARATION.md) passed with their independent reference checks. The separate workbook recovery fixture tested a protected file arriving before and after the matching dispatch. Either half alone left verification open. An unrelated peer, operation or damaged proof could not complete the Goal.
- The [review recovery suite](VALIDATION-20261213-COUNCIL-DECLINE-RECOVERY.md) passed 15 isolated process starts with EF Core readback. It covered interrupted actions and feedback, declined and consumed cards, and conflicting requests. The [revision check](../../src/LocalGPT/Services/HumanCollaborationService.cs) allows an explicit current-version edit to reopen an unconsumed decline under specific conditions. That review test uses its own synthetic source request. It does not establish a final refusal for the signed worksheet.

## Reproduce

Build the two web applications in Release first. With the checkouts beside one another, run these commands from LocalGPT. The paired test checks that each harness loaded the same application assembly as its Release output. Python 3.9 or later runs the isolated child processes.

```sh
dotnet build ../BlazorPublisher/tests/NativeDelivery -c Release -p:BuildProjectReferences=false
dotnet build tests/OneWireInteraction -c Release -p:BuildLocalGptDocumentation=false
pwsh -NoLogo -NoProfile -File tests/Test-SignedWorkbookOrder.ps1 -PublisherRoot ../BlazorPublisher
dotnet tests/OneWireInteraction/bin/Release/net10.0/OneWireInteraction.dll
pwsh -NoLogo -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher -IncludeStockReferences
pwsh -NoLogo -NoProfile -File tests/Test-CouncilReviewRecovery.ps1
```

LocalGPT compiled with four existing nullable warnings. Both fixture builds passed. The application assembly SHA-256 values in these test directories matched the local builds.

| Application | SHA-256 |
| --- | --- |
| LocalGPT | `9064b1f3e263edf88d54009a7c6bfd7a2fbb98770f3dccd001f3ad84506a0362` |
| PublisherStudio | `b19abf7516fa1e1e22bae586cc23abf27d657f3ce544775ee70c1c4e0b78897b` |

## Remaining evidence

Next exercise a consistent signed editor request up to the normal deferred review card. Check the exact operation, peer, session, proposal digest and decision version after restart. Test stale and duplicate decisions, a declined action arriving late and the distinction between an editable decline and a final outcome. Keep delivery disabled in the fixture. The installed path, independently reviewed task families, matched strategy budgets and the actual model revision after rollback and reapplication remain open.
