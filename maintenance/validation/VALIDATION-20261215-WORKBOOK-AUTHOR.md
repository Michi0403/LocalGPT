# Checking a workbook against its original Council selection

December 15, after LocalGPT 8.8.2. See the [operator guide](../../docs/guide/chat-and-council.md#checking-workbook-candidates-before-a-trial) for the distinction between screening a new task and inspecting a delivered worksheet.

## Reproduction

The paired test saved an author and a reviewer selection through the Council service in an isolated profile. On `a66adde2`, checking that run's corrected workbook returned `PreviousObservation` for both a matching worksheet and a task label from the candidate's training set. The role assignments had masked both findings.

## Result

For an existing goal, LocalGPT first verifies the completed delivery and proposal. The journal check now distinguishes ordinary role selections in that run from earlier exposure. A recorded selection for the author scope must identify a single eligible route with the revision that produced the proposal. Missing role records remain supported for deliveries made without selection logging. Training overlap, reserved families and observations from other runs still block an independent comparison.

## Local verification

- The Release host built with four existing nullable warnings and zero errors. Local DocFX generation and auxiliary runtime provisioning were disabled. The interaction and related test projects built against the same host assembly.
- `pwsh -NoLogo -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher -IncludeStockReferences` passed. PublisherStudio created and replayed the native XLSX. Four isolated LocalGPT profiles covered correct and revised balances with memory saving on and off. The corrected sheet matched its independent reference while the original author retained the miss for three corrected cells.
- The EF Core controls changed the selected revision, eligible route, prompt, run identity and reservation independently. An additional run with the same prompt digest in different letter casing blocked reuse. Restoring the fixture returned the original result and the evidence digest stayed unchanged. Screening without a goal still rejected the observed prompt.
- The stock reference checks covered 50 generated worksheet references and a refusal control. Absence of delivery alone earned no refusal credit. The SQLite CouncilLearning tests and the default, planner comparison, mixed runtime and strategy draft suites in NutsNeural passed.

These are controlled inputs. No live model was scored and no learned policy was activated. A prospective comparison still needs an independently reviewed task set, references frozen before assignment and evidence of the route used in each arm.
