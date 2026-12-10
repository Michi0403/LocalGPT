# Operation Substandard Squirrel
## Final NUTS Implementation, Integration and Release Qualification

For the expanded ACORN and ZERG work, see the [operation specification](ACORN-ZERG-SPECIFICATION.md) and [implementation checkpoint](validation/ACORN-ZERG-CHECKPOINT.md).

### Mission

Bring LocalGPT and PublisherStudio to the **Substandard Squirrel** milestone of the Undersuperiority Series.

Substandard Squirrel is not a cosmetic release, a version increment, a collection of benchmark demonstrations or another infrastructure expansion.

It represents the first complete, operational, persistent, measurable and human-governed NUTS learning lifecycle integrated into ordinary application workflows.

The system must demonstrate that it can learn from actual execution, identify weaknesses, propose improvements, evaluate those improvements independently and apply approved learning to subsequent ordinary tasks.

## 1. Repository baseline

Work across both repositories:

- https://github.com/Michi0403/LocalGPT
- https://github.com/Michi0403/BlazorPublisher

Known baseline:

- LocalGPT 8.3.7 — Portable Pika
- PublisherStudio 5.2.8

Fetch the latest repository state and establish the actual baseline before modifying anything.

Review the existing architecture, maintenance records, validation reports, implementation history, source contracts and regression tests.

Mandatory starting documents include:

- `maintenance/validation/NUTS-ACCEPTANCE-7.9.4.md`
- `maintenance/validation/VALIDATION-FIVE-SYSTEM-ACCEPTANCE-RUNBOOK.md`
- `maintenance/validation/VALIDATION-20261203-r2-INSTALLED-HANDOFF.md`
- `maintenance/changelogs/CHANGELOG-v8.3.0.md`
- `maintenance/changelogs/CHANGELOG-v8.3.7.md`

Locate subsequent reports and superseding implementation records.

Do not assume that historically open requirements remain unimplemented. Inspect current source and evidence before deciding what requires development.

## 2. Architectural principles

Preserve the established architectural philosophy:

- LocalGPT and PublisherStudio remain independently functional applications.
- Organic cooperation occurs through advertised, authenticated and approved 1-Wire capabilities.
- Human Collaboration remains the authority for approval-sensitive operations.
- Existing runtime policies, system variables, Regex Service, localization services and persistence mechanisms remain authoritative.
- DevExpress and existing application components remain the primary UI infrastructure.
- Model identities include provider, endpoint, model name and revision where available.
- Provider failures must never be misrepresented as model competence failures.
- Model statements must never substitute for actual execution evidence.
- No silent model replacement, hidden fallback or unauthorized configuration mutation.
- No arbitrary hardcoded model lists, token limits, language lists, device assumptions or capability mappings where existing configuration mechanisms are available.
- Preserve existing databases, application identities, trust relationships, settings and user data.

Reuse existing implementations wherever technically appropriate.

Do not introduce a parallel architecture merely because an existing implementation requires correction.

## 3. Establish the release acceptance ledger

Create a consolidated, current Substandard Squirrel acceptance ledger covering CR01–CR10 and F00–F25 from the existing NUTS acceptance specification.

For every requirement, record:

- Requirement identifier.
- Current implementation location.
- Current implementation status.
- Existing verification evidence.
- Missing functionality.
- Missing acceptance evidence.
- Dependencies.
- Relevant regression tests.
- Exact source revision.
- Required next action.

Use explicit statuses:

- Open
- ImplementedNotVerified
- ImplementedAndVerified
- Blocked
- Regression
- NotApplicable, with justification

Do not mark a parent requirement complete because one subordinate test passed.

Historical evidence remains valid only within its demonstrated scope.

Maintain this ledger throughout implementation.

## 4. Close ordinary Council learning ingestion — CR01

Implement or complete the learning pipeline originating from ordinary Council activity.

Capture attributable learning evidence from:

- Council peer reviews.
- Independent reviewer assessments.
- Human corrections.
- Failed execution attempts.
- Successful repairs.
- Compiler and runtime results.
- Approved source revisions.
- Tool discovery and invocation recovery.
- PublisherStudio business effects.
- Structured response evaluation.

Distinguish objective failure, subjective criticism, environmental failure, unavailable prerequisites and confirmed correction.

A model's allegation does not automatically constitute valid training evidence.

Ensure:

- Durable evidence persistence.
- Stable identities.
- Request and run correlation.
- Duplicate detection.
- Idempotent ingestion.
- Crash and restart recovery.
- Historical backfill without duplicate learning records.
- Respect for disabled review and learning policies.

An ordinary Council should generate an attributable learning candidate when an objectively demonstrated weakness is identified.

No dedicated benchmark session should be required to initiate this lifecycle.

## 5. Complete learning candidate management — CR02

Expose learning candidates through the existing application UI.

Provide:

- Candidate summaries.
- Source evidence.
- Affected model and role.
- Provider and revision identity.
- Reason for candidate creation.
- Objective failure information.
- Proposed learning intervention.
- Expected benefit.
- Evaluation requirements.
- Approval state.
- Historical comparisons.

Support filtering, review, dismissal, snoozing, reminders and configurable summaries through existing services.

Preserve decisions across application restart.

A dismissed candidate may become actionable again when genuinely new evidence arrives.

Never describe an unverified candidate as an improvement.

## 6. Complete NUTS Council execution — CR03

Finish the transition from standalone provider benchmarking to reproducible native Council assessment.

Support:

- Explicitly selected models and endpoints.
- Custom Council teams.
- Multiple identical model names served by different hosts.
- Independent qualified reviewers.
- Subject-model exclusion from its own independent review.
- Configured role and context constraints.
- Actual Council orchestration.
- Durable Chat rejoining.
- Cancellation and restart recovery.
- Immutable execution manifests.
- Correlated request, execution and evaluation receipts.

Direct-provider assessments and native Council assessments must remain distinguishable.

Verify large route inventories without silently truncating eligible routes.

Exercise PublisherStudio-originated Council requests using actual transmitted route selections and receiver-side execution receipts.

## 7. Implement controlled contextual learning — CR04

Ensure that approved learning evidence can influence later ordinary requests within explicitly authorized boundaries.

Verify:

- Project-specific knowledge.
- Role-specific guidance.
- Relevant historical corrections.
- Capability discovery.
- Schema and revision compatibility.
- Disabled learning behavior.
- Deliberate exclusion of unrelated project information.
- Invalidated or superseded corrections.

Record exactly which learned context was consumed and why.

Provide evidence showing that the actual provider request contained the intended approved information.

Distinguish successful context injection from measured model improvement.

## 8. Complete executable competence evaluation — CR05

Use the existing Browser Compiler, Hyperlight guests, native toolchains, sandbox infrastructure and artifact workflows to evaluate real model-generated solutions.

Required coverage includes:

- C++
- C#
- Python
- Java
- TypeScript
- At least one additionally configured language
- User-defined DX functions
- User-authored Council workflows
- PublisherStudio organic operations

For coding cases, evaluate:

- Source validity.
- Project structure.
- Compilation.
- Linking where applicable.
- Execution.
- Expected output.
- Functional behavior.
- Repair capability.
- Artifact integrity.
- Reopened exported projects and archives.

Test both positive and deliberately incorrect controls.

An executable that builds but produces incorrect results must fail competence evaluation.

A generated ZIP is not proof of a functioning application.

For PublisherStudio, evaluate the actual receiving application state and business effect rather than merely the transmitted response.

Reuse existing sandbox execution mechanisms. Do not introduce additional runtime families unless an existing acceptance requirement cannot otherwise be fulfilled.

## 9. Complete objective scoring and evidence accounting — CR06

Preserve and extend the existing semantic scoring architecture.

Prevent:

- Keyword-based false positives.
- Malformed structured responses being accepted.
- Duplicate JSON keys being overlooked.
- Provider status messages being scored as answers.
- Missing cases disappearing from denominators.
- Failed infrastructure being counted as model incompetence.
- Retry attempts inflating successful case counts.

Every planned case must have exactly one final disposition.

Record:

- Requested.
- Eligible.
- Attempted.
- Assessed.
- Passed.
- Failed.
- Operational.
- Blocked.
- Cancelled.
- Unmeasured.

Preserve individual attempts, first-attempt outcomes and final outcomes separately.

Complete fault-injection coverage for malformed output, HTTP failure, connection loss, timeout, repetition, missing dependencies, cancellation and process interruption.

Historical reports must remain readable without inventing missing evidence.

## 10. Complete the persistent NUTS learning engine — CR07

This is a central Substandard Squirrel requirement.

Implement or complete an attributable learning dataset and a genuinely persistent neural selection or ranking policy.

The learning engine must be separable from:

- Existing deterministic fallback policies.
- Benchmark score sorting.
- Static role assignments.
- Prompt-based recommendations.
- Provider-native LoRA adapters.

The neural policy must support:

- Training from qualified evidence.
- Explicit feature and target definitions.
- Dataset provenance.
- Versioned training manifests.
- Reproducible training configuration.
- Persisted learned parameters.
- Reload after application restart.
- Observable inference.
- Independent qualification.
- Human-approved activation.
- Rollback.

Do not represent ordinary sorting, heuristic scoring or a renamed deterministic policy as a trained neural learner.

Protect dataset integrity:

- Separate training, validation and held-out task families.
- Prevent exact and paraphrase leakage.
- Preserve source and schema revisions.
- Invalidate incompatible examples.
- Exclude unapproved allegations.
- Exclude environmental outages as competence training targets.
- Preserve the origin and reason for every admitted example.

Complete LoRA integration using existing training services.

For every candidate adapter, retain:

- Exact base revision.
- Dataset revision.
- Training recipe.
- Checkpoint identity.
- Conversion evidence.
- Deployment identity.
- Actual serving verification.
- Independent evaluation.
- Activation decision.

The existence of a trained checkpoint alone does not establish a successful learning outcome.

## 11. Verify organic business effects — CR08

Complete cross-application outcome verification between LocalGPT and PublisherStudio.

Distinguish:

- Capability discovery.
- Request dispatch.
- Human approval.
- Receiver execution.
- Artifact generation.
- Transfer.
- Integrity verification.
- Native insertion.
- Persistence.
- Reopened application state.
- Verified business effect.

Exercise real document, spreadsheet, image, audio and video workflows.

Verify actual content, format, dimensions, duration, hashes and destination where applicable.

Ensure idempotent delivery and prevent duplicate insertion after replay.

Support distinct diagnostics for unavailable capabilities, missing prerequisites, offline receivers, denied approvals, cancellation and failed execution.

Closing a dialog must not falsely cancel an active remote operation.

An accepted request must not be reported as completed work.

Use actual PublisherStudio outcomes as attributable NUTS learning evidence.

## 12. Complete training readiness and operational reliability — CR09

Use the existing five-system validation environment:

- Apple M1 Max.
- MacBook Neo.
- NVIDIA RTX 3060.
- AMD RX 7900 XTX.
- Steam Deck.

Verify relevant execution and training paths according to actual hardware and operating-system support.

Cover:

- Runtime discovery.
- Managed prerequisite acquisition.
- Training recipe compatibility.
- Memory limitations.
- Accelerator support.
- Checkpoint requirements.
- Precision and quantization compatibility.
- Interrupted preparation.
- Cancellation.
- Retry preservation.
- Save and reload.
- Actual serving.

Previously reported exact-pair Ollama failures require current requalification rather than assumptions based on historical results.

Verify that base and derived candidate revisions both serve successfully before comparative evaluation.

Respect installed application profiles, ports, existing model stores, trust and user data.

Follow the installed-app acceptance runbook.

Source compilation and installed runtime acceptance are separate evidence classes.

Do not claim device acceptance based solely on a successful package build.

## 13. Prove real learning transfer — CR10

This is the decisive release gate.

Demonstrate measurable improvement on previously unseen tasks through later ordinary Council execution.

Evaluate separately:

- Deterministic baseline.
- Approved contextual learning.
- Neural NUTS policy.
- Qualified LoRA intervention.
- Combined intervention, where applicable.

Use equivalent task families, settings and evaluation conditions.

Preserve the existing statistical acceptance requirements, including:

- Frozen held-out task families.
- At least 50 unseen families per claimed comparison where required by the existing specification.
- Three paired stochastic repetitions.
- Predeclared practical improvement thresholds.
- Family-level uncertainty analysis.
- Mandatory negative controls.
- Independently worded tasks.
- Actual functional and business outcomes.

Do not reduce acceptance thresholds merely to obtain a passing result.

Record failures honestly.

If an intervention does not outperform its baseline, retain that result and improve the candidate or learning process.

A candidate must not become an active improvement simply because training completed.

Verify activation persistence, later use, rollback and idempotent reapplication.

## 14. Mandatory end-to-end Substandard Squirrel scenario

Implement and demonstrate the following complete lifecycle using normal application interfaces and maintained execution paths:

1. A user submits an ordinary task to a Council.
2. The Council executes the task.
3. An independent objective evaluation identifies a real weakness.
4. NUTS captures the attributable evidence.
5. A durable learning candidate is generated.
6. The candidate is presented to the human for review.
7. The human approves an appropriate learning intervention.
8. The system trains or updates the qualified learning component.
9. The candidate is independently evaluated against the unchanged baseline.
10. The results demonstrate whether improvement occurred.
11. A qualifying improvement is explicitly approved for activation.
12. The applications are restarted.
13. A new, independently worded ordinary task is submitted.
14. The Council demonstrably consumes the approved learning.
15. Actual execution verifies the resulting business or functional outcome.
16. The system retains the complete evidence chain.
17. Rollback restores the prior behavior.
18. A subsequent objective weakness can generate another learning candidate.

This must be a real repeatable lifecycle, not a manually assembled demonstration.

No direct database edits, fabricated receipts, substituted models or test-only shortcuts may be used to manufacture acceptance.

## 15. Development execution strategy

Do not attempt an uncontrolled rewrite of both repositories.

Execute in dependency order:

### Phase A — Baseline and infrastructure closure

- Inspect the latest source.
- Consolidate the acceptance ledger.
- Resolve blocking regressions.
- Verify existing sandbox, compiler, training and 1-Wire infrastructure.
- Identify genuinely missing NUTS components.

### Phase B — Evidence and candidate lifecycle

- Complete CR01–CR04.
- Connect ordinary Council evidence to durable learning candidates.
- Verify human decisions and contextual learning.

### Phase C — Objective execution and scoring

- Complete CR05–CR06.
- Verify executable competence and reliable evidence accounting.

### Phase D — Persistent learning

- Complete CR07.
- Train, persist, reload and qualify the neural NUTS policy.
- Integrate qualified LoRA interventions without conflating them with the neural policy.

### Phase E — Organic outcomes and operational validation

- Complete CR08–CR09.
- Verify actual application outcomes and supported cross-platform runtime paths.

### Phase F — Transfer and release qualification

- Complete CR10.
- Execute the mandatory end-to-end scenario.
- Update the acceptance ledger.
- Perform final regression and release verification.

Work on independent requirements in parallel where safe.

Checkpoint each coherent implementation and its regression evidence in Git.

Do not stop after producing a plan or a list of remaining work. Implement the outstanding requirements, run the available verification and continue through the dependency chain.

For genuine external blockers, record the exact missing prerequisite, preserve the current state and continue independent work.

## 16. Scope discipline

Until Substandard Squirrel is qualified, prioritize:

- Closing existing NUTS requirements.
- Correctness.
- Evidence.
- Reliability.
- Learning transfer.
- Human-governed activation.
- Cross-application acceptance.

Avoid unrelated new editors, runtime families, speculative architectural layers, cosmetic redesigns and unnecessary framework migrations.

Infrastructure is a means to achieve NUTS, not a substitute for NUTS.

Do not accumulate additional features while leaving the central learning lifecycle incomplete.

## 17. Final release gate

The name **Substandard Squirrel** may only be assigned to a release when:

- The mandatory NUTS lifecycle is operational.
- All mandatory CR01–CR10 acceptance requirements are verified.
- Required F00–F25 findings are resolved or formally determined inapplicable with evidence.
- A persistent neural learning policy is demonstrated.
- Required LoRA qualification is evidenced.
- Ordinary Council learning generates attributable candidates.
- Independent evaluations demonstrate meaningful transfer.
- Approved learning survives restart and affects later execution.
- Actual PublisherStudio outcomes are verified.
- Required cross-platform acceptance is complete.
- Existing regression suites pass.
- Release packages and documentation are validated.
- No unresolved critical regression remains.

If these conditions are not satisfied, do not rename the release Substandard Squirrel.

Continue the Undersuperiority Series under a distinct intermediate animal codename.

Never substitute release naming for technical completion.

## 18. Final deliverables

Produce:

- Updated source code in both repositories.
- Focused implementation commits.
- Regression tests.
- Current CR01–CR10 acceptance ledger.
- F00–F25 traceability.
- Versioned evaluation manifests.
- Actual execution receipts.
- Training and dataset provenance records.
- Baseline versus candidate comparison reports.
- Cross-platform acceptance reports.
- Updated architecture documentation.
- Updated user documentation.
- Reproducible release instructions.
- Verified release packages.
- GitHub release text for both applications.

Keep application and installer versions consistent with the established repository versioning policies.

Select the final version numbers only after establishing the actual implementation and release baseline.

Prepare the final release candidate for owner review before publishing or tagging the definitive release.

## Definition of done

Substandard Squirrel is complete when LocalGPT and PublisherStudio can demonstrate a durable, evidence-driven, human-governed learning cycle in which previous ordinary execution improves subsequent independently evaluated ordinary execution.

The result must be measurable, reproducible, inspectable, reversible and operational through the actual applications.

A successful compilation is not sufficient.

A successful training job is not sufficient.

A successful benchmark is not sufficient.

A convincing model explanation is not sufficient.

The system must demonstrably learn.

**Operation Substandard Squirrel**

*The Undersuperiority Series.*

*Stop collecting nuts. Learn what to do with them.*