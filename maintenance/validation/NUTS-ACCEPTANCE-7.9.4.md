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
| CR07 | `Open` | Attributable dataset and separate persisted neural learner are pending. |
| CR07-A provenance and admission | `Open` | Link ordinary Council correction, project repair, approved source revision and custom Publisher workflow; keep allegations unapproved and classify outages as environment faults. |
| CR07-A isolation and invalidation | `Open` | Prevent exact and paraphrase leakage between family splits, invalidate on changed source/schema and track formerly protected examples. |
| CR07-B neural policy | `Open` | Train, persist, reload, restart and compare the neural ranker against the same bounded fallback using later ordinary requests and inference receipts. |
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
| CR10-A neural NUTS contribution | `Open` | Measure separately from weights against the independent fallback arm. |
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
| F17 | `Open` | Remaining training attempt status and checkpoint path presentation. |
| F18 | `Open` | Distinct Publisher failure reasons (CR08-D). |
| F19 | `Open` | Run-scoped compiler/runtime stage binding (CR05). |
| F20 | `Open` | Bounded discovery reaches omitted eligible modules (CR05-Custom). |
| F21 | `ImplementedAndVerified` | Demonstrated lexical false positives for the two built-ins addressed by CR06-A. [S1](#s1-builtin-scoring-and-replay) |
| F22 | `Open` | Direct-versus-native mode is labelled; actual native configuration and archive behavior remain open (CR03). |
| F23 | `Open` | All three observed legacy orphan files are recoverable. New interrupted-run arithmetic and export remain open (CR06-B). [S3](#s3-exact-nuts-json-and-legacy-archive) |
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
