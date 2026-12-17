# Weaponized Taco Armory · 9.0.3 proposal

**Planned for 9.0.3.** This is a design note. The signed 9.0.2 build keeps its original noodle, agent hat, chat and tool controls.

## Pull the noodle to equip Taco

1. Drag the pool noodle far enough for the Weaponized Taco to get angry. Keep the tug, catch, randomized smack and short-lived crack. On release, let the reaction finish, then fan out a few harmless, deliberately unimpressive icons beside the agent hat. A tap, canceled drag, regular greeting or unrelated angry notification should never open the Armory.
2. Pick an icon and give Taco that prop. A short pencil means Word or document help. A stubby ruler means spreadsheets. A magnifying glass means knowledge lookup. Offer the pool noodle to return to the ordinary companion. Use the same friendly voice, word highlighting and existing help links. Keep the original pose, hands and noodle interaction available.
3. For example, pick the pencil, then ask for help shortening a paragraph. If a browser model can handle the supplied text, offer a draft in the bubble. If editing a real document needs PublisherStudio or a Council, explain the difference and offer the appropriate reviewed handoff. Never assume that writing a good answer proves the model can call a tool.
4. Let the user dismiss the selection, switch tools and keep using Chat. Offer a labeled Armory button with keyboard access as an alternative to dragging. Handle touch, Escape, reduced motion, focus return and narrow displays. Avoid obstructing the composer or approvals.

## Use existing LocalGPT permissions

- Keep the selection in the companion component and its scoped service. Trigger it from the completed user tug in `taco-reaction.js`, not every `taco-end` event. Render one reusable Blazor chooser inside the existing interactive boundary. Use the established explanation catalog for help and a typed mapping to existing capability identifiers.
- Reuse `TacoTools` and `TacoToolService`. Existing local discovery filters the DX registry through the MCP gateway. Read-only exposure is enabled by default and mutating exposure is disabled. A Council having a function does not grant Taco access. Discover paired tools through the chat's current MCP scope. Do not rely on an external tool's display name or schema for trust.
- Equipping only selects a task. Show the real target, proposed data and effects before invoking anything. Refresh availability at submission. Only automatic-safe functions may run automatically. Preserve explicit and deferred approvals for consequential calls. Keep the existing single-model, team and role scopes when handing off. Confirm the selected PublisherStudio session and document before proposing a change.
- With no eligible tool, show what is missing and still offer guidance. Keep help usable without a browser model or a network peer. Never send the current document or chat to another model just because a prop was selected. Clear stale selections when the conversation or permissions change.

## Checks before shipping

Verify one chooser per genuine pull, canceled gestures, other anger events, touch and keyboard selection, reduced motion and a return to the noodle. Exercise a local draft, an allowed read, a pending edit, a rejected edit, changed permissions, a disconnected peer and a chat switch mid-request. A canceled or uncertain operation must never be resubmitted by the animation. Check the real tool inventory with MCP set to all, a subset and none. Verify the default settings separately from an explicitly enabled document workflow.
