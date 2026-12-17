# LocalGPT 6.9.8 — offline validation record

Environment: Linux container, PowerShell 7 (portable), Python 3 (scratch checks only, nothing added to the repository). No .NET SDK, NuGet or npm reachable: not compiled, not run on Windows or in a browser.

## Build-wired guards

`guard-logs/6.9.8/`: 36 / 36 build-wired guards pass on the final tree (including `maintenance/`), identical to the 6.9.3–6.9.7 baseline. `Assert-CSharpSyntax` needs the .NET SDK; `Assert-XmlDocumentationCoverage` reports the same 2 pre-existing documentation issues (`CouncilRoleAssignmentsController.cs`, `ICouncilRoleAssignmentService.cs`).

No JavaScript changed; `build/javascript-diagnostics-files.sha256` is unchanged.

## Offline checks performed

- Brace/parenthesis/bracket balance (strings and comments stripped) of all eleven changed or new C# files: balanced.
- `patches/MANUAL-MERGE-6.9.8.patch` (against 6.9.7 with the changelog move applied) touches 25 files, no unrelated changes; the 129 existing changelogs moved unchanged from the root to `maintenance/changelogs/`.
- Read-through of every changed member against the existing signatures: `HumanApprovalRequestSpec` named arguments, `HumanApprovalGateResult`, `CouncilParticipantPairing` (positional record, `with`), `CouncilRoleRuntimeAssignment`, `OrganicCouncilRoleDefinition.PairedRole / DistinctAiAssignmentGroup / AllowDistinctAiAssignmentFallback`, `ProviderModelReference`, `ILocalGptRuntimePolicyDataService.GetJson<T>`.
- `GoalExecution` does not collide with an existing type name (no `GoalExecution` class, record or enum in the project).
- `.gitignore` checked with git in a scratch repository: `maintenance/changelogs/` (including sub-folders) is tracked; `maintenance/README.md`, `validation/`, `guard-logs/` are ignored; `git rm -- "CHANGELOG-*.md"` removes only root changelogs.
- Runtime value seeding: new `GoalRecoveryHelperTextsJson` is appended to the enum and to the seed; `DatabaseInitializationService.SeedVariablesAsync` inserts missing seed variables on start-up before the store reads them.

## Places to look at first when it does not compile

- `IProviderModelRuntimeService.ProbeHostOnceAsync` and `ICouncilSpoolerService.GetMemberOutcomes` are new interface members (one implementation each in the repository).
- `MultiModelCouncilService` constructor has the new parameter `IGoalRecoveryHelperService goalRecovery` (DI only; no `new MultiModelCouncilService(` in the repository).
- `ProviderModelRuntimeService.ProbeHostOnceAsync`: `HttpResponseMessage response;` assigned in `try`, the `catch` returns.
- `DatabaseInitializationService.RepositoryMaintenance`: changelog enumeration now concatenates the root and `maintenance/changelogs` (all sub-folders) and de-duplicates by file name.
- `GoalRecoveryHelperService`: tuple `params (string Name, string? Value)[]` in `Render`, nested private state classes split across the two partial files.

## Suggested runtime checks

1. Host outage: start a Council whose members include the host `192.168.178.66`, switch that Ollama off. First member on it: stream notice "waits up to 30s once", then "marked down"; card "Exclude unreachable AI host for this run" in Approvals & team. Next members on that host: "was not started: AI host … did not answer the reachability check" within the discovery timeout (10 s) instead of 120 s each; round recovery continues with members on hosts the run already uses; one run warning per host.
2. Approve the exclusion: members on that host are not contacted at all. Decline: each is checked once before it starts.
3. Switch the host on again during the run: "answers again", its members run normally.
4. Paired role (tournament creature) fails after its own retry: card "Let another member answer for a failed paired member in role …"; slot stays empty until decided; after approval the substitute receives the failed member's trainer pairing (prompt `{{PairedParticipant}}`).
5. Log lines `Goal recovery for run … -> UseOtherMember …` show candidates and evidence for each decision.

## Not verified

C# compilation, DI resolution of the new scoped service, Human Collaboration card rendering of the new requests, real outage timing on Windows (HttpClient connect timeout to an offline LAN address), live tournament run with paired substitution.
