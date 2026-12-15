# Preparing a stock comparison before assignment

December 15, after LocalGPT 8.8.2. The [operator guide](../../docs/guide/chat-and-council.md#preparing-a-private-stock-comparison) describes the optional comparison fields on the existing read-only endpoint.

## What the plan binds

Start with the [independently prepared stock references](VALIDATION-20261214-STOCK-FAMILY-PREPARATION.md). In addition to the ordinary candidate and history checks, the endpoint recomputes the SHA-256 of the compact camel-case family array. For the prospective comparison it requires distinct positive worksheet targets. An order-conflict control has no target. Each verifier binds the rule, exact ordered movement digest and expected worksheet digest.

The common conditions digest covers the protocol, LocalGPT assembly module ID, candidate scope and route revisions, plus the supplied common conditions, private source and family digests. The strategy plan includes both baseline revisions, the saved candidate revision, limits, threshold, repetitions, generated ID and UTC time. Route addresses, model output and cell values stay out of the export. Use opaque family labels.

The plan is an unsigned proposal. Its timestamp and checksum cannot prove independent review, reserve a task or authorize a trial. Keep the approved bytes and digest separately under reviewer control. The supplied baseline and source digests need independent verification against their actual files. An observed assignment still needs evidence of the policy, model revision and conditions used.

## Verification

The Release application built with four existing nullable warnings and zero errors. Local DocFX regeneration and auxiliary runtime provisioning were disabled. The paired harness and related test projects built against the same assembly. With both applications and the paired fixtures built in Release configuration, run the following from the LocalGPT root.

```sh
pwsh -NoLogo -NoProfile -File tests/Test-WorkbookQualification.ps1 -PublisherRoot ../BlazorPublisher -IncludeStockReferences
dotnet build tests/NutsTransfer -c Release
dotnet tests/NutsTransfer/bin/Release/net10.0/NutsTransfer.dll
dotnet tests/NutsTransfer/bin/Release/net10.0/NutsTransfer.dll --strategies "$PLAN_FILE" "$PLAN_SHA256"
```

For the last command, use each profile's `comparison.json` and the corresponding SHA-256 printed by its fixture. On real inputs, use the separately retained review digest. The offline check without receipts validates the plan structure only.

- Four isolated profiles covered original and revised balances with memory saving on and off. The paired native worksheet, MVC and EF Core checks passed. Each export contained 50 assessment families and one refusal control. Three repetitions across three strategies yielded 459 planned runs, zero observations and no qualifying score. All four mismatched pins failed in the offline evaluator.
- Reordering the reference array or changing one target failed against the pinned digest. Recomputing a digest for an exposed training label or movement set did not remove the overlap. Duplicate targets, backdated requests, retrospective plans, repeated policy revisions, invalid budgets and insufficient repetitions or gain were rejected. The checkpoint, evidence and policy journal stayed unchanged.
- The standalone evaluator passed 45 synthetic three-strategy controls. The SQLite CouncilLearning and NutsNeural suites passed for author and planner inputs, mixed runtimes, draft recovery, approvals and rollback.

These are synthetic checks. Before any live comparison, verify fresh independent families, preserve the reviewed plan, recheck reservations and require explicit authorization for the actual work. Keep failed, interrupted and unresolved slots in the denominator.
