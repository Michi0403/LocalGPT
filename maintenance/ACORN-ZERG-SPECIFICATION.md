# Operation Substandard Squirrel
# Full ACORN and ZERG Implementation

Work across Michael’s applications.

- LocalGPT — https://github.com/Michi0403/LocalGPT
- PublisherStudio — https://github.com/Michi0403/BlazorPublisher

Implement ACORN and ZERG as complete production systems integrated into the ordinary applications.

This prompt supplies their definitions and requirements. Assume a fresh Codex session has no previous knowledge of them. Record the specification in the repositories so subsequent sessions and collaborating agents inherit the complete mission.

The existing Substandard Squirrel requirements remain relevant to NUTS, ordinary execution, approvals, learning transfer, and release qualification. Extend the mission to include the full ACORN and ZERG implementation.

Own the work through design, implementation, migration, integration, actual application use, qualification, and delivery to the intended remote branches. Maintain a durable checkpoint and continue through recoverable failures.

## 1. Product objective

The finished system must learn to answer this question through execution:

“For this task and this stage, which combination of model capability, training, knowledge, guidance, tools, redundancy, and hardware effort produces a verified result reliably?”

The user deliberately wants to overdeliver.

Support substantial effort on the first attempt when the task and configured policy justify it. Support escalation after a failure. Learn where additional effort changes the result and where another type of intervention is needed.

An application task succeeds when the requested usable result reaches its intended consumer and passes the relevant verification.

For a spreadsheet, produce the correct workbook, save it, reopen it, and verify its contents. For generated code, produce the program, execute it in the intended environment, and verify its behavior. For a document, verify the requested content and native document. For a research task, verify the delivered answer against its cited source material and declared coverage.

Prioritize verified task completion. Measure time and resources alongside correctness. Learn how much effort is required while respecting the user’s configured willingness to spend extra capacity.

A failed development experiment must produce a diagnosis and an implementation decision. Repeated failure is unfinished product work.

## 2. Establish the current repository state

Fetch all remote branches in both repositories. Inspect the current files, commit graph, open work, workflows, installed applications, and available execution environments.

The last verified snapshot on December 10, 2026 was:

- LocalGPT main at `155bf27b`, declaring version 8.3.9.
- LocalGPT published v8.3.9 at `261f651e`.
- LocalGPT branch `codex/fix/ssd-docs-and-rtx-qualification` at `fc8c49aa`, five commits ahead of main.
- LocalGPT branch `codex/qa/nuts-20261210` at `934532dc`, containing Mac installer protection, regression changes, and acceptance evidence.
- LocalGPT installer protection commit `4d3ed158`.
- PublisherStudio main at `981bb6dd`, with application and installer version 5.2.9.
- PublisherStudio published release v529.

Refresh these references before making changes. Preserve legitimate newer work and user modifications.

Read the existing mission, NUTS acceptance specification, qualification ledger, architecture guidance, relevant implementation files, and recent validation reports. In particular, inspect:

- `maintenance/SUBSTANDARD-SQUIRREL-MISSION.md`
- `maintenance/validation/NUTS-ACCEPTANCE-7.9.4.md`
- `maintenance/validation/VALIDATION-20261206-NUTS-QUALIFICATION.md`
- The NUTS routing and contextual worksheet trial records.
- `maintenance/validation/VALIDATION-20261210-RTX-SERVING-AND-WORKBENCH.md`
- `maintenance/validation/VALIDATION-20261210-MACOS-SQUIRREL.md`
- PublisherStudio’s signed receiver, workbook, and restart/replay records.

Locate files on their actual branches when necessary.

Compare content as well as ancestry. Several older branches contain source already integrated through other commits. Preserve useful evidence while integrating the current implementation.

## 3. Define the responsibilities of the complete system

ACORN means Adaptive Competence Orchestration and Reinforcement Network.

ACORN is the decision system. It decides which stage requires intervention, which intervention to use, which model or tool should perform it, and how much effort to allocate.

ZERG means Zero-tolerance Execution through Redundancy and Guidance, by measured result overflow.

ZERG is the execution system. It carries out ACORN’s decision, coordinates deliberate surplus capability, verifies candidate results, repairs failed stages, and delivers the verified effect.

NUTS supplies attributable experience, learning candidates, evaluation, approval, activation, persistence, and rollback. Extend and reuse its existing mechanisms where they fit the expanded decisions.

The existing Council, Learnbase, model routes, hardware scheduling, DX functions, Hyperlight, training services, 1-Wire, and PublisherStudio provide capabilities that ACORN can select and ZERG can execute.

The owner resolved “SmolB” as a naming mix-up from the historical Hugging Face SmolLM experiments. Keep the tested SmolLM and other model names and revisions unchanged in their evidence. GRAFT is the concrete additional capability for managed media-model training. Section 6A sets its implementation and qualification requirements.

Reuse existing application services and contracts. Choose concrete class, database, and UI names after inspecting the repositories.

## 4. Implement shared task, stage, decision, and outcome contracts

Give every participating workflow a concrete delivery contract.

Record the requested result, intended consumer, required content, allowed operations, verification method, and conditions for successful completion. Distinguish required output from optional enhancements.

Represent meaningful workflow stages so failures can be located. Typical stages include obtaining facts, planning, reasoning, source generation, structured construction, tool execution, delivery, persistence, and consumer readback. Adapt the stages to the actual workflow.

Use stable identities to join:

- The ordinary user request and parent Goal.
- The Council run and workflow stage.
- The ACORN policy and decision.
- The ZERG attempt and selected capability.
- The model revision, knowledge revision, or trained artifact.
- The verifier and its version.
- The delivered artifact or receiver operation.
- The learning evidence and resulting candidate.

Persist enough information to resume safely, compare outcomes, explain an intervention, and identify the binary and policy actually used.

Represent incomplete, failed, cancelled, awaiting-approval, exhausted-budget, and verified-success outcomes accurately. A successful intermediate operation must advance the task only as far as its verified effect supports.

For workflows with several required outputs, the task completes when every required output satisfies its delivery contract.

## 5. Implement ACORN’s production decision system

Wire ACORN into ordinary Chat, Goal, and Council execution.

Provide a working configured policy on a fresh installation. Implement the learned policy and its governed lifecycle as part of this mission.

At each relevant stage, give ACORN observable information available at that time:

- The task goal, delivery contract, and current stage.
- Verified intermediate results.
- Failure type and diagnostic evidence from earlier attempts.
- Available knowledge, tools, model revisions, and serving hosts.
- Relevant prior intervention outcomes.
- Hardware availability, capacity, and current load.
- Remaining time, token, attempt, and compute allowances.
- The user’s consent, scope, and configured quality preference.

Produce an executable decision containing:

- The stage to act on and the intervention.
- Selected models, tools, hosts, and roles.
- Guidance, context, or output constraints.
- Number of attempts and intended diversity.
- Concurrency and resource allocation.
- Required verification.
- Budget and stopping conditions.
- A concise reason grounded in observable evidence.
- The policy version responsible for the choice.

Implement choices covering the following capabilities where supported:

1. Execute directly with an appropriate route.
2. Allocate several capable routes immediately.
3. Retrieve scoped knowledge or approved documents.
4. Provide targeted guidance or a structured output contract.
5. Change a model, role, host, or Council composition.
6. Invoke deterministic calculation, parsing, serialization, or native artifact construction.
7. Repair a particular failed stage while retaining valid work.
8. Obtain independent checks or alternative candidate solutions.
9. Propose targeted training or specialization.
10. Continue with a verified candidate, request a necessary decision, or terminate with an accurate task disposition.

The policy must be able to distinguish a missing fact, invalid output shape, wrong value, faulty program, unavailable tool, overloaded host, and failed receiver operation.

Implement learning conditioned on task and stage. The system should be able to learn that one intervention helps a particular model at a particular step and another intervention helps a different failure.

Keep decisions inspectable. Record relevant alternatives and the evidence supporting the chosen action. Alternatives that were never executed have unknown outcomes.

## 6. Implement learning and training through actual deployment

Connect ACORN’s experience to the NUTS candidate lifecycle.

Capture which stage failed, what intervention was applied, and what the independent consumer or verifier observed afterward. Join that experience to the ordinary task.

Support model and policy revisions so evidence remains attributable after an update. Define how changed tools, models, knowledge, or execution conditions affect the applicability of a learned policy.

When targeted training is appropriate, carry the intervention through its complete lifecycle:

- Identify the model, task class, and stage being improved.
- Construct a reviewed dataset from eligible evidence.
- Record training examples, family assignments, configuration, and effort.
- Execute training through the maintained application path.
- Verify checkpoint loading and artifact lineage.
- Validate tokenizer, conversion, and quantization compatibility.
- Verify the exact model actually served by the target provider.
- Compare the base and candidate under declared conditions.
- Obtain the applicable activation approval.
- Demonstrate ordinary use of the activated artifact.

Record how much training was attempted and what it changed. Failed admission, conversion, serving, and functional outcomes remain part of the evidence.

Use the December 10 LoRA result as development evidence. The report recorded RTX base 0/60 and candidate 15/60, and Mac JSON-constrained base 0/20 and candidate 20/20. Those prompts shared families with training. Carry the exact revisions and decoding settings into subsequent experiments and validate new task families.

Verify the deployed structured-output profile on RTX when available. Continue implementation and application tests on available hosts while a particular machine is offline.

Preserve memory opt-outs and existing consent boundaries. Identify approvals exercised by Codex testing accurately.

## 6A. GRAFT managed media training

GRAFT stands for Guided Refinement and Adaptation for Tasks. It extends LocalGPT's approved managed training to appropriate Hugging Face media models. Reuse the managed Python trainer, model catalog, runtime adapters, job orchestration, Human Collaboration and NUTS lifecycle. Admit a media model only after a maintained adapter can load its architecture and revision, validate and preprocess the task dataset, apply the appropriate loss and adaptation method, write compatible artifacts, and reload the trained result through the serving runtime.

Maintain a compatibility matrix for installed and intended text, image generation and editing, speech recognition, speech synthesis, audio generation, text-to-video, image-to-video, and the media understanding tasks exposed by the applications. Each row identifies acquisition, inference, training support, representative models and datasets, required hardware, and functional verification. Attribute verified SmolLM and Qwen text-model training to the actual models, revisions and objectives. Record missing adapters separately from demonstrated architecture or hardware limitations.

For each claimed model and task, exercise the ordinary application from model selection, dataset validation and safety review through approved training, artifact creation, independent reload and serving. Pin the base repository and revision, model configuration, trained components, training objective, dataset split, effort, adapter or checkpoint digest, and exact serving revision. Include trained identity in deployment and cache keys. Test cancellation, interrupted-job recovery, training and reload failure, incompatible artifacts, and rollback.

Freeze independent evaluation data, task criteria, and the deployed base configuration before qualification. Compare the candidate and the same base with comparable serving settings. Assess the actual result with appropriate criteria such as transcription accuracy, visual requirements and edit fidelity, speech intelligibility, or temporal behavior. Keep aborted runs, negative controls and unsuccessful candidates. A trained capability needs a usable semantic result. Loss, file size, decoding, or a job completion alone cannot establish that result.

ACORN proposes a bounded adaptation with a task, model, stage, weakness, objective, data scope, effort and evaluation plan. GRAFT executes the approved intervention and records lineage. NUTS governs candidate comparison, activation, restart and rollback. ZERG can select the approved trained revision and measures its additional verified completions alongside alternatives. Preserve memory consent and exact approval throughout.

For image, audio and video, keep separate acceptance evidence. Verify the exact adapted media weights or adapter were loaded and used. Exercise approved deployment, ordinary inference after restart and rollback. For PublisherStudio use, verify the intended publication effect, save and reopen the media and safely reconcile after restart and replay. Mark every unsupported or unqualified combination explicitly. Retain the existing remote-main build, installed acceptance and publication gates.

## 7. Implement ZERG’s production execution system

ZERG must consume an ACORN decision and execute it through the ordinary application services.

Support deliberate overprovisioning before a failure and escalation afterward.

Implement sequential and parallel attempts according to resource capacity. Support useful diversity through models, revisions, roles, approaches, or tools. Track shared dependencies so correlated results can be interpreted correctly.

Carry precise guidance into subsequent attempts. Preserve verified intermediate results and repair the part that failed. Detect repeated unproductive attempts and return actionable evidence to ACORN for a different decision.

Verify provisional candidates before committing their external effects. Select a candidate that satisfies the delivery contract.

Implement durable operation identities and receiver reconciliation. Multiple candidate attempts for one requested workbook must deliver the intended number of workbooks. Exercise the crash window where the receiver saved the result but the sender missed the acknowledgement.

Persist execution progress so a restarted application can determine whether to resume an attempt, inspect an existing result, or safely retry. Preserve cancellation and user control.

Implement finite limits for individual jobs, including time, attempts, token use, concurrency, and resource consumption. Honor the user’s configured preference for deliberate extra effort within those limits.

On budget exhaustion, retain recoverable work and expose the exact failed stage through the ordinary UI. Propagate the disposition to the parent Goal and evaluation records.

## 8. Implement measured result overflow

Measure surplus effort in terms of verified outcomes.

For each assigned user task, record:

- First-attempt success or failure.
- Additional effort allocated before and after the first result.
- Which intervention recovered a failed stage.
- The number and diversity of candidate attempts.
- Required independent corroboration.
- Time to the first usable verified result.
- Total time, tokens, model calls, and other relevant resource use.
- Whether the final consumer accepted the correct result.
- Whether retry or recovery produced duplicate or conflicting effects.

Count each assigned user task once in the task-success denominator. Repeated samples, agents, or confirmations remain associated with that task.

Report the additional verified completions obtained by each intervention and budget level across comparable tasks. Record regressions and unsuccessful escalations as well.

Use this evidence to learn where increased effort helps, where the model needs training, and where a deterministic product repair is required.

Agreement among models can contribute evidence under a declared verifier. Correctness still depends on the workflow’s actual acceptance criteria.

## 9. Ship the application surfaces and persistence

Implement the migrations, defaults, configuration, service registration, execution paths, and recovery logic needed by both existing and fresh installations.

Expose ACORN and ZERG through the appropriate existing application settings and review surfaces. The operator must be able to configure effort, permitted capabilities, applicable scopes, and approval behavior.

Show progress in terms the user can act on. Provide enough information to understand what is being attempted, why extra effort is being used, what has been verified, and where the result can be opened.

Provide a detailed inspection view for policies, decisions, attempts, evidence, and receiver effects. Identify configured decisions and activated learned decisions.

Carry the necessary provenance through 1-Wire and PublisherStudio. Maintain compatibility with supported existing clients and stored records.

Qualification must exercise the same production services and entry points that ordinary users receive. Add meaningful regression coverage for failures introduced or fixed by this work, especially persistence, cancellation, stale policies, concurrent operations, and replay.

## 10. Make zero usable output an implementation failure

A solvable positive development case that produces no usable artifact remains an open product defect.

An empty workbook, an incorrect answer in a valid cell, a rejected import, a prose description of an absent file, or a delivery receipt for incorrect content is a failed user task.

When positive development cases repeatedly produce zero usable output:

1. Suspend the broad sweep for that broken workflow.
2. Preserve representative failed inputs, outputs, and receipts.
3. Reproduce the earliest failing application boundary.
4. Identify the specific cause.
5. Implement a repair or a different intervention.
6. Produce a correct artifact through the ordinary interface.
7. Reopen and verify it independently.
8. Repeat on fresh development inputs.
9. Resume broader qualification once the path can deliver.

Every diagnostic rerun must answer a concrete question or exercise a changed implementation or intervention.

During ordinary execution, ACORN and ZERG should recover within the permitted budget. If recovery is exhausted, retain an honest failure state and create eligible evidence for improvement.

Include negative controls where abstention or rejection is the correct outcome. Keep those controls distinct from solvable requests that the application failed to deliver.

## 11. First complete workflow — a real workbook

Use the previous worksheet failure as the first complete ACORN/ZERG acceptance workflow.

Submit an ordinary request through LocalGPT that requires scoped facts, a calculation or decision, and a workbook delivered to PublisherStudio.

Trace and verify:

- Correct retrieval of the applicable facts.
- Correct semantic answer.
- Valid structured representation.
- Native workbook construction.
- Signed delivery to the intended installed PublisherStudio.
- Correct insertion and persistence.
- Independent readback of the workbook.
- Safe recovery after restart and replay.

Resolve reciprocal trust using the existing pairing process. Verify the actual installed identities involved.

Use deterministic serialization and native workbook APIs where appropriate. Models remain responsible for the reasoning or selection the task requires.

Check sheet names, headers, relevant cells, data types, formulas, and calculated results as required by the task. Reopen the saved artifact using the application or an independent reader.

Restart the receiver and repeat the approved operation. Verify that the requested effect exists exactly once and has the correct content.

Bind the receiver evidence to the originating Council task, ACORN decision, ZERG attempts, and NUTS candidate.

Repeat on newly worded tasks with different inputs. Keep the delivered workbooks and reproducible verification evidence.

The first delivery milestone is a workbook produced by the new systems through the ordinary applications.

## 12. Second complete workflow — generated and executed code

Use the same ACORN and ZERG implementations for an ordinary Council task that generates code and executes it in Hyperlight.

Give this workflow an appropriate verifier while reusing the decision, execution, budget, learning, and recovery mechanisms.

Integrate trusted typed guest outcomes into the production evaluator and learning path. Bind each result to the source actually executed, guest image revision, and execution identity.

Exercise correct output, incorrect output, guest-language exceptions, boot failures, timeouts, and output truncation. Preserve the differences that ACORN needs to choose an appropriate intervention.

Demonstrate at least one guided repair or alternative attempt that produces the correct executed result after an observed failure.

Retain historical trial outcomes under their original evaluator revisions. Version the new behavior and verify that the application’s ordinary path uses it.

The two workflows must demonstrate different interventions appropriate to their failures while sharing the ACORN/ZERG architecture.

## 13. Qualify task improvement and the contribution of learning

Evaluate three credible strategies:

A. Ordinary configured application behavior.

B. A fixed ZERG strategy with deliberate overprovisioning.

C. Learned ACORN directing ZERG with the same available actions, models, tools, hardware access, and resource ceiling as B.

Apply common deterministic product fixes and verification rules to comparable arms. Record the benefit of repairing the product separately.

Use development families to diagnose failures, tune interventions, estimate effect sizes, and choose an adequately powered evaluation.

Before held-out dispatch, freeze the task families, independently worded requests, model and policy revisions, budgets, controls, primary outcomes, practical thresholds, uncertainty analysis, and stopping rules.

Preserve applicable CR10 acceptance requirements. If the expanded intervention requires a new evaluator or comparison design, document and version it before using the held-out results.

Keep expected answers and private scoring information outside the model, selector, and adaptive repair loop. Runtime repair can consume feedback that ordinary application users would receive.

Count failures, timeouts, missing artifacts, and exhausted budgets according to the frozen rules. Repetitions within one family do not create additional independent families.

Establish both useful task improvement and the contribution of learned decisions. Compare against previous or disabled learned state where needed to attribute the changed behavior.

If a fixed strategy already solves a task class, retain it as a valid baseline. Evaluate learning on a declared remaining objective or weakness and describe the actual gain accurately.

A failed or tied trial leaves a result to learn from. Preserve it, diagnose the limitation, improve the candidate, and use fresh independent evaluation data for a revised candidate.

## 14. Complete the persistent learning lifecycle

Demonstrate one continuous chain through ordinary interfaces:

1. A user task exposes a real weakness.
2. The independent consumer or verifier records the failure.
3. NUTS creates attributable evidence and a durable candidate.
4. Authorized review approves an intervention.
5. ACORN’s relevant policy or capability is updated.
6. Independent evaluation establishes qualifying improvement.
7. The applicable approval activates the change.
8. Both applications are restarted where relevant.
9. A newly worded ordinary task consumes the learned decision.
10. ZERG executes the intervention.
11. The requested artifact or business effect is independently verified.
12. The complete evidence chain survives.
13. Rollback restores the prior policy behavior.
14. Reapplication is safe and preserves intended effect counts.
15. A later weakness can enter the same learning cycle.

Show the actual decision changed by the learned state and its consequence for the delivered result.

A reloaded dataset or fit supports persistence. Close the lifecycle with observed ordinary use.

## 15. Integrate and verify the actual destination

Complete authorized integration into the intended remote branches in both repositories using their supported workflow.

Reconcile the pending SSD/RTX fixes, Mac installer protection, regression changes, and qualification evidence. Preserve current user work and useful improvements that already landed.

Verify version policy across application, installer, effective build properties, package metadata, release notes, and runtime reporting. Account for components with independent version policies.

After integration, fetch GitHub’s current remote main SHA. Read the relevant implementation and version files from that exact tree. Build and exercise the integrated result through required CI or a clean checkout.

For cross-application evidence, identify both source revisions and the actual binaries used.

Record each state with its own evidence:

- Implemented in a branch.
- Pushed.
- Submitted for integration.
- Merged into remote main.
- Built and packaged.
- Installed and exercised.
- Functionally qualified.
- Published.

Verify published release assets independently when claiming publication. A successful source build alone supports the build claim.

Inspect jobs at their actual tested commits. A later source change needs the verification appropriate to that change and the repository’s required gates.

Use Substandard Squirrel for a release that satisfies its completed acceptance requirements. Follow the existing version and codename policy for any intermediate release. Respect owner-controlled signing and publication steps while continuing other authorized work.

## 16. Persist through implementation and qualification

Maintain a concise durable checkpoint after meaningful changes and results.

Record current repository heads, active worktrees, implemented requirements, latest usable artifacts, exact tests performed, open defects, external dependencies, and the next executable action.

Use parallel agents and isolated worktrees when work can proceed independently. Coordinate changes to shared contracts and integration points.

Continue through recoverable build failures, regressions, unsuccessful candidates, and context resets. A completed negative experiment creates the next development task.

Keep individual application runs bounded. Maintain ownership of the broader development mission across those runs.

When hardware is offline, work on code, migrations, tests, available-host execution, receiver integration, and other independent tasks. Resume the hardware-dependent check when available.

Use authorization already granted. Ask only when a necessary decision, access requirement, or owner-controlled action prevents further progress on the dependent step. Identify the exact dependency and keep independent work moving.

Monitor jobs you started through completion. Diagnose failed steps, apply a relevant correction, and rerun the verification needed for that correction. Stop optional repetition once the remaining risk is sufficiently resolved.

Keep evidence reproducible and attributable. Commit suitable summaries and regression fixtures. Retain private credentials and sensitive profile material in their proper protected locations.

## 17. Final deliverables and definition of done

Deliver all of the following:

- The committed ACORN/ZERG specification and completed implementation ledger.
- ACORN’s production decision system, configured policy, and learned-policy lifecycle.
- ZERG’s production executor, deliberate redundancy, targeted guidance, recovery, cancellation, and safe effect handling.
- Persistent records and operator surfaces for decisions, attempts, results, approvals, and rollback.
- Measured-result-overflow reporting tied to verified user tasks.
- Actual workbooks delivered through ordinary LocalGPT and PublisherStudio use, with independent semantic readback and replay evidence.
- A second completed workflow using the same architecture and an independent guest verifier.
- A GRAFT compatibility matrix and separate media results for each qualified model and task. Include exact trained serving identity, base comparison, approved use after restart, rollback, and verified delivery.
- Comparative evidence for useful task improvement and the learned contribution.
- Approved beneficial behavior on a fresh ordinary task after restart.
- Verified rollback and safe reapplication.
- An accurate CR01–CR10 ledger and explicit ACORN/ZERG acceptance outcomes.
- Required integrated builds and functional checks tied to the exact remote main commits in both repositories.
- An honest release and publication status.

Treat each missing item as unfinished work.

The mission is complete when the installed applications use ACORN to choose how and where to intervene, use ZERG to execute the necessary effort, deliver verified results across the required workflows, and demonstrate that approved learning improves a subsequent ordinary task.

Begin by recording this expanded mission and mapping the production integration points. Then implement the shared decision and execution path and deliver the first correct workbook through it.