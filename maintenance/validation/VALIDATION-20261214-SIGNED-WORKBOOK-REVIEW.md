# Signed workbook review across two restarts

On December 14 the paired macOS test used LocalGPT 8.7.7 and [PublisherStudio 5.3.4 at 9b8d5591](https://github.com/Michi0403/BlazorPublisher/commit/9b8d5591672bcc811d369ad805b6fd5d01d9b3b0). One editor sent two requests with the same inventory and different instructions. Both peers revoked trust after the exchange. No approval was granted and no document was created. These synthetic proposals earn no model score.

## What the reviewer saw

The [editor fixture](https://github.com/Michi0403/BlazorPublisher/blob/9b8d5591672bcc811d369ad805b6fd5d01d9b3b0/tests/NativeDelivery/SignedWorkbookOrder.cs) used separate encrypted, signed messages with confirmation disabled. The two requests shared a registered session, page, title, worksheet name and movements. The first request asked for the items in the opposite order from the signed rows. It stayed on hold through both restarts. The second matched those rows.

| Item | Opening | Added | Removed | Expected balance |
| --- | ---: | ---: | ---: | ---: |
| Acorn North | 16 | 5 | 3 | 18 |
| Chipmunk | 9 | 0 | 7 | 2 |

The second proposal used the correct order, quantities and a sum over B2 through B3. LocalGPT bound the exact worksheet name `Inventory & costs` before requesting review. The [test](../../tests/OneWireInteraction/SignedWorkbookReview.cs) checked that the card described four rows, the original editor, the page and the structured worksheet digest. It independently inspected the typed EF Core records and exact queued parameters. The original signed correlation belongs to the Goal. The approval correlation binds the function and parameter fingerprint. The Goal ID and Council run join the two records.

| Checkpoint | Expected and observed |
| --- | --- |
| First submission and retry | One approval at version 0, one pending action, zero execution attempts. |
| First restart | Both revoked frames rejected. The original pending review still matched the saved request. Two decline clicks on the same compiled card produced one decision at version 1 and one associated feedback request. |
| Second restart and delayed duplicate queue write | The same declined card, action, decision time, completion time and feedback identity survived. No approval was consumed. |

The Goal service reported pending before the decline and stopped afterward. Both states required review and produced no retry objective. There was no dispatch, verified workbook, learning observation, neural record or learning decision. The separate feedback request asks for guidance. It grants no permission.

## Reproduce

Use two adjacent Release builds and the [assembly checks from the first signed test](VALIDATION-20261214-SIGNED-WORKBOOK-ORDER.md#reproduce). The two fixture builds passed with zero warnings and errors. The runner compared both application assemblies against their local Release outputs. Their SHA-256 values matched the previous check.

```sh
dotnet build ../BlazorPublisher/tests/NativeDelivery -c Release -p:BuildProjectReferences=false
dotnet build tests/OneWireInteraction -c Release -p:BuildProjectReferences=false -p:BuildLocalGptDocumentation=false
pwsh -NoLogo -NoProfile -File tests/Test-SignedWorkbookOrder.ps1 -PublisherRoot ../BlazorPublisher
```

The standard 1-Wire suite, four workbook qualification profiles with independent stock references, both file and dispatch arrival orders and all 15 isolated Council review recovery hosts also passed. The paired test uses a simulated capability list, private file transport, a captured Goal request and synthetic answers. It exercises the real signed envelope, approval registry, review card, database and Goal observations. The tests started no inference or installed app.

## Interrupted first write

A second pair of disposable profiles exercised the [failure before the first queue write](../../tests/OneWireInteraction/SignedWorkbookInterruption.cs). A test observer interrupted EF Core while adding only the workbook action for this particular Council run. The signed Goal and pending card survived. The first cold process confirmed the missing action and a hold without a retry objective. It declined the original card twice, checked the single decision, reconstructed only the synthetic request and matched its parameters against the interrupted write's digest. The first delayed queue write closed immediately as declined. The second restart and duplicate write preserved the action ID, decision version, feedback ID and timestamps. Another editor session on the same run saw no action. The 15 separate review recovery hosts passed again.

The test supplies the delayed write. It does not establish automatic recovery of a missing action. Next inspect how the review UI explains an interrupted queue to the operator. Keep the order conflict and editable decline outside terminal refusal scoring. Independent task families and matched model comparisons remain open.
