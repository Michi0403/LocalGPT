# NUTS acceptance ledger for LocalGPT 7.9.4 and PublisherStudio 5.0.3

Windows verification was performed on 2026-11-29 using .NET SDK 10.0.404, Windows PowerShell 5.1.26100.9818 and pwsh 7.6.9. The application source commits are LocalGPT `6f8d155d97d8ab170db596d36ad991906db26650` and PublisherStudio `f145ef5ba3d36c90d4310bbaf7642f69ba1f5d69`. The statuses below apply to this delivery. A row labelled `ImplementedAndVerified` covers only the behavior written on that row.

## CR01–CR10

| Case | Status | Evidence or outstanding assertion |
| --- | --- | --- |
| CR01 | `Open` | Ordinary review-to-candidate learning is pending. |
| CR01-A ordinary reviews | `Open` | Custom three-member team, five durable reviews, three substantive links, one interpretation, clean 100 remains clear until objective failure. |
| CR01-A durability | `Open` | Duplicate delivery and pre/post-commit crash replay, plus preservation of disabled peer review settings. |
| CR01-B historical backfill | `Open` | Inspect 20, link 15, retain five clean observations, rerun without duplication, and preserve an unattributed record with its reason. |
| CR02 | `Open` | Candidate cards, counts and reminder lifecycle are pending. |
| CR02 cards and count | `Open` | All required fields, filters and links; visible count within five seconds of ingestion. |
| CR02 reminders | `Open` | Run summary, 24-hour digest, snooze, dismiss, restart, new evidence after dismissal and configurable cadence. |
| CR02 comparison card | `Open` | Paired denominators, versions, scope, result, and no premature improvement label. |
| CR03 | `Open` | Full selection-to-Council execution and durable Chat rejoin are pending. |
| CR03-A direct-provider reviewer selection | `ImplementedNotVerified` | Direct NUTS mode uses the opted-in reviewers and excludes the subject route before applying the reviewer limit. [Implementation](../../src/LocalGPT/Services/ProviderModelBenchmarkService.cs) |
| CR03-A native run and independent reviews | `Open` | Four selected routes with a duplicate model name at two endpoints, two qualified reviewer receipts, self-exclusion and unmet-gate outcome, custom team/project/workspace, durable configuration across rejoin/restart and an independently changed second selection. |
| CR03-B PublisherStudio route parsing | `ImplementedAndVerified` | The compiled editor selection service preserved all 20 and all 172 ordered qualified routes, including identical names at distinct endpoints. Added duplicate/blank/oversized inputs were excluded. [S2](#s2-publisherstudio-route-parsing) |
| CR03-B PublisherStudio outgoing builder | `ImplementedNotVerified` | Removed the downstream 16-route cap. Requires captured OneWire request and receiver snapshot. |
| CR03-B actual execution | `Open` | PublisherStudio and LocalGPT each need actual receipts for 18 healthy and two blocked routes, including serial scheduling and the 172-route discovery/selection scenario. |
| CR03-C direct archive type and started-task recovery | `ImplementedNotVerified` | New reports identify the direct-provider mode. Started profiles attach before execution and a standalone report is persisted before measurement. The older archive recovery fixture is verified separately in CR06-B. [Archive](../../src/LocalGPT/Services/ProviderModelBenchmarkService.EvidencePersistence.cs) |
| CR03-C restart, Chat and export | `Open` | Normal, cancelled, provider-exception and interrupted cases from both application surfaces. Direct transcript versus actual Council logs, role/round records, immutable settings and linked export. |
| CR04 | `Open` | A context and evidence manifest for real scenarios is pending. |
| CR04 enabled | `Open` | Project A's exact rule and prior correction reach the request and resulting invocation; conflicting project B is excluded. Controlled wiring and separate real-model usefulness runs. |
| CR04 disabled | `Open` | Record deliberate exclusion and prove no learned context reaches that invocation. |
| CR04 revision | `Open` | Updated schema/rule is consumed; old incompatible correction is excluded. |
| CR05 | `Open` | Executable evaluation with retained model-generated artifacts is pending. |
| CR05 C++ | `Open` | Four evaluator controls, multi-file compile and link, real new application and repair, workspace and reopened ZIP. |
| CR05 Java | `Open` | Four controls, separate compiler and JVM behavior, real new application and repair, workspace and reopened ZIP. |
| CR05 TypeScript | `Open` | Four controls, typecheck and configured Node/browser behavior, real new application and repair, workspace and reopened ZIP. |
| CR05 C# | `Open` | Four controls, `.sln`, `.slnx` and project targets, real new application and repair, workspace and reopened ZIP. The isolated CR06 loop control does not exercise this workflow. |
| CR05 Python | `Open` | Four controls, real new application and repair, workspace and reopened ZIP. |
| CR05 additional configured language | `Open` | Register an additional toolchain, run four controls plus real new application and repair with workspace and reopened ZIP. |
| CR05-Custom handler and workflow | `Open` | New post-install function and user-authored two-step team/construct. Bounded discovery must reach visible item 49 with hidden/private and stale-target exclusion. |
| CR05-Custom PublisherStudio | `Open` | Real OneWire approval, frontend handler, correlated result and document postcondition. |
| CR06 | `Open` | Scoring and legacy recovery are verified in the rows below. Full planned coverage, fault injection and preset evidence classification are pending. |
| CR06-A C# semantic scoring | `ImplementedAndVerified` | Replayed 40 stored C# tasks; the new scorer rejected all 20 previously accepted wrong answers and retained all 15 previously accepted correct answers. Plain/HTML bounds, keyword spoof and malformed operations were controlled. [S1](#s1-builtin-scoring-and-replay) |
| CR06-A C# compiler control | `ImplementedAndVerified` | Independently compiled control programs returned 10 (wrong) and 15 for both corrected bounds. [S1](#s1-builtin-scoring-and-replay) |
| CR06-A actual workspace code evaluator | `Open` | Execute and score actual model-generated source from the maintained artifact workflow. |
| CR06-A structured settings and NUTS exact JSON | `ImplementedAndVerified` | Structured settings reject invalid type, bounds, truncation and duplicate keys. The compiled exact NUTS evaluator passed positive, wrong-value, wrong-type, truncated and duplicate-key controls. [S1](#s1-builtin-scoring-and-replay), [S3](#s3-exact-nuts-json-and-legacy-archive) |
| CR06-B legacy orphan projection | `ImplementedAndVerified` | The compiled loader recovered all three supplied files under their original IDs. No original denominator or terminal outcome was inferred. [S3](#s3-exact-nuts-json-and-legacy-archive) |
| CR06-B graceful cancellation persistence | `ImplementedNotVerified` | Started profiles are attached to the report before execution. Cancelled tasks record a typed failure and persist the task file. [Execution](../../src/LocalGPT/Services/ProviderModelBenchmarkService.ProfileExecution.cs) |
| CR06-B restart and disposition arithmetic | `Open` | Five-profile cancel during profile four, restart/export, true terminal states, exactly one disposition per planned case, no missing/pending ambiguity, process-crash fixture. |
| CR06-C typed failure attribution | `ImplementedNotVerified` | LocalGPT recorded `ProviderHttpFailure` on the matching live tasks after Ollama HTTP 500. The remaining categories still need runtime verification. [Task contract](../../src/LocalGPT/BusinessObjects/ProviderModelBenchmarkModels.cs), [Execution](../../src/LocalGPT/Services/ProviderModelBenchmarkService.ProfileExecution.cs), [S4](#s4-exact-ollama-pair) |
| CR06-C fault and retry receipts | `Open` | Inject wrong JSON, HTTP 500, connection failure, timeout, repetition, missing dependency, cancellation. Verify intervention and retained attempts, once-per-case first/final denominators, and no outage answers in training. |
| CR06 coverage and preset | `Open` | Requested/eligible/attempted/assessed/passed/operational/unmeasured and business-effect denominators; evidence class before recommendation/save, preserving historical lexical grading. |
| CR07 | `Open` | A scoped Council dataset trained a persisted neural candidate in the rebuilt QA app. Full intervention qualification remains open. [Neural routing development and restart](VALIDATION-20261206-NUTS-ROUTING-TRANSFER-RESEARCH.md) |
| CR07-A provenance and admission | `Open` | Link ordinary Council correction, project repair, approved source revision and custom Publisher workflow; keep allegations unapproved and classify outages as environment faults. |
| CR07-A isolation and invalidation | `Open` | Prevent exact and paraphrase leakage between family splits, invalidate on changed source/schema and track formerly protected examples. |
| CR07-B neural policy | `Open` | The approved eight-receipt candidate retained its weights, evidence and inactive state across a QA process restart. A qualified functional comparison against the same bounded fallback remains open. [Neural routing development and restart](VALIDATION-20261206-NUTS-ROUTING-TRANSFER-RESEARCH.md) |
| CR07-B exact LoRA lineage | `Blocked` | Both saved manifest digests are available, and both exact routes return HTTP 500 during inference. The LoRA tag declares a distinct GGUF `FROM` layer and no `ADAPTER` directive. Qualification needs a real response from both, derivation evidence for the deployed candidate, and proof that a new Council used it. [S4](#s4-exact-ollama-pair) |
| CR08 | `Open` | The delivery classifier changed. Verified missing-prerequisite and positive media outcomes remain pending. |
| CR08-A classifier | `ImplementedNotVerified` | Exact delivery capability mapping excludes the context reader; unrelated, pending and dispatched requests are not delivery receipts. [Delivery implementation](../../src/LocalGPT/Services/GoalExecutionService.Delivery.cs) |
| CR08-A scoped inventory and terminal effect | `Open` | Real empty versus failed inventory, readiness, a terminal prerequisite explanation the user requested, no fabricated MP4 or delivery loop, and no unintended state change. |
| CR08-B video | `Open` | Pending/approval, playable MP4, 2 s ±0.1 s, configured dimensions, silence, ball motion/content, hashes, target, and separate generation, transfer, insertion and acceptance. |
| CR08-B image | `Open` | Real 256×256 PNG, requested blue shape/white background, hash, target, approved insertion and verified result. |
| CR08-C ownership | `Open` | UI keeps genuinely active work Running, projects orphaned work Interrupted, and distinguishes remote cancellation, closing the dialog and process interruption with original IDs. |
| CR08-C insertion replay | `Open` | Same request/idempotency key mutates once; distinctly authorized later insertion still works. |
| CR08-D queued consumer | `Open` | Correlate `publisher.input.result` and real business effect; distinguish offline, permission and installation; capture user correction. |
| CR09 | `Open` | Exact serving is blocked. A cross-platform readiness and diagnostics acceptance run is pending. |
| CR09-A NVIDIA fresh | `Open` | Fresh managed device and recipe preparation, real job, save and reload. |
| CR09-A AMD fresh | `Open` | Fresh managed device and recipe preparation, real job, save and reload. The historical prepared ROCm run is separate evidence. |
| CR09-A Apple fresh | `Open` | Fresh managed device and recipe preparation, real job, save and reload. |
| CR09-B preparation failures | `Open` | Package unavailable, interrupted install, unsupported precision/quantization, low memory and bad checkpoint. Verify repair diagnostics, retry preservation and job-time admission. |
| CR09-C outer subject attempt budget | `ImplementedNotVerified` | The direct loop shares one configured limit across watchdog and corrective retries. [Budget](../../src/LocalGPT/Services/ProviderModelBenchmarkService.cs), [Execution](../../src/LocalGPT/Services/ProviderModelBenchmarkService.ProfileExecution.cs) |
| CR09-C nested sends and diagnostics | `Open` | Two-subject-send budget including nested retry layers, 500 and connection fixtures with healthy queues continuing, blocked route visibility, per-attempt times and correlated IDs. |
| CR09-D exact serving gate | `Blocked` | After `.66` returned, LocalGPT 7.9.4 reproduced HTTP 500 `unordered_map::at: key not found` on the two exact saved revisions. All 31 task receipts have empty responses. The shared template, absent explicit stops, model layers and Ollama version are recorded. A successful serving recipe and derivation evidence are still pending. [S4](#s4-exact-ollama-pair) |
| CR09-E FFmpeg | `Open` | Absent-to-installed and same-path executable replacement through the same PublisherStudio process/linked session, distinct probe timeout/failure and updated encoders. |
| CR10 | `Open` | No qualifying transfer or later activated intervention was measured. |
| CR10-A function discovery, approved knowledge, custom PublisherStudio workflow | `Open` | Three actual positive business transfer fixtures with frozen families and settings. |
| CR10-A neural NUTS contribution | `Open` | The original 306-run trial accepted zero functional measurements. A subsequent matched development screen yielded ten guest verdicts across five routes and two task families. Candidate `f4c14948` fitted five training verdicts with five separate validation verdicts. The approved fit and all ten receipts matched after restart. The approved frozen assessment recorded 11 Boolean guest verdicts in 12 runs and issued no gain estimate. Four measured functional pairs tied. One baseline guest exited with an exception and received no Boolean verdict. The configured baseline remained active. [Neural routing development and frozen assessment](VALIDATION-20261206-NUTS-ROUTING-TRANSFER-RESEARCH.md#pinned-intake-and-structure-review) |
| CR10-A LoRA contribution | `Blocked` | Exact base and derived adapter must serve before paired comparisons can be measured. [S4](#s4-exact-ollama-pair) |
| CR10-A language results and statistical gate | `Open` | Language-specific model-generated outcomes, 50 unseen families per claimed comparison, three paired stochastic repetitions, predeclared practical effect, family-level uncertainty and mandatory controls. |
| CR10-B approved reuse | `Open` | Ordinary request after restart names the true guidance/policy/adapter version, then creates the next candidate from a below-100 review; verify rollback and idempotent reapplication. |

## F00–F25 traceability

| Finding | Status | Scope |
| --- | --- | --- |
| F00 | `Open` | Portable scenario contract (CR03–CR05). |
| F01 | `Open` | Review and repair ingestion (CR01). |
| F02 | `Open` | Learning from discovery and call recovery (CR01, CR04). |
| F03 | `Open` | Provenance-backed training examples (CR07). |
| F04 | `Blocked` | Qualify deployed adapter lineage (CR07-B, CR09-D). |
| F05 | `Blocked` | Exact comparison pair fails readiness (CR09-D). Wider comparisons remain open. |
| F06 | `Open` | Actual workflow and programming evaluators (CR05). |
| F07 | `Open` | Project/solution discovery and buildability evaluation (CR05 C#). |
| F08 | `Open` | Held-out reconstruction, part of CR06/CR10. |
| F09 | `Open` | Approved settings actually applied on later runs (CR10-B). |
| F10 | `Open` | Resumable preparation workflow (CR09-A/B). |
| F11 | `Open` | Job recipe validation (CR09-B). |
| F12 | `Open` | Restart and end-to-end diagnostics (CR03-C, CR06-B/C, CR09-C). |
| F13 | `Open` | Device admission across execution paths (CR09-A/B). |
| F14 | `Open` | Publisher consumer effect as learning evidence (CR08-D). |
| F15 | `Open` | Runtime readiness transitions (CR09-E). |
| F16 | `Open` | Full lifecycle runner with versioned manifests and result JSON. |
| F17 | `ImplementedNotVerified` | `AverageQualityScore` is conditional on successful tasks. The report labels conditional quality and shows operational and competence denominators separately. The compiled accounting fixture passed with one correct answer and nine provider failures. Browser rendering and complete coverage receipts remain open. |
| F18 | `Open` | Distinct Publisher failure reasons (CR08-D). |
| F19 | `Open` | Run-scoped compiler/runtime stage binding (CR05). |
| F20 | `Open` | Bounded discovery reaches omitted eligible modules (CR05-Custom). |
| F21 | `ImplementedAndVerified` | Demonstrated lexical false positives for the two built-ins addressed by CR06-A. [S1](#s1-builtin-scoring-and-replay) |
| F22 | `Open` | Direct-versus-native mode is labelled; actual native configuration and archive behavior remain open (CR03). |
| F23 | `ImplementedNotVerified` | The compiled archive and export service recovered all three original task identities and passed plan/terminal precedence, recovered-plan and legacy unknown-time cases. Real process interruption, cancellation and browser download acceptance remain open (CR06-B). [S3](#s3-exact-nuts-json-and-legacy-archive) |
| F24 | `ImplementedNotVerified` | Exact mapping and deferred statuses changed. The scoped prerequisite and resulting business effect still need the real CR08 fixtures. |
| F25 | `ImplementedNotVerified` | Controlled route parser verified, downstream cap removed, full membership/OneWire receipts still due (CR03-B). [S2](#s2-publisherstudio-route-parsing) |

## Exact regression invocation and observations

From the LocalGPT repository under the normal Windows user context, execute the same invocation with `powershell.exe` and then `pwsh.exe`. The optional assembly inputs were the binaries from the Windows Debug builds. The historical archive stayed read-only.

```powershell
powershell.exe -NoProfile -File tests/Test-NutsEvidenceScoring.ps1 `
  -HistoricalReport 'C:/Users/micha/AppData/Local/LocalGPT/BenchmarkEvidence/98bca9636b7943b7b6d71e2f897929c2/report.json' `
  -PublisherAssembly 'C:/Users/micha/Documents/BlazorPublisher/src/PublisherStudio.Web/bin/Debug/net10.0/PublisherStudio.Web.dll' `
  -LocalGptAssembly 'src/LocalGPT/bin/Debug/net10.0/LocalGPT.dll'
```

Both exited zero for the focused fixtures. These logs are local to the test machine. [Windows PowerShell log](<C:/Users/micha/AppData/Local/LocalGPT/src/artifacts/validation/nuts-7.9.4-evidence-scoring.log>) · [pwsh log](<C:/Users/micha/AppData/Local/LocalGPT/src/artifacts/validation/nuts-7.9.4-evidence-scoring-pwsh.log>) · [Maintained runner](../../tests/Test-NutsEvidenceScoring.ps1)

### S1 built-in scoring and replay

Forty historical C# responses were examined. Of 35 originally accepted, 15 retained the pass and 20 failed the new outcome criterion. Inclusive bound, exclusive bound, HTML encoding, misleading keywords, wrong variable, invalid increment and truncated loop controls passed. Compiled controls produced 10/15/15. Structured settings controls exercised JSON shape, type, positivity, output ≤ context, nonempty reason, malformed text and duplicate keys. [Source report](<C:/Users/micha/AppData/Local/LocalGPT/BenchmarkEvidence/98bca9636b7943b7b6d71e2f897929c2/report.json>) · [Scorer implementation](../../src/LocalGPT/Services/ProviderBenchmarkAnswerChecks.cs)

### S2 PublisherStudio route parsing

The compiled `PublicationEditorTextService.ParsePreferredAiModels` retained 20/20 and 172/172 unique provider-qualified routes in source order despite duplicate names across endpoints. The input also included a case-variant duplicate, a blank line and an oversized string, all excluded. This test invoked the selection service with controlled input. [Test assertions](../../tests/Test-NutsEvidenceScoring.ps1)

### S3 exact NUTS JSON and legacy archive

The compiled NUTS scorer matched all six expected pairs of format validity and correctness. The compiled archive loader recovered three original file identities with unknown semantic/terminal data. The historical reports supply no planned denominators or original termination causes for those files.

- `2dac228352b243c693bcdf1756812293/task-b0f8e94b2c94578c-d37784e37891-01.json`. [Task file](<C:/Users/micha/AppData/Local/LocalGPT/BenchmarkEvidence/2dac228352b243c693bcdf1756812293/task-b0f8e94b2c94578c-d37784e37891-01.json>)
- `a8e709bb533245339c09ae79ffaefb16/task-b0f8e94b2c94578c-62f3b4341e25-01.json`. [Task file](<C:/Users/micha/AppData/Local/LocalGPT/BenchmarkEvidence/a8e709bb533245339c09ae79ffaefb16/task-b0f8e94b2c94578c-62f3b4341e25-01.json>)
- `f77022f5ea094165a5d21bd357746aae/task-7648ee7265f3ff54-ebdb7e5dc01b-01.json`. [Task file](<C:/Users/micha/AppData/Local/LocalGPT/BenchmarkEvidence/f77022f5ea094165a5d21bd357746aae/task-7648ee7265f3ff54-ebdb7e5dc01b-01.json>)

### S4 exact Ollama pair

After the hosts restarted, `.66` returned 59 tags on Ollama `0.40.19` and `.74` returned 11 on `0.40.16`. The two exact `.66` tags matched the historical manifest digests. A direct Windows inventory request to `.77` still timed out. This leaves the Neo's current model store unverified. [Host inventory](<C:/Users/micha/AppData/Local/LocalGPT/src/artifacts/validation/nuts-7.9.4-ollama-hosts-after-boot.json>)

The new Windows Debug application build `7.9.4+c4b680800848f0cc06fee7cd00df2046a37d374a` ran the exact `.66` routes through Chat configuration → Individual model properties and benchmarking → Actions → Benchmark. The adapter used one low-latency C# task. The two base runs used five profiles with three tasks each, including the same low-latency C# task. Both matching task files record `ProviderHttpFailure` after one subject attempt. All 31 tasks recorded across the three runs had empty responses and all 31 corresponding application provider errors were HTTP 500 `unordered_map::at: key not found`. [Sanitized in-app results and report paths](<C:/Users/micha/AppData/Local/LocalGPT/src/artifacts/validation/nuts-7.9.4-in-app-exact-pair-serving.json>)

Ollama show metadata reports both as 19K F16 Llama GGUF models with the same template hash and zero explicit stop parameters. The tags reference distinct `FROM` layers. The LoRA-named tag has no separate `ADAPTER` directive. This is compatible with a merged export, whose derivation still needs proof. No new training was started. [Sanitized Ollama model metadata](<C:/Users/micha/AppData/Local/LocalGPT/src/artifacts/validation/nuts-7.9.4-ollama-exact-model-metadata.json>)

## Release decision

The historical ROCm run proves that the existing LoRA trainer performed a bounded rank-8 run and saved weights. Recorded evaluation loss fell from 5.61666 to 4.25735 over an identity exercise whose evaluation examples overlap the training fact family. That records training progress on the exercise. Improvements in role performance, C#, function arguments, real tool execution and Publisher work remain unmeasured. Release acceptance for the completed Squirrel learning cycle stays open. Neither source version has been published.

## NUTS completion handoff checkpoint

The initial handoff review covered versions 7.9.4 and 5.0.3. Its source fixes were recorded in `v7.9.5-checkpoint.1` and `v5.0.4-checkpoint.1`. The current continuation uses LocalGPT 7.9.5 and PublisherStudio 5.0.4 with the macOS build changes through `a2fd6e7e` and `55266719` respectively.

| Handoff correction | Verified scope | Outstanding acceptance |
| --- | --- | --- |
| D794-01 / CR06-A | Production formatter fixture passed with plain, fenced, chunked and escaped settings answers and literal HTML entities. The historical C# replay retained 15 correct answers and rejected 20 incorrectly accepted answers across 40 tasks. | Native settings benchmark from the normal UI. |
| D794-02 / CR03-C, CR06-B, F23 | Both entry points save pre-dispatch plans. The archive and export service recovered all three historical task identities with legacy fields unknown. Fixture coverage includes terminal precedence and reportless plan recovery. | Normal UI launch with calibration configuration, process interruption and cancellation, Chat rejoin and browser export. |
| D794-03 / CR06, F17 | One correct answer and nine provider failures retain ten operational attempts, one measurable answer and one correct answer. The report labels conditional quality and shows coverage counts separately. | Verify every denominator in the normal calibration and report UI, including unmeasured and independently verified effect counts. |
| D794-04 / CR08-A | The compiled classifier accepts the exact mixed StoryEditor capabilities, recognizes several required effects and rejects unsupported requirements. | Real context inventory with empty, unavailable and successful outcomes, including Keyaccount continuation behavior. |
| D794-05 / CR08-D | The linked goal checkpoint retains the authenticated requesting peer. The compiled SQLite query matched only the brokered document request and dedicated text proposal for that run, capability, peer and exact target. Matching dispatches expose work, correlation and original request message IDs where recorded. | Native document and StoryEditor approval fixtures, default/custom policy regression, and the authenticated consumer result join. |
| D794-06 / CR08-B, CR08-D | A completed local approval without valid dispatch identifiers stays unverified. PublisherStudio's native document creation reports the editor session, publication, page and object identities. Compiled session tests cover explicit and single-editor selection, ambiguity, unknown targets and failed callbacks. | Durable owner-confirmed proposal creation, apply, decline and correction. Verify native document creation and the required effect in the goal review. |
| D794-07 / CR07-B, CR09 | Reconciled both historical attempts against their persisted hashes, checkpoints and metrics. The compiled job monitor reports the controlling schedule for PyTorch and MLX. LocalGPT also displays the checked schedule before approval in Install. | Native Install preview, new jobs and save/reload on supported devices, and deployed artifact derivation and qualified comparison. |
| D794-08 / CR03-A | Strict review parser passed required field, type, range, duplicate, extra and rationale checks. Fallback evidence has its own classification. | Native two-review requirement, self-exclusion and timeout/provider failure receipts. |
| D794-09 / CR08-C, CR08-D | A compiled SQLite fixture found the exact run-scoped function after 65 unrelated approvals and excluded a cross-run record. Reopening refreshes deferred evidence under the existing goal lock. New dispatches retain the wire message ID to match the receiver's `ReplyToMessageId`. | Durable late consumer results and restart rejoin with several independent effects, wrong identities, duplicates and no repeated mutation. |

The PublisherStudio StoryEditor now declares its reviewable proposal boundary. LocalGPT verifies each required delivery capability independently against its dispatched work, wire request, correlation and Council run before closing a goal. Requests to apply text still require an applied or corrected draft receipt. The compiled gates cover proposal-only and applied outcomes, pending and declined states, wrong identities, independent effects, unfulfilled requirements, and reopening a completed checkpoint. Windows Debug builds passed for both apps with documentation generation disabled. Both Windows PowerShell 5.1 and pwsh passed the compiled gate. Native StoryEditor and document approval fixtures, ordinary learning observation, and the accepted prerequisite explanation remain open. [LocalGPT build](../../artifacts/validation/localgpt-7.9.5-verified-publisher-delivery-debug.log) · [PublisherStudio build](../../artifacts/validation/publisherstudio-5.0.4-proposal-boundary-debug.log) · [PowerShell 5.1](../../artifacts/validation/nuts-verified-publisher-delivery-powershell.log) · [pwsh](../../artifacts/validation/nuts-verified-publisher-delivery-pwsh.log)

### Delivery identity continuation

The downloaded 2026-11-29 handoff repeats the substantive completion request from the pasted text and adds the source index. This continuation changed both applications. LocalGPT excludes unrelated broker capabilities, other requesting peers, other targets and mismatched receipt destinations. Document target comparison uses the editor session GUID across valid text representations. Previous dispatch summaries without an original request message ID remain readable. A linked document goal without an explicit session remains unverified. The ordinary PublisherStudio document handler still supports choosing its sole open editor and reports the selected session along with the publication, page and object ids.

Both Windows Debug builds passed with full documentation generation disabled. LocalGPT had three existing nullable warnings. PublisherStudio had zero warnings. Final assembly SHA-256 values are `B1CAFC1DC345D02713937BF2F329C6BB53C23F21061DC96A94DA3DA79997CEC1` for LocalGPT and `39D905D9308AB54F4170F5D4CD6A611FFD1C363CB80485E2208F3B6136A035E6` for PublisherStudio. The paired regression passed in Windows PowerShell 5.1 and pwsh. It used compiled application services and isolated fixtures. The native browser approval and mutation flows and live training still require their live acceptance observations. [LocalGPT build](../../artifacts/validation/nuts-delivery-identity-debug.log) · [PublisherStudio build](../../artifacts/validation/nuts-document-owner-publisher-debug.log) · [PowerShell 5.1](../../artifacts/validation/nuts-delivery-identity-51.log) · [pwsh](../../artifacts/validation/nuts-delivery-identity-pwsh.log)

### StoryEditor receipt continuation

PublisherStudio `v5.0.4-checkpoint.2` persists the native draft review receipt. LocalGPT `v7.9.5-checkpoint.2` records the outgoing request identity before dispatch, accepts a late receipt only from the authenticated owner of the exact request, and reports the matched outcome when reopening a linked goal. The paired compiled gate passed under Windows PowerShell 5.1 and pwsh. It covers restart recovery, duplicates, mismatches, correction and dismissal. LocalGPT Debug compiled with three existing nullable warnings. PublisherStudio Debug compiled with zero warnings. Both apps started locally with the new assembly. Live owner approval and mutation, durable document creation, multi-effect completion and training remain open. [LocalGPT build](../../artifacts/validation/nuts-story-proposal-rejoin-localgpt-debug.log) · [PublisherStudio build](../../artifacts/validation/nuts-story-proposal-publisher-debug.log) · [PowerShell 5.1](../../artifacts/validation/nuts-story-rejoin-51.log) · [pwsh](../../artifacts/validation/nuts-story-rejoin-pwsh.log)

### Document creation receipt continuation

PublisherStudio `7dc50bdc` (`v5.0.4-checkpoint.5`) records the approved request before the editor creates the object and persists the exact editor, publication, page and object identities. LocalGPT `v7.9.5-checkpoint.5` joins the original or delayed response to the originating request and recovers the matched result when reopening the goal. The paired compiled gate passed in Windows PowerShell 5.1 and pwsh. It covers repeat attempts, wrong request identities, late editor completion after caller cancellation, and restart on both sides. Both Windows Debug builds passed with documentation generation disabled. LocalGPT had three existing nullable warnings and PublisherStudio had none. Native approval and creation, the positive goal completion decision, and multi-effect and prerequisite accounting remain open. [LocalGPT build](../../artifacts/validation/localgpt-7.9.5-document-receipts-debug.log) · [PublisherStudio build](../../artifacts/validation/publisherstudio-5.0.4-document-receipts-debug.log) · [PowerShell 5.1](../../artifacts/validation/nuts-document-receipts-51.log) · [pwsh](../../artifacts/validation/nuts-document-receipts-pwsh.log)

### Native Windows run on LocalGPT 7.9.5 and PublisherStudio 5.0.4

LocalGPT's Install page detected the Radeon RX 7900 XTX through ROCm and its training readiness check passed in the existing managed environment. A job launched and approved from LocalGPT trained `HuggingFaceTB/SmolLM2-135M-Instruct` with bf16, 15 training and four evaluation examples. The controlling budget was 60 steps, all completed. Evaluation loss was 5.23955 on the base and 4.18521 at the end. Reloading the saved 9,823,216-byte PEFT adapter independently reproduced the final loss. The approval audit recorded `localgpt.training.run` operation `071b2704-660b-411f-b53c-aafe22bacc81`. The metrics require an independent benchmark. No paired role, C# or function-call score was measured. This run covers one trainable local base and complements the earlier CR09 evidence for an already prepared AMD environment.

| LocalGPT workbench operation | Installed model | Observed artifact |
| --- | --- | --- |
| `64eb8582-71b4-43d8-a313-a53ac3ec2453` `localai.image.generate` | `stabilityai/sd-turbo` | 256×256 PNG, 132,373 bytes |
| `68db5e14-971e-46b4-b133-171fff9d6ed0` `localai.audio.generate` | `facebook/mms-tts-eng` | WAV, 152,620 bytes |
| `ff7d51f7-d51b-4fa2-882d-98589a04c449` `localai.video.generate` | `Erland/tiny-wan2.1-t2v-debug` | 256×256 nine-frame MP4, 58,205 bytes |

All three ran through the native workbench and exact approval flow. Each audit recorded Completed. These are generation observations. The CR08 timing, content, and PublisherStudio transfer and insertion assertions still require their own receipts.

LocalGPT accepted the generated WAV into a bounded Chat upload workspace and transcribed it with the installed Whisper tiny model `694966bb5dfecda8497d`. Operation `9fa1ac8e-9dd8-4179-9d37-e343ae0221ba` completed on PyTorch's `cuda` device interface in the AMD ROCm environment and decoded 4.768 seconds of audio. The transcript recovered the two-sentence test sample with an error in the opening phrase. The embedded browser's attachment picker timed out, so this check used LocalGPT's standard loopback upload endpoint and the in-application MCP gateway. It covers speech recognition and upload admission. The attachment picker itself remains unverified.

LocalGPT `55d42479` (`v7.9.5-checkpoint.4`) and PublisherStudio `a7c97453` (`v5.0.4-checkpoint.4`) add WAV to the existing authenticated media handoff. Both Release builds passed on Windows. PublisherStudio's native audio dialog sent run `f1e3ad24-fb26-45e1-a40f-792980df1aac` with `publisher-audio` and the explicitly selected `gemma4:e2b` on `.74`. No usable provider response or generation approval was recorded, and native retrieval reported that the Council ended without a generated file. The original PublisherStudio model preference was restored and verified after reload. [LocalGPT Release build](../../artifacts/validation/localgpt-7.9.5-linked-wav-release.log) · [PublisherStudio Release build](../../artifacts/validation/publisherstudio-5.0.4-linked-wav-release.log)

A native Chat run independently selected `gemma4:e2b` on `.74` and `gpt-oss:20b` on `.66`. Both Readiness calls used the exact hosts selected in Chat configuration, including the host-specific `gemma4:e2b` route while the same name on `.66` was unchecked. The `.74` provider returned HTTP 404 for that model. The test was stopped after observing both calls and the original Chat selections were restored.

LocalGPT's provider inventory returned 65 local entries and 59 and 11 from Ollama hosts ending in `.66` and `.74`. The count is by endpoint and includes repeated names. The Neo at `.77` was configured and its listener was unreachable during this run. Its external model directory and the LM Studio storage workflow were unverified. No Neo configuration was changed from this machine during the check.

The MacBook Pro host ending in `.81` advertised 46 models during the initial Ollama probe. The installed Windows Release UI displayed the typed URI but passed an empty value to Test Connection. With the updated provider editor binding, the Windows Debug app reached the host, saved it as an additional Ollama host, and retained it after reload. Chat configuration then exposed 47 models qualified to that host while pulls were still in progress. The primary host and explicit Chat model selections were preserved. Actual inference speed and the LM Studio host-save flow were not measured in this check. [LocalGPT Debug build](../../artifacts/validation/localgpt-7.9.5-provider-entry-debug.log)

The native direct-provider benchmark then selected only `gpt-oss:20b` on `192.168.178.81:11434`. Run `cb68c36fcc0a478c946be2e5625d3aa1` returned responses for all 15 tasks across five profiles. All five C# loop repairs and all five structured settings answers passed their deterministic checks. The first C# task took 43.310 seconds including 39.892 seconds to first provider text. The four subsequent C# tasks took 6.083–6.223 seconds end to end. The original Chat selection was restored. The run establishes working inference on this host and provides no comparative ranking against other hosts.

WP0 now records an optional portable scenario ID and positive revision plus a SHA-256 fingerprint of the executable inline definition. The direct-provider runner freezes that definition before dispatch and saves its identity with the plan and report. Existing inline JSON and held-out case fingerprints remain compatible. The compiled PowerShell gate passed in Windows PowerShell 5.1 and pwsh. Real function, knowledge, team and Council execution remains open.

On Windows with `RemoteSigned`, direct PublisherStudio Release invocation reached a dot-sourced helper with a `ZoneId=3` download marker and was rejected. The same compile passed with zero warnings and errors through the official Windows launcher's process-scoped PowerShell invocation. Both repositories now provide the matching `Clean-Build.cmd` entry point. Both launchers printed the preview and final counts and returned exit code zero with `-WhatIf`. This run did not delete files or modify machine or user execution policy.

The earlier checkpoint's Windows Debug builds passed with documentation generation disabled. Its default PublisherStudio build reached documentation staging and received a sandbox write-permission error. The prior Debug assemblies had SHA-256 `491E1C220DB9039A6BA8C9D141BE2B82374A41B2265E5B3C0593F758A7CA54B0` for LocalGPT and `C8997A35D23B7D53FCA708193666F96F265EE7123483CD18331C68A7F63AB123` for PublisherStudio. [Earlier LocalGPT build](../../artifacts/validation/nuts-handoff-localgpt-debug.log) · [Earlier PublisherStudio focused build](../../artifacts/validation/nuts-handoff-publisher-debug-focused.log) · [PublisherStudio default build](../../artifacts/validation/nuts-handoff-publisher-debug.log)

The focused PowerShell gate passed against both compiled assemblies in PowerShell 5.1 and pwsh, including PublisherStudio's 20- and 172-route parser controls. Browser Mermaid gates passed against existing built help for 12 LocalGPT and six PublisherStudio desktop/narrow layouts on Windows. The separate line-ending gates for both apps record successful LF/CRLF controls and rejection of collapsed labels. Native macOS documentation builds remain outstanding. [PowerShell 5.1](../../artifacts/validation/nuts-handoff-localgpt-focused-51.log) · [pwsh](../../artifacts/validation/nuts-handoff-localgpt-focused.log) · [LocalGPT Mermaid](../../artifacts/validation/nuts-handoff-localgpt-mermaid.log) · [PublisherStudio Mermaid](../../artifacts/validation/nuts-handoff-publisher-mermaid.log) · [LocalGPT line endings](../../artifacts/validation/nuts-7.9.4-mermaid-line-endings.log) · [PublisherStudio line endings](../../artifacts/validation/nuts-5.0.3-mermaid-line-endings.log)

Both historical ROCm receipts requested three epochs with a 60-step limit, batch size one and gradient accumulation four. Their saved trainer states reached 60 steps at epoch 15, with a scheduler epoch ceiling of 15. The 7.9.3 attempt `bf6d0d0f-ac39-4f4f-bd32-a248fd221cc4` used 14 training and four evaluation examples and recorded loss 5.6166639 → 4.2573552. The 7.9.4 attempt `729c3d8b-a414-4b67-ba1e-5d218a43b23c` used 13 training and three evaluation examples and recorded loss 5.8200812 → 4.2586579. Each reload matched its own post-training loss. Role, C#, function-calling and workflow gains remain unmeasured. [Historical attempt index](../../artifacts/validation/nuts-handoff-training-attempt-index.json)

Prelude B is blocked for the exact serving pair. Ollama `.66` again returned both historical tags with matching digests. The previous in-app requests remain the serving evidence. The conversion/import inputs and correlated server log are still needed to diagnose the GGUF failure and choose a concrete repair. After that, run one direct and one equivalent in-app request on the repaired exact pair and preserve the original failed artifacts. The Neo at `.77` timed out from Windows. Its configured model store and mounted contents are unverified and were untouched here. [Exact serving evidence](#s4-exact-ollama-pair)

### Resume in handoff order

1. Complete Prelude A effect reconciliation. In PublisherStudio's `OrganicWorkExecutor`, `OrganicResultStore` and StoryEditor proposal actions, persist the proposal and guarded apply, decline and correct transitions with the authenticated origin and exact target. Use the document insertion result's session, publication, page and object IDs to bind document creation. On LocalGPT, write the expected outgoing request identity before sending in the deferred/OneWire owner. In `OneWireMessageDispatcher`, join an authenticated result to that expectation by peer, capability, shared correlation ID, `ReplyToMessageId` and target, then rejoin the durable outcome in the goal owner's existing lock. The sender's spool work ID and receiver's work ID are different identifiers. Extend the gate with late results, duplicates, restart recovery, multiple effects and permitted prerequisite outcomes. Then run the native StoryEditor and document approval fixtures, including the caller's original explicit session and legacy custom policy preservation.
2. Continue the bounded Prelude B repair when the original artifacts and server diagnostics are available. Proceed on independent work while the exact comparison branch stays blocked.
3. WP0 builds versioned scenarios through the normal function, knowledge, team and Council owners. WP1 links and applies qualified model revisions with rollback. WP2 captures ordinary evidence and exposes candidates and reminders. WP3 persists and applies scoped guidance and a neural policy. WP4 creates attributable, family-isolated training data and validates deployment lineage. WP5 measures real business effects and maintains native artifact evaluators. WP6 verifies first-run preparation and recovery. All remain open in the CR and F tables above.
4. Run CR10's preregistered paired evaluation and ordinary activated reuse only when the previous acceptance dependencies are ready. The new version numbers, source delivery receipts and release readiness remain open.
