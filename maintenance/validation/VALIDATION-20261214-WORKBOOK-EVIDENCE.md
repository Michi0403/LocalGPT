# LocalGPT 8.7.2 workbook evidence inspection

December 14, 2026 on Apple silicon. The receiver used PublisherStudio at [a00479cf](https://github.com/Michi0403/BlazorPublisher/commit/a00479cfd4e0f7a511d47f3a39ab3ec046564156). The test assemblies matched their respective Release application binaries.

## What was checked

The [inspection endpoint](../../docs/guide/chat-and-council.md#inspecting-a-completed-workbook) reads an existing completed goal. It acquires the goal lease and reads the saved checkpoint directly. The ordinary goal status path can reconcile pending work. Inspection skips reconciliation and never attributes an unassigned attempt.

The inspector rebuilds the proposed workbook, including the operator's worksheet name and any verified corrections. It compares the resulting decision and full payload with the recorded destination, protected sender proof, deferred invocation and run-scoped observations. The authored answer, selected model revision, check results, approved worksheet, returned XLSX and ungraded receiver observation have separate identities. The team observation cannot supply the author's grade.

The paired fixture created and reopened a native spreadsheet, then replayed the same operation. The sender used a captured review request and fixture dispatch in an isolated profile. It did not contact a live peer or grant an approval. A fresh service scope read the saved run. The controller action was called directly. The tests cover the service and result objects, without exercising the network listener or a live model.

| Sender input | Saved observations | Graded | Original balances matched | Corrected cells |
| --- | ---: | ---: | --- | ---: |
| Standard typed proposal | 4 | 2 | No check | 0 |
| Encoded proposal and exact worksheet name | 4 | 2 | No check | 0 |
| Correct stock movements | 5 | 3 | Yes | 0 |
| Revised stock movements | 5 | 3 | No | 3 |

All four opted-in cases returned HTTP 200 results. The four equivalent memory-disabled cases returned 404 and retained zero observations. All eight profiles had zero neural records and zero learning decisions. Repeated reads preserved the failed first balance verdict and a single ungraded team observation.

The 3,544-byte receiver XLSX had SHA-256 `1EE3B2BDFE462F43B44D7A284C2CC77F84C77B4D69744C605A31749A8AC0BF10`. Separate ZIP and XML inspection matched the returned bytes and checked the sheet name, 14 populated cells, two absences, literal formula-like text, whitespace, booleans, numeric types and the single SUM with a cached result of 20.

## Rejection and recovery

[Checkpoint controls](../../tests/OneWireInteraction/WorkbookEvidenceInspection.cs) use disposable copies and a ledger that throws on save. They cover pending work, withdrawn or absent memory permission, mismatched peer, project or run, changed answer, duplicate or superseded outcomes, changed dispatch, object, file, limit, missing attempt attribution and changed correction addresses. The standard and encoded tests also change the destination page independently of the approved cells.

In the isolated SQLite profile the tests changed one mapped field at a time with EF Core. They exercised a different operation, missing approval ID, modified payload, missing consent, conflicting receiver identity, graded or model-attributed delivery, altered first grade, different candidate and changed movements. Every change suppressed the result and restoring each value restored the original result. Cancellation propagated and the reserialized checkpoint stayed byte-identical.

## Cross-version replay

A separate local harness ran the compiled MVC endpoint in process against private copies of all eight [8.7.1 sender profiles](VALIDATION-20261214-MLX-COMPARISON.md#paired-workbook-evidence-on-corrected-binaries). It located the actual GET route, supplied the saved goal ID and examined the serialized response and cache headers. The four opted-in cases returned 200. Altering one byte in each copied protected sender proof gave 404. Restoring those bytes returned 200 with the identical projection. The four opted-out cases returned 404 twice. Every response specified `no-store`. The original and replayed goal files and delivery journals matched byte for byte. No network listener was started.

## Reproduction and limits

Build the app in Release with `BuildLocalGptDocumentation=false`. Build the OneWireInteraction, CouncilLearning, NutsNeural, NativeCouncilContext and NutsCaseAccounting harnesses against that output. Follow the [paired receiver and sender recipe](VALIDATION-20261213-PAIRED-WORKBOOK.md) with a fresh profile for each input and memory choice. Run `--workbook-goal-recovery` on a separate fresh profile for rejected worksheet, unreadable proof, wrong peer, operation and dispatch order controls.

The platform audit passed. The application build retained four existing nullable warnings. The final paired run had no EF Core row limiting warnings after ordering the bounded evidence query. CouncilLearning and NutsNeural exercised typed workbook checks, split isolation, consent, attribution, training and refusal of unsupported activation in test databases. NativeCouncilContext passed 40 context checks and route, attachment, consent and restart checks. NutsTransfer passed 45 synthetic strategy controls. LearningExchange passed package, consent, lineage, concurrency, archive and rollback tests.

The paired regression suite passed 15 cold EF Core review hosts, GRAFT Whisper Story reopen and duplicate replay, the offline SSH and SFTP approval, pin and transfer checks, and compiled NUTS scoring and recovery checks. The local offline training input harness passed seven dataset controls, one recipe control and three tokenizer vocabulary controls.

The direct continuation fixture exercised writer exclusion, cancellation, route and scenario drift, host loss, partial recovery, duplicate and stale rejection, child mapping, lost receipts, explicit operational retry and legacy parent protection. The loopback fault suite passed once the test host could open its temporary HTTP listener. The seeded image exchange test used the isolated Diffusers runtime. It produced distinct CPU pixels for the base, one adapter and two adapters and reproduced the single and base pixels on removal and rollback.

These results establish local inspection of a stored delivery. They do not measure learned policy improvement, authorize a training export or establish what is currently open in a remote editor. Independent three-strategy evaluation and installed paired acceptance remain open.
