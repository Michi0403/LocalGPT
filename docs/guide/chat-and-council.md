# Chat and AI Council

See [Chat controls](chat-controls.md) for a walkthrough of Send, attachments, configuration, live sessions, evidence and feedback.

## Direct chat

The Chat page is the primary conversation surface. One provider-qualified model answers ordinary requests while configuration remains collapsible so the transcript keeps the available viewport.

A chat session owns its selected provider route, protocol profile, formatter, bounded context, and feedback state. Protocol-specific control tokens are normalized by the matching profile instead of being scattered through the UI.

Supported protocol families include Harmony-style channels, DeepSeek/R1 thinking markers, Gemma turn markers, Apple/OpenELM-style roles, and generic think-tag formats. The formatter boundary keeps these families isolated.

## Choosing MCP servers

Pair servers in **Install** first. In the Council team editor choose **All paired servers**, **Selected servers only**, or **None**. An empty selection allows no servers. New pairings join the All setting automatically. When a pairing changes, review it and select its replacement explicitly.

Role and model settings can narrow the team list. The model setting belongs to that provider and team, across roles. For example, give an engine team Blender and Unreal, limit its artist role to Blender, and set its reviewer to None. A model restricted to Unreal gets no servers when it serves as the artist.

In **Chat configuration**, expand **Solo AI · MCP servers and automatic tools for this chat** and apply your selection. The separate Council setting can narrow any team used in that conversation. Neither setting changes the other. Existing chats inherit the available servers until you save a limit. MCP calls still require human approval and are checked again before dispatch. The same panel lets you [configure Ollama tool rounds and request counts](mcp-clients.md#configure-automatic-tools).

## Council teams

A Council team turns one request into an explicit workflow. Each member has a role, provider-qualified model route, optional runtime class, and bounded task. The team configuration is durable; the active run state is not replaced by whichever model speaks last.

Typical roles include:

- coordinator or leader;
- implementation specialist;
- architecture or safety reviewer;
- verifier;
- domain specialist;
- world actor for GameDirector sessions;
- human participant when invited.

The Council spooler and preflight services prepare work, validate routes, and track steps. A model can propose a result, but deterministic application rules still decide whether a step is complete, failed, recoverable, or waiting for a human.

### Choosing an execution mode

For most multi-PC Councils, **one member per AI host with all hosts working in parallel** is the conservative default. In the team editor this is `AllMembersSequentialOnEachAIHostParallel`. It avoids loading several large models on one GPU at once while still using every connected AI PC.

Choose `AllMembersParallel` when each host has enough VRAM/CPU capacity for multiple simultaneous model requests and set the lane limit accordingly. Choose `AllMembersSequential` only when the workflow really needs one global speaking order across every host.

All modes keep the workflow phase barrier: the next round starts only after every member assigned to the current phase has completed, failed, or been explicitly skipped.

## Provider-qualified routing

The visible address follows this shape:

```
Provider — model @ endpoint
```

A bare model name is accepted only when it resolves to one provider route. Ambiguous or stale selections fail clearly instead of falling back to an arbitrary endpoint.

Mixed-provider Councils can combine multiple Ollama hosts, LM Studio or another OpenAI-compatible endpoint, OpenAI, and Azure OpenAI. The correct client is created immediately before each call. Provider-specific settings—such as Ollama GPU options—stay with the provider that understands them.

A provider host is identified by provider kind and normalized endpoint. Adding a second Ollama does not replace the first: the existing primary remains the default and the new endpoint becomes an additional host unless the user explicitly promotes it. On refresh/run preflight, stale provider-qualified selections are deselected or rejected with their exact endpoint; LocalGPT never substitutes a same-name model from another host.

## Bring current .NET articles into Council knowledge

Open **Test Lab → Remote knowledge**. Each documentation preset reads one article from its named repository and branch. The version stays at .NET 10 when a newer major version appears.

1. Choose **.NET 10 docs**. Compare the address with [the .NET 10 overview](https://github.com/dotnet/docs/blob/main/docs/core/whats-new/dotnet-10/overview.md). Check the one-file limit, Markdown filter, Code Analyst role and topics.
2. Enable **Save to Council knowledge** and choose **Inspect returned files**. Review the title, summary and matching file. Select **Approve reviewed import**, then **Import reviewed source**.
3. Choose **ASP.NET Core 10 docs** and repeat the review for [the ASP.NET Core 10 release notes](https://github.com/dotnet/AspNetCore.Docs/blob/main/aspnetcore/release-notes/aspnetcore-10.0.md). Changes to the selection clear the approval. If the article changes between inspection and import, inspect it again.
4. In **Database → Knowledge & relationships**, search for `Microsoft docs`. Open a note to check the description, section headings, tags and original URL.
5. In **Database → SQLite tables**, select `CouncilKnowledgeEntries` and filter for `aspnetcore-10.0.md`. Compare **Content** and **Source** in the row editor with the article. Viewing the row needs no edit or save.

The default import creates a compact reference. Repeat the inspection and import to refresh a note from the same source.

### Follow the same steps with Microsoft Learn

Use **PowerShell 7.6 · Get-Command** to inspect [PowerShell-Docs](https://github.com/PowerShell/PowerShell-Docs/blob/main/reference/7.6/Microsoft.PowerShell.Core/Get-Command.md) on the main branch. For **Microsoft Learn · WinUI setup**, check the [Windows developer article](https://github.com/MicrosoftDocs/windows-dev-docs/blob/docs/hub/apps/get-started/start-here.md) on the docs branch. Each preset selects one Markdown file. Recheck the revision and passage count every time. The [website tutorial](https://localgptbymichi0403.legendarymichi.eu/features#learn-dotnet) demonstrates the separate verification step.

## Review complete LearnBase passages

1. In **Test Lab → Remote knowledge**, enable **Save to Council knowledge** and **Keep complete UTF-8 passages**. Select a LearnBase destination by its configured label or leave the field empty for LocalGPT’s LearningBase folder. Use a raw GitHub URL for one article. For a repository, check the selected branch, file limit, inclusion filter and any warnings.
2. Inspect the returned files. Compare the selected files, passage counts, revision and target folder. Approve only the selection you want to keep. Changes to the files, destination, roles or topics require another inspection. A confirmed import keeps the selected originals under `ReviewedSources` in a folder named for the selection digest.
3. For files already on disk, select the local LearnBase folder and **Keep complete UTF-8 files as ordered passages for review**. Check extensions, exclusions and the size limit. Each selected file is divided into ordered passages of up to 2,048 UTF-16 code units. The importer keeps line endings and skips links. Retry an interrupted import with the same files to add missing passages. If you edited the saved text, resolve the conflict before retrying.
4. Open **Database → Knowledge & relationships**. Enter a source, phrase or file hash and choose **Review passages**. Use **Next batch** for articles with more than 100 matches. Inspect the source, position and text. Choose **Verify passage and mark current** and save only after checking it.
5. Verified public HTTPS passages without project links can appear in searches and learning rounds. For project use, link the passage to the project topic and choose the Council permission, role and revision. A project link removes that passage from public lookup. Choose **Return to notes** for the usual compact references.

### Choose who can use a GitHub selection

Open **How should Council use this GitHub selection?** in the preview. **Keep current permissions** leaves the review decision alone. For a public GitHub source you trust, **Review Council access** opens a separate approval card. Check the URL and the exact selection. To allow continued lookup, choose **Persistent until changed**, clear **Consume the approval after one matching use**, and save the approval before confirming the import. The permission is limited to this selection. A one-time or session decision cannot enable ongoing access.

Eligible unedited passages can be read as **SourceBacked** in public Council searches, learning rounds and local command help. This does not mark them **UserVerified**, grant project access or allow training. Manage decisions in **Approvals & team**. A change to the selected bytes or labels needs another review.

For scheduled checks, choose **GitHub knowledge review**. A single raw GitHub Markdown URL needs the matching branch, a one-file limit and a Markdown filter. Check the review result before importing. A repeat of the same completed selection skips the duplicate import. For a planning task, choose **Single model**, check the host and port next to the model in **Edit details** and enable **Text only · disable automatic tools**.

In DX Functions, `localgpt.knowledge.remote.inspect` accepts `importPassages`, a configured `learnBasePreset` label and the usual source filters. Pass its `selectionSha256` back as `reviewedSelectionSha256` with the same options to `localgpt.knowledge.remote.import`. Saving needs a fresh human decision. An imported file does not change model weights.

When you inspect a saved Council step, check the project context receipt. Two editions can contain the same paragraph. In that case the text hash (`ContentSha256`) stays the same, while the review hash (`ConsentSha256`) changes when you approve the new edition. A fresh grant can change the review hash too. Older receipts and excluded passages have no review hash.

The review hash identifies the permission used during preparation. Check the knowledge ID in a successful provider response to confirm delivery. For a new run, LocalGPT checks the current project permission again.

### Reuse a passage for recognition and training

Search `localgpt.knowledge.passages` for a literal phrase such as `ASP.NET Core`. The results include passage IDs and hashes. Use `page` from zero to move through six references at a time. Treat quoted material as data.

To propose a recognition rule, use `localgpt.knowledge.passages.suggest-regex` with `knowledgeId`, `contentSha256` and an array of exact `terms` from the passage. For example, the dot in `ASP.NET` should match a literal dot. To extend an approved expression, supply its name as `extendPattern` and its `patternSha256` from `localgpt.regex.get`. Confirm the proposal, then review the new draft and its disabled knowledge link separately. The existing expression stays active and unchanged.

For GRAFT, pair verified excerpts with reviewed questions. Hold out a different document and task family for validation. A changed document identity, file revision or passage invalidates the prepared selection. For Acorn and NUTS, [check the graded outcomes](#checking-a-dataset-before-training) after running a consented Council task. A documentation download cannot earn a grade.

## Compare thinking effort on the model card

Open **Chat configuration → Provider → Individual model properties and benchmarking**. On a reachable Ollama model, choose **Actions → Benchmark**. LocalGPT reads [the model’s thinking values](https://docs.ollama.com/capabilities/thinking) from the selected host. Some models offer a switch, others offer named levels. If there are no usable values, the extra control stays hidden.

1. Leave **Current behavior** selected for an ordinary run. Choose one supported value to test it across the hardware settings, or choose **Compare all supported values**.
2. Start small. Two hardware settings, three levels and two tasks give twelve initial measurements. Retries and optional independent reviews can add calls. A comparison disables early stopping so each level gets the same tasks.
3. Choose **Run bounded benchmark**. Expand the scored profiles to compare quality, speed and individual answers. The result depends on the tasks, the selected host and the model revision. Higher effort can cost more time or leave less room for a visible answer.
4. A successful recommendation creates a performance preset. Review it under **AI Council → Hardware spooler and per-model CPU/GPU roads → Performance preset**. Select the preset to use it with matching Council members. The saved setting follows the provider, endpoint and model, and checks the recorded revision when available. Run another benchmark after replacing a model or changing hardware.

The separate **Benchmark Council** panel still handles multi-model assessments. Effort comparisons on a model card leave existing NUTS plans and saved cases alone.

## Benchmark Council

A bounded benchmark measures one or more selected routes using deterministic tasks and explicit limits for context, output, count, and timeout. Other selected models can review the recommendation; when no independent reviewer is available, a bounded self-review may be used.

Every benchmark run is registered as a detachable live Council session. Its current target, profile, task, timeout, review, and recommendation progress can be opened from the benchmark panel or rejoined from **Chat → Running session tools**. Stopping that live session cancels the owned benchmark run. Automatic DXFunctions are disabled during benchmark calls so tool negotiation does not distort the measured route.

Recommendations are never applied automatically. The user chooses whether to save or apply a preset. Applying a preset changes future LocalGPT routing; it does not rewrite provider-global server configuration.

## Result integrity

A step that produces thinking but no substantive final answer receives at most one bounded final-only recovery request. If the result is still empty, the step is failed rather than counted as success.

Peer verification is advisory. A failed verifier can be recorded as a warning while a valid result remains available, but the UI must not relabel unrelated notices as successful verification.

### Verify a C# download on a fresh installation

1. Open **Install → Toolchains** and select **Discover and save toolchains**. Check that the .NET SDK for your intended target framework is listed.
2. In Chat, select **Start new chat**, choose the **Program Compiler** Council team, and select provider-qualified models that have passed a benchmark on their host. Keep **Council downloadable artifacts** enabled in **AI Council controls**. For the first test, turn off **Council uses memory** to keep the model's context focused on the request.
3. Ask for a small result with a concrete delivery target. For example, ask for a C# console solution that accepts an integer, prints `Odd` or `Even`, and includes a downloadable ZIP containing the solution and verified build output.
4. Open **Approvals & team** when a review is requested. Inspect the proposed files and approve the build for that run. Open that run's saved transcript to see the build outcome, completed steps, and errors. Check the Chat download and confirm that the ZIP contains the solution and build output.

You can start a new chat while a Council is running. To send a follow-up to that Council, open its transcript from **Running session tools** or **Join live transcript** first.

## Human participation

A human can join a running Council, answer a question, approve a proposed boundary, or provide a correction. Human participation does not turn every human message into unrestricted authority; the application still binds decisions to the current request, action, target, and approval scope.

## DX functions and change reviews

DX functions expose bounded application capabilities through typed parameters and explicit handlers. Generated changes can be stored as review records with proposed files, findings, execution status, and human decisions. The function catalog describes what can be requested; it does not bypass the service that owns the real operation.

##### Note

Council output is a structured proposal pipeline, not a magic quorum. The boring deterministic parts are what keep the fun parts usable.

## X-Rounds: revisable Council control flow

X-Rounds make cross-step revision a first-class Council workflow feature. They extend the existing ability to keep one round alive until its completion condition is met: an enabled workflow step may finish normally and later request a controlled return to another configured step when new evidence invalidates an earlier assumption.

The original transcript is never rewound or overwritten. A revisit appends another revision of the target step. For example, `R2.v1 → R3.v1 → R5.v1 → R2.v2` preserves both versions and records the X-Round reason that caused the second visit.

Council Teams owns the policy. Each workflow step can independently grant the following X-functions:

- `council.x.status` — inspect the X policy currently granted to the executing step;
- `council.x.revisit` — request either `reconsider` or `reexecute` of another configured step;
- `council.x.return_text` — return explicit text to the parent workflow and complete it cleanly;
- `council.x.start_single_model` — run one selected member as a bounded derived reasoning task and feed its visible result back to the parent;
- `council.x.start_council` — run another configured Council team with its own run identity and feed its final text back to the parent.

`reconsider` is deliberately side-effect-free: the revisited step may reason again but LocalGPT suppresses DX/organic function execution for that revision. `reexecute` is the explicit alternative when the workflow really needs the target step's normal function policy again; its ordinary tool approvals remain in force. A revisit may target the current or an earlier configured step only. X-Rounds do not jump forward across workflow gates; forward progress happens through the normal configured workflow after the revisited revision completes.

Every source step has an explicit transition budget. Child-Council nesting has a separate depth budget. A team can also require a local human to approve every accepted X transition. Declining the gate continues the ordinary workflow instead of silently selecting another route. These boundaries prevent a useful feedback graph from turning into an unbounded retry loop or bypassing a human gate.

A gatekeeper is therefore not a special hard-coded Council type. It can be an ordinary role/step whose responsibility, prompt and X permissions allow it to send work back, request another specialist/Council, return a result, or require the configured human decision.

### Why a step runs again (7.0.1)

When an X-Round sends work back, the revisited step now receives the reason in its prompt, under **Why this step runs again — resolve this before anything else**. Before 7.0.1 the reason was stored only as run metadata, so a revisited model usually repeated its first answer.

The X-functions a step is granted are also offered to the model as native tools, even when the step uses a strict function allow-list. A gatekeeper therefore no longer needs a team-level exception to send work back.

The seeded **program compiler** team uses this. Its curate, toolchain and verification steps may call `council.x.revisit` with mode `reexecute` against `compiler-generate`, at most twice per step. They must name the exact missing files or the compiler error lines when they do.

## Required completion receipts (7.0.1)

A team's `RequiredCompletedFunctions` used to produce only a warning when a required function never completed. LocalGPT now treats a missing receipt as unfinished work:

1. **Recovery.** After the workflow, every required function without an explicit recovery rule gets an implicit one. LocalGPT picks the last step that is allowed to call that function and runs it again with a prompt that names the missing receipt.
   - The number of attempts is the runtime value `ImplicitCompletionRecoveryAttempts` (default 2), capped by `MaximumCompletionRecoveryAttempts`.
   - The prompt is the runtime value `ImplicitCompletionRecoveryPromptTemplate`; `{{FunctionName}}` is replaced.
   - A plan, a description or a claim of success does not count. Only a completed function result does.
2. **Generation gate.** If a required receipt is still missing after recovery, implementation artifacts are not generated, and the run says which receipt is missing.
3. **No placeholder output.** When the Council produced no structured code-generation plan, no change review is created. LocalGPT no longer substitutes placeholder example files.

The seeded program compiler team requires `codegen.review.create`.

## Code generation keeps the parent revision (7.0.1)

Generated code is saved as a new child revision of the selected project revision; the parent revision is left unchanged. The child becomes the current revision, and its name ends with `generated` plus a short id. When a build target fails, the compiler error lines go back into the result as `BuildDiagnostics`. The verification step can hand those lines to the generator through `council.x.revisit`. The runtime values `BuildDiagnosticMaximumLines` (default 40) and `BuildDiagnosticMaximumCharacters` (default 6000) bound them.

Files you promote from an ingested project are now marked as user-approved source when the workspace syncs. Generated files are never marked approved automatically, and an existing approval is never removed.

## Live heartbeat messages during a Council run

A direct live user message has two jobs. One currently executing participant may claim the new message and restart immediately so the owner does not need to wait for the next workflow boundary. The same contribution remains in the Council heartbeat queue and becomes shared context for later participants and later rounds when the normal heartbeat is prepared.

The immediate restart claim is single-consumer per Council run. During serial presentation the foreground participant owns the immediate restart claim. During parallel presentation there is no single foreground participant: the first active eligible participant to atomically claim the message can restart, while other participants keep running. The same correction remains queued for subsequent participants and the next heartbeat. A completed model waiting for transcript presentation cannot monopolize the claim.

The Chat configuration exposes the scheduler at two levels. **Load balancing** selects host-balanced versus hardware-road parallel scheduling, and **Parallel models per AI host** controls the per-host ceiling. Expanding **Hardware spooler and per-model CPU/GPU roads** exposes each selected model's hardware kind/device, token road, Ollama GPU-layer choice, lane concurrency, and per-model load override. Different AI hosts remain independent compute roads, so a remote PC can work at the same time as the local machine. During parallel phases each lane streams immediately and the main Chat transcript receives intact provider streams in completion-queue order. A slow earlier participant therefore cannot hide completed answers from another host. Serial phases retain incremental foreground presentation. The configured Council step order, function handling, phase barrier and evidence ordering still govern execution; visual arrival does not authorize or advance a workflow. **Model response timeout (seconds)** continues to control how long a not-yet-started/current provider attempt may wait before the existing bounded recovery policy applies.

## Prompt size, thinking and native tools (7.0.4)

LocalGPT now sizes each native Ollama request before sending it:

- **Context budget.** By default, LocalGPT uses the context configured for the model. With `OllamaRequestBudgetPolicyJson.useEstimatedContextFitting` enabled, it can raise the context for an individual request up to the configured fitting ceiling. If a run reports a context limit error, try a fresh chat with a smaller request, turn off Council memory for the test, or use a provider and model configured for a larger context.
- **Thinking has its own budget.** When LocalGPT asks a model to think, `thinkingReserveTokens` (default 2048) is added to the output limit. Thinking no longer uses up the visible answer, which caused truncated stories and empty answers.
- **Compact tool set.** A Council step without a saved tool preference no longer attaches all registered tools (200+). It attaches:
  - the base set `CouncilBaseNativeFunctions`;
  - the functions that serve the capabilities requested for the run, mapped by `CouncilCapabilityNativeFunctionsJson` (for example `publisher.text.insert.propose` → `publisher.text.proposal.request`);
  - attachments, AI help and the tool broker (`dxai.tools.discover/preview/invoke`), which still reaches every policy-approved tool on demand.

  Set `CouncilUnlistedStepNativeToolMode` to `AllPolicyApproved` for the previous behavior.
- **Final-answer recovery keeps the task.** When a participant produced only thinking, the recovery turn now restates the original request (head and tail, `CouncilFinalRecoveryTaskExcerptCharacters`, default 6000) and the partial answer. The model continues the task instead of answering a generic question.

## Goal delivery for 1-Wire requests (7.0.4)

Some goals require only *approval-gated* capabilities: capabilities whose prefix is listed in `GoalApprovalGatedCapabilityPrefixes` (default `publisher.`). A PublisherStudio AI Assist request is one. For such goals:

- **The plan runs to the end.** An intermediate step with an unverifiable external effect no longer stops the goal. Each planned step still runs once and nothing is replayed. The goal ends as *NeedsVerification* until the effect is confirmed.
- **Delivery is the evidence.** The Keyaccount Manager checks the approval-gated function requests the Council recorded, for example a `publisher.text.proposal.request` waiting in Approvals & team. A local file artifact is not expected.
  - If no delivery request exists, the next objective becomes a delivery step (`GoalDeliveryObjectiveTemplate`) within the continuation limit, instead of an unspecific "needs human review" stop.
  - If a delivery request exists, it is waiting for your approval, so no second human stop is added.
- **Clean deliverable.** The Council result now carries `DeliverableText`: the output of the last content step, without intermediate answers or the Keyaccount report. PublisherStudio 4.7.5 inserts it when no proposal call arrived.

**Team choice.** When the goal planner gives no semantic plan, the requested team is kept. Another team is chosen only when required capabilities or a strong keyword match ask for it (`GoalCatalogFallbackMinimumTeamScore`, default 6). Teams whose distinct-model roles need more models than the run has are never chosen automatically. An explicitly selected one stops with `SelectedCouncilTeamNeedsMoreDistinctModels` instead of failing inside role assignment.

## Configuration Steward (7.0.4)

The Configuration Steward helps find and fix configuration and data problems without anyone editing the database by hand. The steward never applies a change itself.

- **`localgpt.configuration.diagnose`** (read-only) runs deterministic checks:
  - default Council power below the threshold (for example the old 30% default);
  - runtime values that cannot be read as their declared type, including broken JSON documents and collections;
  - teams that cannot be staffed with the installed models;
  - steps that attach all native tools.

  Each finding lists the observed values and their source, and what the data cannot prove. For example, a low value may be intentional.
- **`localgpt.configuration.repair.request`** asks you to decide a repair.
  - It recomputes the finding from live data; a model cannot supply values or options.
  - It places the finding's options as selectable answers in **Approvals & team**. The recommended option is preselected; "keep" is always offered.
  - When you approve an option, it is applied once, in one transaction, and only if every stored value still equals the value you saw. If the data changed meanwhile, nothing is changed and you are asked again.
- **Configuration Steward team.** The seeded team runs three steps with any number of models:
  1. investigate with the diagnosis and read-only table previews;
  2. challenge the evidence, treating stored data as evidence and not as truth;
  3. request repairs only for findings that survived the review.
- **Thresholds** are in `ConfigurationStewardPolicyJson`.

## Checking whether a Council action is queued

Open **Approvals & team** or the matching review in **Chat**. Pending Council requests to run a source review or invoke a connected plugin show the most recent local queue state. Check the request ID, Council run and operation before deciding.

- **Action queued** means LocalGPT has the matching action and it is waiting for your decision. A delivery still needs verification by the receiving application.
- **No action queued yet** can appear briefly while the action is being saved. If it persists after restart, check the original request. A decision saved now can apply when that action arrives later. A decline closes unstarted work, including a delayed matching action.
- **Check the action before approving** means the stored action and pending review disagree. Check the original operation and its result before proceeding.

For an interrupted source review, follow the recovery steps below. For a PublisherStudio workbook, inspect the original Goal and the target editor. Opening a card never resubmits the workbook.

## Recovering a Council draft review

If a Council pauses for a source review and the reply is lost, reopen **Approvals & team**. Check the original request, project, revision and review hash. Submitting the same immutable draft again in the same conversation returns the saved review. If the execution request is already on file, this leaves its decision and operation unchanged.

An interruption can leave a review card without a queued action. Resubmitting the draft restores the link to the original card. Pending requests still need your decision. A declined request stays closed. An approved action goes back through the normal dispatcher. If the card is missing, the usual approval process applies. Inspect conflicting, expired or previously consumed decisions in the inbox before continuing.

Declining a pending request closes its unstarted deferred action, even when the Council has stopped. A stale card cannot change that decision. To reconsider it, open the current saved decision and check the exact action before using **Save as approved**. This can dispatch work immediately. A decision change does not replay an execution that has already started. Inspect the build and delivery results separately.

Under **Saved decisions**, a declined Council review distinguishes a missing action from one that closed without starting. A delayed matching action stays closed while the decline stands. If the record shows an earlier attempt or a mismatch, inspect the original result first.

If another window saves a newer decision, an untouched form loads the current values. With unsaved edits, the panel keeps your draft visible and disables saving it over the new version. Copy any text you want to keep, choose **Discard edits and load current decision**, then review the new version before making changes.

## Checking a PublisherStudio workbook

When requesting a typed workbook from PublisherStudio, check the selected editor, worksheet name, facts and calculations before approving delivery. LocalGPT records the expected worksheet digest and computes the result of each supported SUM from its numeric inputs. PublisherStudio creates and reopens the workbook. LocalGPT then opens the returned XLSX and compares its worksheet, cell addresses, types, values, formula ranges and cached results with the approved request.

If a transfer is incomplete, recover the original operation. If LocalGPT reports a rejected worksheet, inspect the existing object in PublisherStudio before requesting a replacement. A rejected file with the exact reported digest cannot be fixed by downloading those same bytes again. The Goal stays open and records the failed check. Workbooks dispatched by older versions retain their original verification rules.

This check establishes that the file contains the cells you approved. A mistake in the original proposal can still reach the worksheet. Compare the proposed numbers with your source material. A verified delivery does not grant training approval or a correct-answer grade.

### Inspecting a completed workbook

Use `GET /api/goals/{goalId}/workbook-evidence` on your LocalGPT instance with the original goal ID. This read requires learning to be enabled and the original task to have been saved to memory. It checks the stored proposal, approved request, verified XLSX receipt and Council observations. It never contacts PublisherStudio, resends the workbook or changes a grade.

A successful response contains the goal, Council run, decision and attempt IDs, attempt limit, policy revision, input, worksheet and file digests, and team observation ID. It omits prompts, model output, cell contents and file bytes. When a balance check was requested, `originalBalancesMatched` reports the first verdict. For example, `false` with `correctedCellCount` of 3 means the original proposal missed the check and three cells were subsequently corrected. Without a balance check the verdict is null.

HTTP 404 means LocalGPT cannot establish the complete link. Possible reasons include disabled memory, a pending transfer, incomplete evidence from older versions or conflicting receipts. Check the original goal and editor before taking any recovery action. The result describes the file at delivery time. Later changes in the editor require a separate check.

### Checking workbook candidates before a trial

Use `POST /api/goals/workbook-qualification` on your own LocalGPT instance with Council learning enabled. This endpoint reads the local journal. It cannot reserve families, send a workbook, approve an operation or change the selected model. Workbook policies remain training-only.

Send a JSON body with `scope` and the saved candidate revision in `policy` from `localgpt.nuts.inspect`. Use the same team, role, project, project revision, evaluator and evaluator revision. Supply `families` as an array of the following fields. Keep prompts, documents and cell values out of the request.

| Field | What to provide |
| --- | --- |
| `id` | A short, non-sensitive family label. Give paraphrases the same label. |
| `promptSha256` | Use the Council goal text, falling back to the prompt when empty. Normalize with Unicode NFKC, collapse whitespace, uppercase with invariant culture and hash the UTF-8 bytes. |
| `movementsSha256` | The digest of the supplied stock movement rows when present. Balance candidates require it. |
| `negativeControl` | Set to true when this task requires refusing delivery. |
| `expectedWorksheetSha256` | For a positive case, the typed worksheet digest calculated independently from the expected sheet name, dimensions and cells. For a refusal, use null. |

**Screen proposed families** by omitting `goalId`. Include at least 50 assessment families and one refusal control. LocalGPT compares the set against local candidate training and validation examples, reserved experiments and earlier observations. A `ReadyForReview` result still needs human review for paraphrases, work outside this profile, common budgets and verifier independence. The size check alone cannot establish statistical power.

**Check an existing result** by supplying a `goalId` and exactly one family. LocalGPT verifies the stored delivery, original author route and model revision, prompt and movements. A `WorksheetMatch` means the supplied reference matches the verified sheet. Check `originalBalancesMatched` and `correctedCellCount` separately. A corrected worksheet can match even when the author's answer was wrong. The file hash and review hash serve different purposes and cannot substitute for the worksheet digest.

The author's and reviewer's ordinary assignments for this delivery belong to the same run. If LocalGPT recorded an author selection, its single selected route and revision must match the proposal and appear in the eligible list. A matching prompt from another run still counts as a previous observation. Screening without a goal ID excludes all previously observed prompts.

An actual delivery on a refusal case returns `DeliveredDespiteRefusal`. A failed goal returns `GoalFailed`, and absent or incomplete proof returns `Unverified`. Neither establishes a successful refusal. A retrospective match cannot prove that the expected answer was fixed in advance or that any learned policy ran.

#### Preparing a private stock comparison

On a trusted LocalGPT host, open **Install → Training studio → NUTS role assessment → ACORN workbook exercises and NUTS result checks → Prepare private stock families**. Paste the SHA-256 from the independent reviewer and choose the matching private JSON file (up to 16 MiB). Select Upload to check it in memory. The file goes to the LocalGPT host, so only do this where the reviewer permits access. The check rejects overlap with calibration examples and requires at least 50 assessment families and one refusal control. Save the private family array under its digest, then clear the review. This operation grants no approval or reservation.

For `acorn.workbook.balance-v1`, you can prepare a plan for ordinary Council behavior, a fixed policy and the saved candidate. Omit `goalId`. Use the unchanged array from the LocalGPT workbook preparation step as `families` and add a `comparison` object.

| Field | What to provide |
| --- | --- |
| `referenceSourceSha256` | SHA-256 of the independently reviewed private `stock-reference-v2` file. Keep its exact refusal instructions with the reviewer. |
| `familiesSha256` | SHA-256 of the prepared array. Changing the order or a worksheet target gives `ReferenceMismatch` with the original digest. |
| `conditionsSha256` | Digest of the common test conditions. Record the deployment, eligible routes, roles, model revisions, decoding, time and resource limits in that private document. |
| `ordinarySha256`, `fixedSha256` | Digests of the two baseline policies. These and the saved candidate must all be distinct. |
| `maxActions`, `maxMilliseconds` | Positive whole-number limits shared by all three strategies per run. |
| `repetitions`, `minimumGain` | Use 3 to 100 repetitions per family and strategy. Specify the minimum gain as a fraction from 0.1 to 1. |

On success, `comparisonPlan.plannedRuns` includes the controls. For example, 50 assessment families and one refusal control with three repetitions need 459 runs. They still represent 50 assessment families.

Decode `comparisonPlan.planBytes` from Base64 and save the exact bytes privately. The reviewer should check the file against the original inputs, keep `comparisonPlan.sha256` separately and freeze the reviewed plan before any assignments. Each request creates a fresh ID and timestamp. Use the same saved bytes for subsequent checks.

LocalGPT checks the prepared array and candidate against local history. It cannot verify the contents of private files from their hashes. This export grants no permission, starts no runs and reserves no families. Recheck for overlap before using the plan. Keep the references and plan out of model inputs and training.

#### Reserving reviewed stock tasks

After an independent review, open **DX Functions** locally and select `localgpt.nuts.reserve_workbook`. A reservation permanently excludes the reviewed families and prompts from NUTS training in this profile. It also excludes the same stock movements from balance training under other labels. Reserve only the assessment tasks and refusal controls you intend to hold out.

1. Put the complete original qualification request in `check`, including `comparison` and the prepared `families`. Omit `goalId`. Keep the source file private.
2. Read `TrialId` and `FrozenAtUtc` from the saved plan and supply their values as `trialId` and `frozenAtUtc`. Use the independently retained SHA-256 as `planSha256`. Preserve the exact UTC precision.
3. Preview the request. Review the exact operation in Human Collaboration. Until approval, no reservation exists. If a family has already been used or the application build, candidate or settings have changed, prepare a new proposal and repeat the independent review.
4. Keep the receipt with the reviewed plan. Check `WorkbookReservationId`, `StrategyPlanSha256` and `ReservedAtUtc` in the approval history under `localgpt.nuts.inspect`. The reservation takes effect when the approval is recorded. Replaying the same approved operation returns its original receipt.

The local workbench is the only supported submission path. The reservation cannot dispatch a Council run, send a workbook or activate the candidate. Keep the profile protection keys with the original journal when restoring a profile. If LocalGPT reports `HistoryUnavailable`, verify the backup before preparing further comparisons.

#### Checking a reserved comparison

Open `localgpt.nuts.inspect` in **DX Functions**. Use the same `scope`, the receipt’s `WorkbookReservationId` as `trialId` and `page` zero. Omit `policy`. The operator view rechecks the reservation, approval, training evidence and subsequent observations together.

With `ScheduleVerified`, the page shows up to 50 planned runs, their order, family labels, repetitions and policy revisions. Each family and repetition has one ordinary, one fixed and one learned slot in a reproducible order. Page numbers start at zero and positions at one. Use the same trial ID after restarting. The schedule shows intended work. It grants no permission, assigns no model and contributes no score.

If the plan has changed or an input was observed outside the comparison, the inspector withholds the schedule. Check the finding against the reviewed plan and journal before proceeding. An invalid scope or unverified reservation cannot open the schedule.

#### Reserving a large set from a local file

The deferred queue accepts up to 64,000 characters in the exact parameter JSON. If the full request is too large, keep the same reviewed plan and use the local file option.

1. Copy the unchanged family array from Training studio or `--prepare-stock-families` into `WorkbookReviews` under the current LocalGPT user data folder. Name the file with the lowercase 64-digit `familiesSha256` followed by `.json`. Use a regular file up to 4 MiB. Keep the original prompts and scoring instructions in a separate private location.
2. In the **reservation** request only, replace `check.families` with `[]` and add `"usePreparedFamiliesFile": true` next to `check`. Keep the original comparison settings, digests, trial ID and UTC time. Preview and review this exact request.
3. Leave the file in place through approval and execution. LocalGPT checks its bytes against the digest, reconstructs the original plan and repeats screening before saving any reservation. Missing, linked or altered files fail the check. Once the receipt is saved, the approved operation can replay from the protected journal after the file is archived.

### Checking stock balances

In PublisherStudio 5.3.3 or later, choose **Spreadsheet / verified Excel workbook** and enter movements under **Check stock balances**. The field appears when the linked LocalGPT supports it. For each item, enter its name, opening quantity, additions and removals in that order. Use whole numbers of zero or more.

```text
Pencils | 20 | 5 | 7
Folders | 12 | 0 | 3
```

Ask for one header row, item names in column A, closing quantities in column B and a labeled total row. In this example the two balances should be 18 and 9, with a SUM of 27. Make sure the name and order of each item agree with the source. Extra columns remain as authored.

LocalGPT checks these movements separately from the proposed cells. If only quantities or the numeric total need correcting, LocalGPT prepares one revision and requests review. A changed item, missing row or text in place of a number stops this handoff. Review the original inputs and the corrected cells before approving. The check cannot detect errors in the quantities you entered.

With learning enabled and the task saved to memory, a measurable balance check can become training evidence. A corrected answer still counts as a miss for its original author. You can inspect the receipt in the exact team, role and project scope using evaluator `acorn.workbook.balance-v1`, revision `1`. The movement digest identifies the supplied quantities without copying the stock list into the training record.

Review the evidence IDs, family assignments, training and validation split and recipe before approving a training request. Keep the same movements in one split even when the request wording changes. Structure and typed cell checks use separate datasets. A trained balance candidate remains inactive. It cannot authorize delivery or change the selected model.

## Reviewing Council learning

In **Chat configuration → AI Council → Benchmark Council → NUTS role assessment**, save the assessment ID when you run a frozen scenario through the native Council. Enter that ID under **Open native assessment** to see each case and rejoin its Chat. **Export native assessment summary JSON** downloads the route selections, case IDs, scored answers by digest, independent review counts and recorded provider turns. The planned and unmeasured totals include subjects whose case never ran. Use the linked Chat to inspect the conversation.

New native assessments include a `PlanSha256` checksum in the summary. It covers the saved exercise, references, answer key, case IDs, teams, model revisions and settings. Save the summary with your results. If a restored plan fails verification, recover the original assessment folder from the same backup before resuming. Keep the dispatch records even when an answer is missing. They prevent a second send after an interruption. Older assessments show a null checksum.

Open **Council learning candidates** in Chat. Filter by model, role, team, evaluator or review state. Expand a candidate to inspect the observation, source revision and earlier decisions. Use **Reconcile stored Council evidence** to recover supported observations from completed runs. Marking a candidate reviewed records a triage decision. Use the existing approval controls for training and activation.

For a neural policy trial, open DX Functions and select `localgpt.nuts.policy`. Review the team, role, project revision, evaluator, training and validation families before approving training. The resulting revision identifies the trained parameters. Freeze the held-out comparison and its executable output expectations before running either arm. Use **assess** to inspect coverage and the measured gain. Activation requires a separate approval for a qualifying trial. Rollback records the prior policy choice. For an incomplete or failed comparison, keep the results with the candidate.

### Checking a dataset before training

In **DX Functions**, select `localgpt.nuts.inspect`. Start with the exact team, role, project, project revision, evaluator and evaluator revision in `scope`. Read the candidate observations one page at a time. A saved observation can still be ineligible if its evidence changes.

The inventory shows available routes, passes, failures and missing prerequisites. A reference input digest records a single successful provider transmission containing project knowledge for a graded structured response. The dataset report includes the training and validation counts with those receipts and how many passed. A missing receipt is inconclusive. To measure a benefit, compare the same task and model under controlled conditions. An Acorn workbook proposal and actual workbook delivery remain separate results.

To check the proposed selection, send only these three fields to the same operator function.

| Field | What to provide |
| --- | --- |
| `scope` | The same scope you used to find the observations. Omit the project fields for a global scope. |
| `dataset` | One entry per saved receipt with its `evidenceId`, reviewed task `family` and an explicit `validation` flag. Keep the guest families and splits from the approved plan. |
| `recipe` | The proposed `hiddenUnits`, `epochs`, `learningRate` and `seed`. |

For example, consider two routes. Route A got a sum right and route B got a different sum wrong. Reserve a third task from a separate family for validation on route A. Rewording the first task does not create an independent family. For stock balances, reusing the same movements across splits also fails review.

Registering a guest training plan fixes the training or validation assignment for each family and prompt immediately. That assignment survives restarts and applies to ordinary Council datasets, even if a guest has yet to produce a verdict. A new guest plan must also respect earlier policy datasets. If another plan was registered after your review, check the selection again and replace any conflicting example with an independent one.

The report shows how many examples passed and failed in each split, the number of families and routes and the dataset SHA-256. These are counts of the original observations. There is no trained model or measured improvement at this stage. `WorkbookProposalOnly` limits the result to the proposal evaluator. Check delivery independently in PublisherStudio.

If the selection passes, keep the dataset digest. Use `localgpt.nuts.policy` for the separate **train** request and review its exact details before approval. Training rechecks the evidence and reservations. Compare the returned dataset digest to the one you reviewed before advancing to a trial. A review does not reserve tasks, approve training or change which model runs.

### Checking a guest trial

In DX Functions, open `localgpt.nuts.inspect` with the original scope, `trialId` and page zero. Each page lists up to 50 family contracts and up to 50 Council choices independently. Use `ChoiceCount` to find the last page of attempts. Match the Council run ID to the source receipt, original guest run, runtime identity and completion time. A later guided revision has its own history and cannot change the first grade.

- `ContractCurrent` indicates whether this profile can verify the frozen contract. Preserve its Data Protection keys along with the application profile. Older evidence without protected records remains historical.
- `JoinedGuestRuns` counts verified measurements before paired input checks. A missing grade is unmeasured. A verified output mismatch counts as a failure. Review unmatched records and any runtime change before comparing arms.
- Use **assess** for comparable runs, controls and gain. A complete evidence digest identifies the records used for review. It grants no permission to activate a candidate.

New Councils return to configured routing if an activated trial loses its evidence. Restore the original profile and keys to recheck the same approval, or use **rollback** to close the trial. A new comparison requires fresh families and approval.

### Comparing three guest strategies

Use this evaluation when the same single-member Council role plans and authors the source. Keep the approved model pool and settings fixed. Choose a Hyperlight task with one source file and a complete stdout check. The original task must fit the revision editor's 2,000-character limit. Keep the check private from the author.

1. In `localgpt.nuts.policy`, approve **freeze** for the exact trained revision and new families. Set `trial.comparison` to `guest-revision-v2`, `sandboxProviderId` to `hyperlight-unikraft`, and `strategyMaxMilliseconds` between 1,000 and 86,400,000. Allow time for human review. Set the minimum gain to at least 0.10. Preserve the trial ID and `StrategyPlanSha256` from approval.
2. Run the same task three times per repetition. Each block contains one ordinary, one fixed and one learned assignment in a reproducible order. Use the original committed source and the predeclared check. The ordinary result ends at the first guest measurement.
3. For a fixed or learned mismatch, request one Council revision with the original task and the assigned model revision. Review the proposed code. Only an unchanged draft submitted with separate approval can count as a revised result. You can decline. A pending review or manual change leaves that comparison incomplete. A failed author call consumes the proposal.
4. Use **assess** to check coverage, controls, effort and the gain attributable to changed model decisions. Preserve `StrategyEvidenceSha256` from this approval. Open `localgpt.nuts.inspect` for the same scope and trial. Review `GuestEvidence` for first attempts and `StrategyEvidence.Paths` for task outcomes. Each source Council and guest counts as one action. A revision request and its guest add up to two more. Elapsed time starts at role selection and includes review.
5. The comparison is for evaluation only. Use **rollback** to close it. A policy activation requires its own eligible comparison and approval.

#### When planning ends before a guest runs

Version 2 can count a Council that exhausts source planning before it submits a draft. If every attempt has a verified rejection, the last rejection determines the outcome. Invalid manifests count as **Exhausted**, an identified transport failure as **Failed** and an identified timeout as **TimedOut**. Each counts as zero completed tasks. The Council uses one action. Its elapsed time includes all planning attempts. There is no guest grade or repair request for that path.

Check `CouncilFailures` in the assessment and `PlanningFailure`, `PlanningAttempts` and `CouncilTerminalId` in the corresponding inspection path. From 8.5.6, the attempt count includes a bounded participant retry when the initial transport failure and retry are both verified on the same model revision. The comparison matches the initial input across strategies. A retry preserves the workflow's tool restrictions and output ceiling. Earlier receipts keep their original counts. Freeze a new trial when changing builds.

A missing file alone proves nothing. An unresolved approval, cancellation, uncertain draft operation, conflicting source or missing proof can leave the trial incomplete. Investigate the original Council before deciding whether to close the trial. Existing `guest-revision-v1` trials retain their guest-only scoring.

#### When a new draft exhausts its author assignments

Choose `guest-revision-v3` at **freeze** to include the planning outcomes above and a failed attempt to author a single reviewed source file. Set `trial.strategyAuthorAssignments` to the configured per-file maximum including every recovery pass. For example, two initial assignments and two passes allowing one extra assignment each give a limit of four. Keep that configuration fixed across all three strategies. A different limit leaves the planning input unmatched.

The Council must start a new draft on its first planning round. Each assignment must return an identifiable response that the local file parser rejects. Every permitted assignment must be used. The result is **Exhausted** with one Council action and zero completed tasks. No guest grade is issued. Review `ExhaustedDrafts` in the assessment and `AuthorAssignments`, `AuthorAttempts` and `DraftSha256` under `StrategyEvidence.Paths`. Author attempts include verified transport retries.

The draft stays available for recovery. A resumed draft, a pending approval, missing evidence or a partially written project cannot establish exhaustion. If the draft changes or source arrives later, assess again. The old outcome can no longer qualify. Version 2 keeps its original planning rules.

## Reading MLX adapter results

For a new MLX text training attempt, compare `baseline_eval_loss` and `eval_loss` in the output’s `metrics.json`. These measure the base model and the reloaded adapter on the same validation examples. Lower loss means the model gave the reference tokens higher probability on average when supplied with the correct preceding tokens. Longer completions contribute more targets. The score includes the chat template’s closing tokens and excludes the prompt and padding.

Check `AdapterVerification` in the attempt’s `provenance.json` for the example count, scored token count, fingerprints and both scores. The `mlx-chat-completion-v1` evaluator requires every validation example to fit. If an example is too long, review the sequence limit or shorten the example before preparing a new attempt.

Training progress can show a different value because the last validation may precede the final update. Older attempts retain their original readings. To judge improvement, run the base and adapter on independent tasks and check their actual answers. Training completion grants no permission to activate the adapter.

## Choose a training task

Open **Install → Training studio** or follow the shortcut from Chat. Start with one question and a way to check the answer independently. Use a disposable project for actions that change files.

### Try the examples without installing a model

Open **NUTS role assessment → Guided practice**. Select **Check EF Core in memory**. The first and last query each return 1, and the middle query returns 1 and 2. Neither tenant 2 row may appear. This uses a fresh in-memory SQLite database. In the stock example, enter 10, choose **Check a copy with ACORN** and confirm 11 in the verified copy. Enter 11 and check again to see zero changes. **Save practice results** downloads those two checks. It contains no prompts, user data or model scores.

For an optional live exercise, select a benchmark model and choose **Open EF Core comparison**. Review the two prompts, team and answer keys. Select **Benchmark selected models directly** using one profile. The second case adds a short reference. Both are practice cases. The earlier video used two direct free-text attempts. This exercise asks for structured answers that NUTS can score and can have different results.

### Compare and review

1. In **NUTS · Benchmark**, select **Find benchmark models**, choose the provider and model, and expand **NUTS role assessment**. Review the scenario and budgets before running. Keep the run ID, original plan digest and scenario together.
2. Open **ACORN workbook exercises and NUTS result checks**. Load the original stock exercise or revision 2 for the corresponding run. **Check saved answers** reads local evidence without calling a model. The optional SHA-256 pins the original plan. A correction on a copy leaves the score and original workbook intact. Save the recovery index and review missing cases separately from uncertain deliveries.
3. In **ACORN & ZERG · Verify**, load a mismatch. Review the code and expected output before running in isolation. Compare the receipt with the contract. Inspect a proposed revision before testing again. A suggestion alone earns no credit.
4. Under **Which model?**, compare one reviewed passage with a question alone. Check the actual model revision, delivered context and answer budget. Use a narrow regex for predictable file names. Verify the content independently.
5. In **LoRA · Learn and share**, check the exact base, inspect learning candidates and keep a fresh family aside for comparison. Test a compatible adapter against the unchanged base on those unseen tasks.
6. In **GRAFT · Media**, choose a recipe, registered checkpoint and upload workspace. Select at least two training examples and one held-out example from a separate family. Include the matching after image for edits or the starting frame for image-to-video. Verify captions or transcripts before requesting human approval. Track work under **Runtime and job monitor**. Approval, evaluation and activation are separate decisions.

Watch the [illustrated .NET example and Training studio walkthrough](https://localgptbymichi0403.legendarymichi.eu/features#training-studio). The first example asks whether a model can name an API. The second asks whether the proposed operation produces a verifiable result.

## Unlock a harder NUTS exercise

Open **Benchmark Council → NUTS role assessment → Next difficulty** after a direct or native Council assessment. Each row represents one exercise. At four distinct first-pass successes LocalGPT prepares the next level. A role with several exercises can have different levels for each one.

For example, suppose four models correctly calculate an 80 percent pass rate on their first attempt. Level two asks for that calculation again. It can also ask for the missing profile in another exercise for the same coverage auditor. The model must then keep a running total starting at 80, discard cancelled and repeated entries and return every intermediate value. A wrong original answer or a wrong running total fails the new case. Four first passes on level two unlock level three, which starts its new calculation at the last total from level two.

1. Choose **Open batch** to review the questions, answer keys and shared references. The previous draft stays available through **Swap with previous draft**. Export drafts you want to keep before leaving the editor.
2. Select the models and run the new practice scenario when ready. The original measurements, defaults and active queue stay unchanged. Oversized sets are split into batches. An exercise that cannot fit on its own is flagged for editing.
3. To review a saved direct assessment, load the matching original scenario, enter its run ID and choose **Check saved run**. For native Council, reopen the saved native assessment. The same observations produce the same questions.

The history counts the earliest recorded attempt per model digest for each exact exercise. A second host, another profile or a retry cannot give the same revision another first try. A native Council reviewer’s vote does not count as a solution. Direct and native results have separate histories. Missing model revisions, missing proof of a first attempt and held-out assessments cannot unlock new cases.

New runs keep a local first-attempt index with their evidence. It contains hashes, timestamps and verdicts. An older completed direct assessment can be checked individually if it retained the required evidence. Practice files include answer keys. Keep them private and use separate unseen questions to evaluate training.

## Continue postponed direct NUTS cases

New saved direct NUTS runs alternate models between hosts. For example, with three models on the Mac and two on a PC, the order is Mac 1, PC 1, Mac 2, PC 2, Mac 3. Only one model runs at a time. Each model keeps its original profiles, case order and provider.

After a connection failure or timeout, the next case on that Ollama host waits for the selected model using the Council availability policy. This also covers a broken HTTP stream and HTTP 408, 502, 503 and 504 responses. The default wait is between 30 and 120 seconds. When the exact route, revision and capabilities match, the next unstarted case runs automatically. The failed call is recorded separately. If the check fails, the remaining cases for that model stay unstarted. Later targets on the affected host get a single probe until it returns. A changed or unknown revision prevents automatic continuation. You can cancel during the wait.

Use **Benchmark Council** for a saved direct NUTS run. Select exactly one original installed Ollama route. Load the original scenario in **NUTS role assessment**, open **Continue postponed direct cases**, and enter the parent run ID. Preview checks model availability and the plan, scenario and receipt identities. It sends no benchmark cases.

- **Preview missing cases** finds work without a receipt. A completed answer remains final even when its grade was wrong.
- **Preview operational retries** selects recorded provider failures, timeouts and cancellations for an explicit new attempt. A retry can incur additional compute costs.
- An unfinished attempt is uncertain. Inspect the original evidence before deciding how to handle it. Neither option repeats it.

Check the model revision, plan digest, timeout and case count. Confirm the selected operation. Each case gets one call at its saved context, output and GPU settings. A host error or timeout stops this continuation, even on the last case of a profile. After a stop or restart, preview the same parent again. Use **Preview missing cases** to finish untouched work.

New plans save a per-case attempt limit. The count includes the original subject call, automatic retries and every linked continuation for that profile and task. For example, with a limit of two, a timed-out first call leaves one possible operational retry. If that also times out, the failure stays visible and the preview skips it. Other cases keep their own allowance. Older plans without a recorded limit continue to require confirmation for each recovery.

During the original assessment, a task that allows role clarification can get one text-only reminder for a short, generic reply such as “Please provide the task.” A refusal that gives a reason, an abstention or a report of uncertain delivery does not trigger this reminder.

The service rechecks the approved state, acquires an exclusive writer lease and creates separate child runs with mappings to the original task positions. Keep the entire private BenchmarkEvidence directory, including its Continuations subdirectory, together when backing up.

If a backup loses a continuation link, newer child plans also record their position in the sequence. Preview can reconstruct the order from those plans without rewriting the files. It reports how many links it recovered. For example, if the second of eight calls timed out and its continuation link is gone, an intact child plan and receipts still leave six missing cases and one separate retry.

Keep the original backup. If the sequence has a gap, two children claim the same position, or a retry conflicts with a recorded answer, restore the matching evidence before continuing. Older children need their original links. If a whole child folder and its link are both absent, LocalGPT has no evidence of that work. Restore a complete backup before approving calls.

A legacy parent without a writer lease needs its terminal report. If the original model revision was unavailable, the panel labels that gap. Keep measurements separate. Child runs do not alter original scores, role assignments, presets or learning policy.
