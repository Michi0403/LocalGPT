# LocalGPT 8.7.4 workbook qualification diagnostics

December 14, 2026 on Apple silicon. The receiver used PublisherStudio at [a00479cf](https://github.com/Michi0403/BlazorPublisher/commit/a00479cfd4e0f7a511d47f3a39ab3ec046564156).

## Scope

The [read-only check](../../docs/guide/chat-and-council.md#checking-workbook-candidates-before-a-trial) uses the recorded workbook candidate and the original typed EF Core observations. It verifies the exact scope, dataset and candidate hashes and the current source receipts. It screens both training and validation examples, previous selections, reserved trials, registered guest training and ordinary observations. The prospective check shares the three-strategy evaluator's minimum of 50 assessment families and maximum of 10,000 total families, with at least one separate refusal control. It does not estimate power or freeze assignments.

For a single completed goal, the service obtains the author and ungraded team evidence together from the [stored delivery check](VALIDATION-20261214-WORKBOOK-EVIDENCE.md). The caller supplies the task label and expected digests. The caller cannot supply a receipt, author, approval, decision or grade. The service excludes the inspected run from the ordinary observation search. A training example from that run remains disqualifying. The public response omits all prompts, labels, endpoint identities and payloads.

## Reproduction and results

Build the Release configurations of LocalGPT, OneWireInteraction, PublisherStudio and NativeDelivery. Run the following from the LocalGPT checkout with the paired checkout in the adjacent directory.

```powershell
pwsh -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher
```

The [fixture](../../tests/OneWireInteraction/WorkbookQualification.cs) created and replayed one native XLSX, then used four disposable sender profiles. Each profile added six synthetic balance observations in two separately trained candidates. One candidate had the actual fixture route revision and the other had a different author revision. Each profile contained four policy journal entries from these two training operations and zero learning decisions. The trainer refused each unconfirmed input before the simulated reviewer confirmation. No application profile or live approval was used for training.

| Original task | Memory | Reference result | Original balance | Corrected cells | Total observations |
| --- | --- | --- | --- | ---: | ---: |
| Correct | Enabled | WorksheetMatch | Correct | 0 | 11 |
| Revised | Enabled | WorksheetMatch | Incorrect | 3 | 11 |
| Correct | Disabled | Unverified | Withheld | — | 6 |
| Revised | Disabled | Unverified | Withheld | — | 6 |

The separate reference came from parsing the native file's XML without the LocalGPT verifier. Checks included 14 populated cells, two absent cells, typed booleans, leading zeros, exact whitespace, literal text beginning with an equals sign, quantities 18 and 2, the SUM range and its cached value 20. Both fresh receiver files had different byte hashes and the same typed worksheet SHA-256 `EDEEF1838AC9C0E22C5E0BE6D4731AAFBF15627C27EF23F7E9F3CC4A431BDDDA`. The test pins the typed reference independently of the sender result.

The controller and services ran in process. A further four-profile run located the POST action in the compiled MVC descriptors and used the MVC action invoker to bind a JSON request in each profile. The four responses were HTTP 200 with no-store caching, and the serialized fields matched the typed service report exactly. Both memory-disabled profiles returned `Unverified`. All four requests with an extra `userConfirmed` field returned HTTP 400. This exercised MVC binding and response filters without opening a network listener.

Fifty fresh synthetic assessment labels plus one refusal reached review. Missing controls and 49 assessment labels did not. Checks covered normalized labels, prompt and movement reuse, missing digests, repeated inputs, wrong evaluator, unknown revision, stale source movements, altered candidate and historical payloads, different model revision, changed inputs, wrong worksheet, delivery despite expected refusal, pending and failed checkpoints, unknown goal, memory opt-out and cancellation. The test compared the checkpoint, training journal and learning observations before and after the reads and after restoring deliberately corrupted disposable rows.

The eight original paired workbook variants also passed with zero policy records or decisions. Offline stock replay repeated the same 43 matches, 15 deterministic corrections and seven refusals among 65 eligible proposals with unchanged source checksums and direct grades. Release compilation passed with four existing nullable warnings. Regression coverage included 45 strategy checks, Council context and consent, workbook recovery and training-only restrictions, continuation after host loss, SSH and SFTP fixtures, Story recovery, portable learning exchange and seeded CPU image adapter removal and reapplication.

## Interpretation and next work

A match checks a particular supplied reference against a verified file. It cannot prove who chose the reference, when it was fixed, or whether the candidate ran. A failed checkpoint is a goal state only. Missing evidence and a failed goal cannot establish a correctly refused task. Local hashes cannot detect all paraphrases, exposures outside the profile or tasks in the direct benchmark. Exclude the [known calibration tasks](VALIDATION-20261214-ACORN-BALANCE-REPLAY.md) and review all proposed families separately.

Before any actual comparison, bind an independent reference and refusal rule to each new family, establish matched route sets and budgets, preserve the pre-execution approval and assignment, and verify the actual served policy and terminal outcome. Keep training-only enforcement in place. None of these diagnostics authorize dispatch, policy activation, installation or publication.
