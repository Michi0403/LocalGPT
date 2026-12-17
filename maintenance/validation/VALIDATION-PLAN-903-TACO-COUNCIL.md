# LocalGPT 9.0.3 · Taco Gent and Council follow-up

This is the next-version backlog. The [Armory plan](VALIDATION-PLAN-903-TACO-ARMORY.md) covers the optional props. The items below need verification before they can be listed as shipped.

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

Carry the durable appointment occurrence and session identifiers into the scheduler notification and Taco. Show a short outcome with Open session, Open saved chat, links to the actual downloadable files and media previews, and a review link for pending approvals. Resolve links from authorized session results each time. Model text cannot supply a path or grant access. Check two meetings finishing in reverse order, unread state, session changes, missing or expired files, rejection, a missed start, an offline provider and a database failure. Opening the notification must never execute the appointment again.

## Practice handling criticism and personal conversations

- Preserve optional playful banter. When a user criticizes Taco, acknowledge the mistake and address the task. Exercise short follow-ups, examples and language changes. A request to explain the last answer should remain focused on that answer.
- Add opt-in personal conversation with a supportive reviewer and an optional Cleric perspective when invited. Make the AI roles and their limits clear. Do not infer illness, prescribe care or impose beliefs.
- Use fictional NUTS exercises for frustrated users, escalating conflict, requests to cool down, requests for listening alone, and returning to a software task. Keep serious safety scenarios distinct from everyday irritation. Include both short and long conversations. Do not reuse private transcripts for training by default.
- Have the reviewer identify the specific behavior, suggest a better answer and compare it with the original on the same input and held-out examples. Track missed intent, escalation, personal judgments, unrequested clinical advice, tool accuracy and concrete help. Keep failed cases visible. Distinguish prompt changes, retrieved examples and actual weight training.
