# Chat and Council runtime

## Session boundary

A chat session combines a selected provider route, protocol profile, formatter, prompt configuration, function catalog, and bounded context. These dependencies are resolved through services and remain stable for the response stream.

Protocol profiles are stateless. They detect provider/model families and normalize only their own control markers. The response formatter owns presentation of thinking, final content, tools, code, and structured sections.

A Blazor circuit is a presentation adapter, not the lifetime of a Council run. [Reactive lifecycle and process equivalence](reactive-lifecycle-and-process-equivalence.md) records the UI attachment/unsubscription sequence and the boundary with server-owned Council work.

## Scheduled sessions

Open **Council calendar** at `/schedule` or follow the scheduling link in a team or a chat’s MCP settings. **New activity** opens a short form. **Edit details** shows the runtime controls shared with Chat. The single-model view omits Council-only settings. Copying prepared Council settings creates an independent plan. Each occurrence checks the selected provider and model revision again. Checkpoints, API schemas and 1-Wire peers are checked against the live catalogs.

- **Fresh session each time** starts with no prior conversation. Council memory and attached report data are separate settings.
- **Continue a saved chat** reads that conversation at execution time. A concurrent edit prevents the scheduled answer overwriting the changed chat.
- **Continue the last successful run in this series** starts a fresh chat on the first run. Subsequent runs use the last saved successful conversation in that series. Check the recipients before enabling this option.
- **Required answer text** tests for a case-insensitive phrase. A match alone cannot establish that the model created a file or carried out an action. Use file receipts or a separate review step for that.

The database stores each occurrence with a concurrency token. LocalGPT commits a running record and independently reads back its version, time and plan before dispatch. If the check fails, work stops. A missing result after dispatch is an unknown outcome. Inspect outputs and peer history before manually creating another run. Starting LocalGPT after an appointment shows a missed event. If several slots elapsed while offline, the first missed slot represents the gap. The next regular appointment is in the future. Editing that next slot keeps the series and its earlier results. Marking it read clears the inbox entry and retains calendar history.

The inbox uses a yellow warning for possible refusals, missing requested Council files and human review, and a red alert for missed or failed work and uncertain results. Refusal detection uses opening phrases and can miss indirect refusals. Declining an approval turns the result red and holds dependent work. If another operation consumed the approval, check the original work history before starting again. While a Council waits in **Approvals & team**, the calendar highlights the pending decision. Independent benchmark and folder exports without a Council review can still run. Each export receives its own database check. Only a completed occurrence unlocks a follow-up. Running, unknown, declined and unverified operations cannot release one. Scheduling a task never confirms a tool request or a generated application launch.

When you open an earlier appointment, the calendar checks the decision for that specific Council run. A recorded decline, a failed operation or a missing required answer appears in red even if an older version saved a successful answer. A different run in the same chat keeps its own status. Opening history leaves the original receipt intact and never starts work. Check any files and follow-ups already created before you decide whether to try again.

### Example workflows

1. Schedule **Benchmark report** hourly. Enter a relative folder such as `Benchmarks` and choose Excel. Select the planned entry, choose **Add follow-up**, then select **Report from folder** with Excel, Website and Chart image. Check that the input folder matches the parent and save to `Benchmarks/Summary`. Reports contain a checksum manifest. The follow-up verifies the files and includes the exact triggering report. The optional Council review uses the selected models and can receive the report data.
2. Schedule **GitHub knowledge review** for a public repository and branch. Enter a repository-relative expression such as `^docs/core/whats-new/dotnet-10/overview[.]md$` for `https://github.com/dotnet/docs`. Separate topics with semicolons, for example `dotnet10; dotnet; csharp`. Commas stay inside a single label. Check each label in the preview, review the changed files and digest, and optionally add an approval note. The note stays with this occurrence. Only the explicit approval action permits the selected import. Saved source passages still need editorial review. A Learning team can review the results. A linked **PublisherStudio Story and PDF** activity needs a connected document peer. Review both requests and check that both files return.
3. For an ongoing website project, select a Council team, enable downloadable artifacts and continue the series. Ask for idempotent hourly news, a joke and an image using one record per time slot. Verify the generated changes before approving a build or launch. Use **1-Wire capability** and select the connected PublisherStudio browser view. Review its advertised schema and select the intended enabled tab. PublisherStudio can inspect only the view its tab exposes. If the site is outside that view, test it separately in the browser. Approve the exact request in both applications when prompted.

   A queued inspection appears in yellow. Choose **Plan result check** on that entry to prepare a new request to the same peer for that command and tab. Review and schedule it. The check reads the existing result without repeating any browser input. If the tab or request identifier differs, the result turns red. Open **Browser result** to see a completed response while it remains available in the local 1-Wire history. A returned response still needs human review for content and layout.

## Council orchestration

A Council request is decomposed into explicit workflow steps. The runtime owns:

- team and member configuration;
- provider-qualified route resolution;
- preflight and readiness checks;
- role/task prompts;
- step ordering and cancellation;
- human questions and decisions;
- final-result composition;
- durable summaries and artifacts where appropriate.

The spooler represents queued/running work. Runtime classes describe reusable behavior or game actors, but they do not bypass the workflow service.

### Workflow execution modes

Council workflow steps can choose how role members consume the available AI hardware:

- `AllMembersParallel` allows up to the configured model-lane limit on each participating AI host. Separate hosts remain independent compute boundaries.
- `AllMembersSequentialOnEachAIHostParallel` is the default for newly created workflow steps. It creates one deterministic queue per AI host, runs exactly one member at a time inside each queue, and lets the host queues advance concurrently. The phase barrier still waits for every assigned member before the next workflow step starts.
- `AllMembersSequential` is the strict global chain. Only one member runs at a time across every host and later members may observe the earlier completed step output.
- single-member modes (`LeaderSingle`, `RoundRobinSingle`, `AssignedModelSingle`) select one exact participant according to the saved workflow contract.

The per-host sequential mode intentionally gives every member the transcript that existed when the phase began. It does not merge race-dependent output from another host into an in-flight peer prompt. Use strict global sequential execution when each member must review the immediately preceding member.

`AllowParallelHardwareRoads` controls additional CPU/GPU-road concurrency inside an AI host; it no longer collapses different physical/provider hosts into one global runtime lane.

## Deterministic completion

Models are probabilistic; step completion is not. The application evaluates whether a response contains substantive final content, whether required outputs exist, and whether a bounded recovery is allowed.

A verifier can add confidence or a warning. It cannot retroactively make an invalid primary result valid. Conversely, a failed verifier should not erase a valid result when the workflow contract treats verification as advisory.

## Human collaboration

Human participation is modeled as a request and decision flow with an exact question, boundary, status, and optional reuse scope. It supports:

- answering a Council question;
- choosing among alternatives;
- reviewing a proposed change;
- approving a bounded operation;
- contributing domain knowledge.

A human decision is bound to its context. It is not a global bypass token.

## DX functions

DX functions expose typed application operations to chat and Council workflows. The catalog describes parameters and capabilities. The handler/service still owns validation, policy, and execution.

Functions should return structured outcomes that distinguish:

- success;
- user decision required;
- capability missing;
- validation failure;
- execution failure;
- partial/reviewable output.

## Change reviews

Generated changes are stored as reviewable records rather than immediately applied. A review can include proposed files, diffs or replacement content, architecture findings, build instructions, execution evidence, and user decisions.

The workflow can approve a revision for testing without marking it released or deployed.

## Knowledge

Council knowledge is persistent but curated. Automatic context uses reviewed, active, non-expired entries whose provenance is acceptable. Source-backed knowledge is refreshed when its source hash changes. Raw uploads and model answers do not become trusted knowledge automatically.

## GameDirector reuse

GameDirector uses the same Council machinery for role-assigned world actors while retaining a deterministic authoritative resolver. This is an example of the intended architecture: generative proposals inside a strict application-owned state machine.

## Native automatic functions and the Council tool contract

The DXFunction handler registry and the per-provider *advertised function list* are different runtime contracts. Handler registration means a function exists, not that an Ollama participant can call it in its current workflow step. When diagnosing `The requested automatic function is not registered`, inspect `OllamaThinkingChatClient.ResolveRegistryFunctionName` **before** assuming that the upload workspace or DI service disappeared.

- **Unrestricted** (`automaticFunctionAllowList == null`): as in LocalGPT 5.5.0, all registered functions marked `AvailableToAi`, `SupportsDirectInvocation`, and `SupportsAutomaticInvocation` are offered as native functions. The central registry still enforces function policy and approvals.
- **Preferred tools** (normal team, nonempty list plus `dxai.tools.invoke`): named functions are offered directly; discovery/preview/invoke exposes the broader policy-approved catalog without advertising all schemas. The resolver also accepts an eligible known function name even if it wasn't preferred, as a direct-call compatibility path; registry validation is unchanged.
- **Strict tool allowlist** (explicit strict team/step or live game runtime): only the saved names can be called. The unrestricted broker is excluded from strict lists and the resolver cannot fall back to other names.
- **Disabled**: no native automatic functions are attached and no automatic function result should be dispatched. Neither an upload manifest nor a curator receipt constitutes a model-performed source-file read.

```mermaid
sequenceDiagram
    participant M as Council model
    participant O as Ollama tool adapter
    participant R as Scoped DXFunction registry
    participant W as Upload workspace service
    M->>O: Call chat.upload_workspace_files
    O->>O: Resolve current tool policy and canonical name
    alt Tool permitted
        O->>R: InvokeAsync(name, parameters, automatic=true)
        R->>R: Validate saved policy / approval
        R->>W: QueryFiles(workspace, pagination)
        W-->>R: Exact source paths
        R-->>O: Structured result
        O-->>M: Tool result (not a proposed call)
    else Strict or disabled tool
        O-->>M: Policy-scoped NotFound
    end
```

**Migration note:** Between the provided 5.6.1 and 5.7.1 source versions, a `null` tool list was reinterpreted as *broker-only*. LocalGPT 5.9.1 restores the unrestricted 5.5.0 behavior. Existing persisted Council team/step choices remain authoritative; no saved preferences or strict settings are rewritten during migration.


## Provider-native tool compatibility and workspace access

LocalGPT's uploaded-file reader is an **application capability**, not a Game Project
Development Team-specific feature. Direct chat and Council both use the same
scoped DXFunction registry and the same Ollama tool adapter. The runtime process
must not infer absence of uploaded files from a tool-name resolution failure.

```mermaid
stateDiagram-v2
    [*] --> AdvertiseTools
    AdvertiseTools --> NativeCall: Provider accepts tool metadata
    AdvertiseTools --> CompactRetry: 400/501 with large normal tool catalog
    CompactRetry --> NativeCall: Compact broker and file readers accepted
    CompactRetry --> TextualRecovery: Metadata still unsupported
    AdvertiseTools --> TextualRecovery: Provider model known incompatible
    TextualRecovery --> Registry: Recovered function call
    NativeCall --> Registry: Native function call
    Registry --> Policy: Resolve canonical name and authorization
    Policy --> ReadWorkspace: Authorized workspace reader
    Policy --> Reject: Strict/disabled/invalid call
    ReadWorkspace --> Continue: Concrete file content/result
    Reject --> Continue: Recorded failed function result
```

In unrestricted direct chat, the normal first attempt still advertises the eligible
function catalog. If a provider rejects a **large** native schema request, retry a
compact **shared** directory of DXFunction discovery/preview/invoke and the
`chat.upload_workspace_*` readers, rather than immediately disabling all native
tools. In text-only recovery, the compact directory avoids overwhelming a small
model's context; additional capabilities remain discoverable through the policy-
checked broker. An explicit strict workflow policy is **not** broadened.

The broker's invoke operation requires a preceding preview fingerprint; discovery
alone is not approval or proof of a file read. Each tool result must be returned to
the model, and the Council's separate source-evidence gate must observe a *successful
read* before accepting source-dependent conclusions. Resolution failures now log
a bounded tool name, provider model, and policy dimensions without exposing files.

The same runtime source files contain the direct-chat path. A successful static
inspection alone does **not** establish that a real Ollama/LM Studio model can
complete a chat or read a file: both need end-to-end provider replays.

## One-command release and development packaging

```mermaid
flowchart TD
    R[Build-Release.ps1 / Build-LocalDevelopment.ps1] --> P[Ensure repository packaging helper]
    P --> V{Cached NuGet tool package valid?}
    V -->|Yes| I[Install / select isolated tool]
    V -->|No| B[Build and pack from source]
    B --> N[Embed exact root license and notice entries]
    N --> H[SHA-256 notice verification]
    H --> I
    I --> D[Build application and DocFX/PDF]
    D --> O[Produce and validate deliverables]
```

No user-run package publication command is a precondition. A missing or corrupted
local NuGet helper package is rebuilt automatically; a rebuilt package must pass
its original SHA-256 license-content guard or the single build command fails.
The helper still owns its own version and its package version only changes when
that helper's distributed contents change.

### Council learning evidence and policy qualification

Ordinary Council execution records source and evaluator identities alongside the team, role and provider revision. The candidate service reconciles attributable observations into the application database. The review state controls how candidates appear in Chat. Human Collaboration authorizes consequential training and policy changes.

The neural policy journal stores the admitted evidence, family assignments, training recipe, learned parameters and versioned decisions. Ordinary configured role selection consults the applicable policy. A trial binds a source receipt to a sandbox execution and checks its observed output against the expectation fixed before dispatch. The transfer evaluator pairs baseline and candidate runs within each family, counts missing measurements in the planned denominator and reports a 95% family-level interval. The interval assumes independent families. Reviewers must group paraphrases and inspect the candidate's provenance before freezing a comparison.

### Initial provider-response timeout and cross-host recovery

Native Ollama Council turns have a separate initial response deadline in the existing `CouncilExecutionRuntimeParametersJson` policy (`maximumProviderStartupWaitSeconds`, default 120). Once the first inference request is accepted, the remaining original generation timeout applies. A startup timeout is route-specific infrastructure evidence, not model incompetence or proof of host failure. Configured unpaired parallel roles that permit alternate member recovery can hand off to an already successful selected same-model-tag copy on a finished host, through the existing host gate and the destination's own hardware road. Both attempts retain their actual provider identities. Other cases use bounded configured round recovery. No startup handoff repeats a request known to have reached model execution; approval and tool policy continue to apply. On user Stop, completed phase results are retained without dispatching deferred text-requested functions. Post-acceptance stalls and crash-durable in-phase recovery require further implementation.
