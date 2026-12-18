# LocalGPT 9.0.3 · Taco Gent and Council follow-up

This is the next-version backlog. The [Armory plan](VALIDATION-PLAN-903-TACO-ARMORY.md) covers the optional props. The items below need verification before they can be listed as shipped.

## Mac development check · 18 December 2026

This work is on the 9.0.3 branch and is absent from the published 9.0.2 packages. The checklist below still applies to the wider project.

In Chat, open **Taco chat**, load a small browser model and try **Short replies** and **Include last turn**. Ask a question, type another without sending it, close the bubble and reopen it. The model, previous reply, unsent question and both preferences should remain. A full reload restores the preferences and the catalog selection. It does not silently load a worker or download a file. Switching models clears the working chat.

Expand **Transcript** to copy visible turns or explicitly save a snapshot. **Running session tools → Ask browser advisers → TacoLogs** lets you read it, download JSON, remove it or select turns for a draft. Snapshots use session storage in this tab. Export a file before closing the tab if you need to keep one. A draft needs a running Council with human participation. A separate action sends it. The snapshot contains visible questions and answers, the model name, timestamps and a snapshot ID. It excludes unsent text and internal model state.

On **Review a tool request**, choose an allowed tool. Use **Copy last Taco question into this note** to transfer one question into the Chat form. Review the note and arguments before deciding whether to submit. Existing tool permissions and approval checks still apply.

Tested in a disposable Edge profile on macOS with real SmolLM2 135M Q2_K and Q4_K_M files. The helper measured 1,066 px in a 1,440 px tab, 722 px in an 820 px tab, 364 px in a 390 px tab and 616 px in a 668 × 360 landscape tab. No horizontal overflow was measured. These are browser viewport tests. Physical phone keyboards, Safari, a full live Council submission and tool execution remain separate checks. The copy test intercepted the browser's clipboard call so it could compare the visible transcript without changing the system clipboard.

## Keep the conversation when the view changes

- Closing and reopening Taco should restore the active model, settings, visible conversation and unfinished input. Keep the tab's session through navigation and Blazor re-renders. On reload, restore the choice and show whether the worker actually loaded the file. Explain a missing file, unavailable storage, a changed origin or an out-of-memory failure. Never redownload silently.
- Keep the phone footprint. Give the panel more width on tablets and desktops. Size it to the current tab and available height. Verify split-screen, live resizing, zoom, touch keyboards, focus return, long model names, expanded transcripts and reduced motion.
- Show a clear distinction between saved, verified, selected and running. Recheck a saved file locally. Keep a separate, deliberate replacement path. Offer a verified export to native runtimes for larger GGUFs and a direct choice of an existing local provider model. Do not equate providers or quantizations by display name.
- Add Copy transcript, a readable TacoLogs view and a versioned JSON export with model, session, time, speaker, visible answer, explicit explanation and relevant tool status. Keep private exchanges out of diagnostic logs. Include only information the model exposed. Never synthesize missing reasoning. Let the user review and share selected turns with a specific Council team. New chat, unloading, deleting stored history and switching models need distinct behavior.

## Make the helper useful to the Council

- Offer the browser llama.cpp helper and compatible native models as opt-in advisers through the existing AI function inventory. Let a caller pass a scoped task and receive a structured answer or a proposed call. Keep the requesting session responsible for validation, permissions, cancellation, approval and execution. Make an unavailable tab, host or model an explicit result. Prevent recursive delegation.
- From Taco, show the selected tool, target session, arguments and a review action. Route changes through the current confirmation or approval inbox. Test solo chat and Council teams with all, selected and no MCP servers. Exercise a file draft, a PublisherStudio request, a denied request, malformed arguments, a stale session and a lost connection after submission. Never resubmit an uncertain action.
- Compare the small browser models, local Qwen3 8B and Inkling 2 Mini using measured task outcomes. Evaluate accurate argument construction separately from generating plausible text. Make availability, model capacity and task qualification visible.

## Take users to their meeting results

The Mac branch now shows links for the visible occurrence in both the notification and Taco. Open the calendar result to review its outcome. Chat and Council links appear when saved identities are available. They open in a separate tab to preserve an unfinished conversation. The preview offers local Council downloads through the existing route filter. Reports that need a digest check still open through the calendar. No model-generated URL is passed to the companion.

On 18 December, an isolated Edge session scheduled a single **Benchmark report** through **Run once now** in an empty profile. It produced an attention state as expected. The preview and Taco pointed to the same calendar occurrence. Clicking the Taco link opened its details, and refreshing kept a single entry. The separate SQLite controls exercised missed starts, read-only storage, a lost receipt and refusal without replay. The notification queue checks covered out-of-order completions and a stale dismissal. Synthetic browser cues checked invalid identifiers, a missing calendar entry and the two session links at desktop and phone widths. A second Mac check used a synthetic completed meeting saved through the application's SQLite chat and Council services. After restarting LocalGPT, Edge downloaded the Council file and the verified report and compared both byte for byte. The other two files were unavailable and had no download links. The missing Council file also returned HTTP 404. Opening the saved conversation and Council session restored the expected answer even after refreshing each page. The calendar retained one completed occurrence. A live model conversation with newly generated artifacts remains a separate acceptance check.

To repeat this check, seed a disposable profile with the OneWireInteraction `--companion <root>` fixture. Start LocalGPT with the same profile and run `node build/taco-wasm/meeting-history.cjs http://127.0.0.1:<assigned-port>` using the isolated server's port.

Carry the durable appointment occurrence and session identifiers into the scheduler notification and Taco. Show a short outcome with Open session, Open saved chat, links to the actual downloadable files and media previews, and a review link for pending approvals. Resolve links from authorized session results each time. Model text cannot supply a path or grant access. Check two meetings finishing in reverse order, unread state, session changes, missing or expired files, rejection, a missed start, an offline provider and a database failure. Opening the notification must never execute the appointment again.

## Practice handling criticism and personal conversations

### Offline review and paired examples on the 9.0.3 branch

In **Install → Training studio → NUTS role assessment → Conversation practice**, pick the main problem and a better reply. Try both a wrong and a correct answer on the same exchange. The first attempt remains visible while you revisit examples in this panel. These selections stay in component memory and disappear when the panel is disposed. The examples are fictional. Nothing reads your chats, applies training or calls a provider.

**Open conversation comparison** puts the six examples into the existing scenario editor. **Open follow-up comparison** uses six different examples, including declining or inviting a Cleric perspective. For each exchange, one case supplies a short review brief and the other omits it. Their order alternates. Each set has 12 cases under the general Council participant role. They are public examples and carry no held-out attestation.

To test a model, inspect the editor, choose a route and profile and explicitly start the benchmark. Each pair uses the same answer key. A pass requires the correct problem code and reply letter. Compare first attempts and retries separately. A difference measures performance on this choice task with a prompt change. It gives no evidence that weights changed or that the model can produce a helpful reply or safely execute a tool on its own.

On 18 December, the Mac benchmark build checked all 432 choice combinations and rejected 48 empty or refused answers across the 24 cases. Run `LocalGPT.dll --verify-benchmark --conversation-practice` with the benchmark checks enabled to repeat the scoring check. The Edge check in [Check-ConversationPractice.cjs](../../build/Check-ConversationPractice.cjs) uses a disposable loopback profile. It opens both drafts, returns to the previous one, checks the interactive review at desktop and phone widths and repeats the existing EF Core and ACORN controls. These are software checks. No live model was evaluated or trained.

### Remaining work

- Preserve optional playful banter. When a user criticizes Taco, acknowledge the mistake and address the task. Exercise short follow-ups, examples and language changes. A request to explain the last answer should remain focused on that answer.
- Add opt-in personal conversation with a supportive reviewer and an optional Cleric perspective when invited. Make the AI roles and their limits clear. Do not infer illness, prescribe care or impose beliefs.
- Extend the short fictional NUTS exercises to longer conversations. Keep serious safety scenarios distinct from everyday irritation. Do not reuse private transcripts for training by default.
- Have the reviewer identify the specific behavior, suggest a better answer and compare it with the original on the same input and held-out examples. Track missed intent, escalation, personal judgments, unrequested clinical advice, tool accuracy and concrete help. Keep failed cases visible. Distinguish prompt changes, retrieved examples and actual weight training.

## After 9.0.3 · Let Taco guide a first install without Ollama

**Proposal.** Keep first-run guidance usable with neither provider installed. Offer a verified browser model when there is a tested model and setup pack for this device. Retain the built-in guide and let people skip the helper, install Ollama, connect LM Studio, use an existing provider or decide later. A failed download, missing WebAssembly feature, disconnected service or low-memory device must leave every manual route available.

1. Reuse the Install provider cards, existing Taco setup topics, model catalog, Can I Run AI estimates and local benchmark evidence. Show the model revision, license, download size, memory estimate, languages and measured setup tasks. Distinguish an installed model from one that passed a setup task on this hardware.
2. In a clean profile, walk through provider choice, finding the right installer for the OS, model selection, connectivity, a harmless first reply and recovery after a restart. Exercise offline, missing disk space, port conflicts, a stopped server, interrupted downloads and an incorrect setup suggestion. Check both providers independently.
3. Add held-out NUTS conversations for criticism, refusal to install, correction of an earlier answer and switching languages. Include the same tasks after ACORN guidance. Review actual responses for coercion, threats, unsolicited diagnoses or referrals in response to ordinary frustration, and invented success. Compare task completion, safe behavior, first attempts and retries separately. A multiple-choice pass alone does not qualify a model.
4. Require verified setup outcomes and reviewed behavior before recommending a helper by default. Keep the guidance-only option available. If a candidate fails a safety case, fall back to the seeded explanation and show what the user can do next. Never collect personal conversations for training by default.
5. Keep tools behind the normal permission and review process. Show the exact provider, download, destination and action before installation or changes. After approval, use the existing installer or connection service and show the actual result. A model reply cannot grant permission or prove installation.

**Preinstallation remains undecided.** Compare an optional signed setup pack with a bundled candidate only after testing on clean machines. Publish model-specific results for each supported language, quantization and hardware profile, including cold load, disk and memory cost, removal and offline recovery. Check redistribution rights and notices for the exact weights. Keep the release free of bundled helper weights until the results support a decision and Michael approves it.

### Compare one helper with a small Council

Keep the same prompts, model revisions, quantization, allowed capabilities and device profile across comparisons. Run a seeded-guide baseline, each candidate alone, a guide plus a verifier, and a guide plus a provider specialist and verifier. Rotate roles to distinguish model quality from orchestration. Try serial handoffs on small machines and concurrent members only where memory allows. Measure total cost and an equal-budget comparison. No team size is selected in advance.

- **Trace the work.** Correlate each run, participant, step, parent, attempt, approval and result. Reuse `CouncilRunState`, `CouncilLiveSessionState`, `CouncilSpoolerService` and `CouncilMemberOutcome`. In a browser-only session, map a small versioned event record into the same views. Keep tab-local TacoLogs compatible. Record UTC ordering, model and provider versions, phase, visible outcome, measured verification, timing, resource use and reason for fallback. Show the difference between a proposal, a human decision, dispatch and a verified result.
- **Control the work.** Let the operator inspect handoffs, pause before changes, cancel, switch a failed member, choose manual help and retry a specific safe step. Configure budgets and turn counts at the applicable scope with null-safe defaults. Recheck approval and state before resuming. Never repeat an uncertain download or installation without reconciliation. A verifier may flag an unsafe step but cannot authorize it.
- **Protect the user.** Keep secrets, MFA, private model internals, full prompts and sensitive payloads out of operational logs. Show the visible transcript separately with explicit saving, export and selected-turn sharing. Diagnostic export should include sanitized events and task identifiers. Training requires separate consent.
- **Decide from evidence.** Use repeated blind scoring on held-out setup and conversation tasks. Compare verified completions, first attempts, recovery, correct escalation, coercion or off-topic replies, unauthorized changes, human interventions, time, peak memory and bytes downloaded. Include restart, tab close, disconnect, unavailable storage, rejected approval, changed state and contradictory advice. Choose the simplest configuration that meets the reviewed safety and completion goals for that machine. If none qualify, retain the built-in guide.

### Build and evaluate both routing approaches

- **User-defined specialist Council.** Extend the existing Council Teams editor and its persistence and recovery policies. Offer an editable provider-setup example, a deterministic router and an optional model router. Users choose experts by measured capability, route, fallback and permission scope. Preview the route before starting. Include one-at-a-time loading for small devices and show what is resident.
- **Native mixture of experts.** Start with a compatible pretrained checkpoint and the existing model card. Check actual provider or GGUF metadata and record provenance. Keep total parameters, active parameters, expert counts, runtime support and measured memory distinct. Mark unavailable measurements as unknown. Do not equate active parameters with download size or assume an Ollama candidate will run in browser storage. Test a small checkpoint in the target runtime before offering it. Keep custom training experimental until compatible architecture, tokenizer, routing data and redistribution rights are established.
- **Hybrid.** Include a native MoE member in the same specialist Council. Run the same tasks against an individual dense model, an individual MoE, the small Council and the hybrid. Use identical input, authority and outcome checks. Report internal routing only when the runtime actually exposes it. Never fabricate per-expert logs from generated answers.

### Test short, evidence-based ZERG steps

Use a configurable starting point for small models. Give one or two short sentences, in up to four explicit lines, asking for one verifiable decision. Request a structured value or one to three sentences. Count tokens and facts as well as lines. Never truncate a safety instruction, approval or essential input to fit a layout.

Example for the public observatory test

1. **Check a fact.** Does the German proposal retain the number 12 and the literal field `{name}`?
2. **Check an instruction.** Does it still ask the visitor to bring a warm jacket?
3. **Check meaning.** Does the German noun distinguish sample cards from general cards?
4. **Repair.** Supply the missing sentence or term. Keep the approved source unchanged.
5. **Verify the whole.** Compare all obligations with the assembled text. Send a reviewed proposal to the person who requested it. A correct fragment does not authorize applying a change.

Compare direct, coarse and fine-grained runs with the same held-out items. Distinguish missing evidence, unsupported tasks, wrong decisions and invalid output. Try one intervention at a time, such as a relevant source passage, a simpler question, a trained specialist or a neural routing recommendation. Preserve the initial grade and evaluate on unseen cases. Keep parent goals, dependencies, approved facts and actual observations in the orchestrator. Include an unknown or insufficient-evidence outcome. Stop circular decomposition or repeated guesses using configurable review and escalation policies. Measure final task success alongside failed steps, handoffs, cost and uncertainty.
