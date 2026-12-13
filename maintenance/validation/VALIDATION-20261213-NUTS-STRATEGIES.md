# Three-strategy evaluation protocol, version 1

This offline check implements the comparisons in [section 13](../ACORN-ZERG-SPECIFICATION.md#13-qualify-task-improvement-and-the-contribution-of-learning). It reads externally joined evidence. It has no application credentials, training or activation path. A passing file alone cannot prove that observations are authentic, families are new or a deployed policy improved. Keep the existing approval and CR10 gates.

## Protected guest trial in 8.5.4

The [guest workflow](../../docs/guide/chat-and-council.md#comparing-three-guest-strategies) now uses the same [evaluator](../../src/LocalGPT/Services/NutsStrategyComparison.cs) in the application and offline. Preserve the plan digest from the original **freeze** approval and the evidence digest from the separate **assess** approval. The inspection pages alone cannot establish provenance.

For a replay, save only `StrategyEvidence.Export` from each zero-based `localgpt.nuts.inspect` response as `0.json`, `1.json` and so on in one empty folder. Fetch exactly `PageCount` files for the same assessment. Each contains at most 50 contracts and 50 terminal or pending receipt projections. Run the following against the approved digests.

```sh
dotnet build tests/NutsTransfer/NutsTransfer.csproj -c Release
dotnet tests/NutsTransfer/bin/Release/net10.0/NutsTransfer.dll --strategy-pages "$directory" "$planPin" "$evidencePin"
```

The reader verifies the page sequence, metadata, coverage, reconstructed plan and ordered receipt digests. It exits 2 for invalid input, 1 for an incomplete or unsuccessful comparison and 0 for met thresholds. A zero exit still grants no permission to activate. For a changing trial, repeat assessment and collect a consistent set of pages.

The ordinary strategy stops scoring after the original checked guest. Fixed routing uses the configured Council and one reviewed proposal on a mismatch. Learned routing selects the author using the trained revision and uses the same contingent repair rule. The guest decision digest binds that selected route and revision plus the contingent action, so a different output alone cannot earn attribution. Every complete block must share the planning input and other role assignments. Actions count the initial Council, guest, optional author request and optional revised guest. The full wall time includes review. Late records stay visible in inspection and cannot complete the comparison. Missing source commits and interrupted reviews remain unmeasured.

## Version 2 planning outcomes

The [8.5.5 and 8.5.6 validation](VALIDATION-20261213-NUTS-PLANNING-FAILURES.md) covers an explicit Council stop before the draft gateway. Version 2 keeps the same exported schema and binds its comparison protocol in the conditions digest. Use 8.5.6 or later for a new comparison with bounded participant recovery. Preserve the selected build in the frozen conditions. A missing commit by itself still cannot establish a failure.

The [independent replay](VALIDATION-20261213-NUTS-PLANNING-FAILURES.md#reproducing-the-checks) checks the ordered pins, coverage, arm totals, decision changes and family contrasts against an existing CLI report. A successful reproduction can describe a failed or incomplete trial.

## Version 3 exhausted drafts

The [8.5.7 validation](VALIDATION-20261213-NUTS-DRAFT-EXHAUSTION.md) covers a new, single-file draft with every author assignment rejected by the parser. Freeze the exact per-file limit including recovery with `guest-revision-v3`. An interrupted author call, incomplete budget or pending review remains unmeasured. Three integrated Council outcomes survived rollback and restart. The five native guest executions belong to a different plan.

## Before dispatch

Reserve new, independently worded families after excluding all training, development and prior evaluation families. Review semantic overlap as well as normalized prompt digests. The December 6 two-arm manifest and stock diagnostics are already exposed. Keep the verifier and expected answers outside model inputs and adaptive feedback. Choose a sample size from development results and the uncertainty rule below. Fifty families are a minimum, often too few for modest gains.

Export the [StrategyPlan](../../src/LocalGPT/Services/NutsStrategyComparison.cs) record as strict UTF-8 JSON. Use schema 1, a new trial ID and UTC freeze time. Preserve its SHA-256 independently before dispatch. The timestamp and the pin must come from the freeze record. Never derive the expected pin from the file being evaluated at assessment time.

- Use distinct revision digests for ordinary configured behavior, fixed ZERG with extra effort, and learned ACORN directing ZERG. Bind the actual learned weights and settings in the learned revision.
- The common conditions digest covers the product builds and fixes, allowed actions, model revisions, tools, hardware, sampling settings, evidence sources, budgets, failure accounting, intervention scope and blocked randomization schedule. All three arms have the same maximum available resources. Measure actual actions and elapsed milliseconds independently.
- Each family has one normalized prompt digest and an independent verifier contract digest. Use at least 50 assessment families and one mandatory negative control. Run every strategy on every family in each of at least three matched repetitions. Use a fixed horizon with no early declaration of success.

## Evidence and decision

Join the actual service records by run before exporting a JSON array of StrategyReceipt. The evaluator checks the pinned plan, exact slot, prompt, conditions, served policy, verifier, budget and globally unique run and evaluator IDs. The decision digest represents the selected actions and served model revisions in order. Exclude arm names, policy IDs, timestamps, run IDs and outcomes from this digest. A different policy label cannot establish a changed decision.

Verified means the independent consumer or evaluator confirmed the objective. Incorrect, MissingArtifact, TimedOut, Exhausted and Failed count as zero. Absent slots and Unmeasured prevent comparison. Every control must pass. Report all effort including controls, with assessment pass counts separate. Reject mismatched or over-budget evidence.

The fixed minus ordinary gain is descriptive. Three comparisons must each reach the frozen practical gain of at least 0.10 with a positive lower bound. Compare learned against ordinary, learned against fixed, and learned against fixed after removing credit for wins with identical actions. The last comparison retains all losses. The [existing paired evaluator](../../src/LocalGPT/Services/NutsTransferEvaluation.cs) supplies the raw arithmetic. Equal repetitions give every family equal weight. For paired family means bounded by −1 and 1, the simultaneous two-sided 95% Hoeffding intervals use radius `sqrt(2 * ln(120) / assessmentFamilies)` with a union bound over the three comparisons. This assumes independent families. At 50 families the radius is about 0.438.

## Running the checks

```sh
dotnet build tests/NutsTransfer/NutsTransfer.csproj -c Release
suite=tests/NutsTransfer/bin/Release/net10.0/NutsTransfer.dll
dotnet "$suite"
dotnet "$suite" --strategies "$plan" "$pin"
dotnet "$suite" --strategies "$plan" "$pin" "$receipts"
```

Preflight exits 0 for a structurally valid pinned plan with no measurements. Assessment exits 0 for met thresholds, 1 for an incomplete or unsuccessful comparison and 2 for invalid input. The output contains aggregate counts and gains only.

On December 13, 25 existing paired and 33 new synthetic controls passed. A separate calculation using 80 synthetic families and two controls checked all 738 slots per trial. Learned minus fixed net wins were 158, 21 and −129. Removing unchanged-decision wins yielded 133, 13 and −132. Only the first synthetic case met the gates. The command also rejected changed pins, duplicate rows, null fields and numeric outcome codes. No prospective task was submitted. The later protected guest export above addresses application evidence for this workflow. An independently reserved cohort remains open.
