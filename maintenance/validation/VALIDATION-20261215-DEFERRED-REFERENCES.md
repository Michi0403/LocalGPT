# Large workbook reservations and the deferred approval limit

December 15, after LocalGPT 8.8.2. See the [operator guide](../../docs/guide/chat-and-council.md#reserving-a-large-set-from-a-local-file) and the [original reservation checks](VALIDATION-20261215-WORKBOOK-RESERVATIONS.md).

## Reproduction and change

On `ad466062`, the local workbench preview accepted a 64,001-character reservation. Submission created one Human Collaboration card before the deferred queue rejected the parameters. EF Core found no corresponding queued action in the isolated profile.

Preview and invocation now check the same limit as the deferred queue before opening a review. The queue retains its own check. For larger sets, the operator can supply the original prepared family array in the local profile's `WorkbookReviews` directory and reference it by the reviewed digest. The public screening endpoint still uses the full family array. The operator-only reservation function derives the file name from the digest. It does not accept a path.

On first confirmed execution the handler reads the bounded file and verifies the raw SHA-256 before deserialization. The existing reservation transaction then checks the typed family array, current evidence, candidate and reconstructed comparison digest. Replay uses the protected reservation and still checks the complete original input. The file option is omitted from the stored representation of ordinary inline requests when false.

## Verification

The Release application built with four existing nullable warnings and zero errors. Local documentation regeneration and auxiliary runtime provisioning were disabled. Interaction, accounting, CouncilLearning and NutsNeural harnesses built against the same assembly.

```sh
pwsh -NoLogo -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher -IncludeStockReferences
pwsh -NoLogo -NoProfile -File tests/Test-SignedWorkbookOrder.ps1 -PublisherRoot ../BlazorPublisher
pwsh -NoLogo -NoProfile -File tests/Test-ManagedSsh.ps1
```

- In all four disposable paired profiles, exactly 64,000 characters passed preview. At 64,001 both preview and execution returned invalid parameters with no new card or deferred action.
- The 75,881-byte synthetic family array covered 250 assessments and one control. The full request was rejected. The compact workbench request used 998 or 999 characters and arrived unchanged in the pending queue. The original comparison still covered 2,259 planned runs.
- The workbench cards remained pending. Separate synthetic handler controls rejected missing, changed and linked files, mixed input modes and missing confirmation. A fresh service scope replayed the exact committed operation after the fixture archived its file. Changing the budget failed. No second reservation was written.
- Signed editor interruption and decline tests passed. The managed SSH fixture used an in-memory remote and verified confirmation, target changes, SFTP checksums and cancellation. The offline strategy evaluator, CouncilLearning and NutsNeural author, planner, mixed runtime and strategy draft controls passed.

No live approval, assignment, policy change, remote transfer or application installation was performed. The fixture establishes the queue and handler behavior separately. It supplies no measured model results.
