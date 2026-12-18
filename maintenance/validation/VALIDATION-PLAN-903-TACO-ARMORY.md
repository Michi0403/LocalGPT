# Weaponized Taco Armory · 9.0.3 proposal

**Planned for 9.0.3.** This is a design note. The signed 9.0.2 build keeps its original noodle, agent hat, chat and tool controls.

## Mac development check · 18 December 2026

On the separate 9.0.3 branch, open Taco and choose **Armory**. You can also pull the noodle and release it. Wait for the last tap against the glass. Pick an item, then tap Taco to see its effect. For example, the movie camera leaves a strip of film. Pick **Pool noodle** to restore the original pose and glass crack. Escape closes the picker and returns focus to the Armory button. With reduced motion enabled, use the button to change the resting pose.

The Blazor picker uses the existing companion and its help catalog. Equipping an item changes only the illustration in this page. Reopen Armory and choose **Explain the equipped task** for related guidance. This first version uses the project guide for the overhead pen. The architecture and firmware drawings below are available. Permission-aware tool handoffs remain separate work.

The Mac Edge check in [armory.cjs](../../build/taco-wasm/armory.cjs) covered a notification, tap, completed pull, cancellation, all seven alternative props, temporary marks, keyboard control, live resizing, reduced motion and return to the noodle. A separate emulated phone check exercised touch cancellation, dragging, selection and reset. Actual phone hardware remains untested.

### Architecture projector · Mac check on 18 December

In **Armory**, select **Overhead pen** and choose **Open Projects**. You can also start in **Projects**. Choose a saved project, open **Architecture projector** below **Save Project**, then select a revision and a requirement. The acetate and wall use the same SVG drawing. The numbers count recorded links and visible artifacts. The list below gives full names and approval status. Dashed branches indicate missing evidence. Unassigned requirements have their own view. **View parent revision** switches to the saved parent when available.

The projector uses the project details already loaded in the editor. It excludes sensitive artifacts, artifact values, unrelated revisions and unlinked artifacts. It does not interpret source code or infer component dependencies. It sends nothing to a model or tool. Changing projects discards the previous view. Reduced motion shows the finished drawing immediately.

In an isolated Mac profile, the [Edge check](../../build/taco-wasm/architecture-projector.cjs) used two synthetic projects from the existing `--companion` fixture. It followed the revision, requirement and artifact links without leaving the editor, switched to a parent with missing links, excluded a sensitive artifact and a mismatched revision, and opened an empty project. Pause, replay, zoom, reduced motion and a 390 px tab passed. The synchronized drawing was also inspected mid-stroke. Detailed dependency comparisons remain open.

### Firmware projector · Mac check on 18 December

In **Projects**, choose **Open firmware projector**. Open an exported `wiring-draft.json` or a `localgpt-plan.json` that contains a wiring draft. The app host reads the file into memory. The default file budget is 1 MiB, configurable with `Embedded:ProjectionBytes`. The same setting bounds repeated endpoint text. Closing the projector clears the view.

Choose a connection or use **Next connection**. The acetate and the wall share one drawing. The selected connection shows its own warnings, while **Draft checks** lists the full review. Switch on **Protocol and firmware layer** to see a planned function when exactly one assignment matches the sensor node ID, pin, GPIO, protocol and bus. A bare draft supplies no firmware assignments. A unique telemetry destination belongs to the whole plan. Nothing is sent there.

The board is a schematic using the catalog's canvas positions. A draft can have errors even when a line is visible. This view cannot confirm physical wiring, run code, flash hardware or grant approvals. Precise board outlines remain open.

The [Edge check](../../build/taco-wasm/firmware-projector.cjs) used a synthetic Arduino Uno R3 plan and a bare draft on the Mac. It checked the shared drawing, pause and replay, reduced motion, narrow viewport and zoom, missing endpoints, unresolved pins, ambiguous functions and routes, conflicting board keys, duplicate identifiers and oversized files. It used no physical device.

### Let Taco explain a drawing · Mac check on 18 December

Open either projector and choose **Explain drawing**. Taco follows the selected evidence with the same word highlighting and voice controls as the rest of the app. A ring moves between the matching points on the acetate and the wall. Muting the voice keeps the words and ring in step. Use **Replay** in Taco’s bubble to hear the walkthrough again, or press Escape to dismiss it. The drawing’s own **Replay** button restarts the pen.

For architecture, Taco points out missing capability links and visible artifacts. For wiring, Taco distinguishes unresolved pins from a usable catalog match and calls out connection warnings. Hiding the protocol and firmware layer skips its explanation. Changing the drawing closes its old walkthrough.

The explanations come from editable companion records. Project names, artifact values, sensor labels and uploaded code stay out of the narration. No request goes to a model or tool. The [Edge check](../../build/taco-wasm/projector-guide.cjs) uses a disposable profile and samples rendered pixels on both copies of each drawing. It also checks muted guidance, replay, dismissal, switching projects, a hidden layer and a narrow viewport.

## Pull the noodle to equip Taco

1. Drag the pool noodle far enough for the Weaponized Taco to get angry. Keep the tug, catch, randomized smack and short-lived crack. On release, let the reaction finish, then fan out a few harmless, deliberately unimpressive icons beside the agent hat. A tap, canceled drag, regular greeting or unrelated angry notification should never open the Armory.
2. Pick an icon and give Taco that prop. A short pencil means Word or document help. A stubby paintbrush and palette mean drawing and color help. A hand-cranked movie camera means video. A stubby ruler means spreadsheets. A magnifying glass means knowledge lookup. Offer the pool noodle to return to the ordinary companion. Use the same friendly voice, word highlighting and existing help links. Keep the original pose, hands and noodle interaction available.
3. For example, pick the pencil, then ask for help shortening a paragraph. If a browser model can handle the supplied text, offer a draft in the bubble. If editing a real document needs PublisherStudio or a Council, explain the difference and offer the appropriate reviewed handoff. Never assume that writing a good answer proves the model can call a tool.
4. Let the user dismiss the selection, switch tools and keep using Chat. Offer a labeled Armory button with keyboard access as an alternative to dragging. Handle touch, Escape, reduced motion, focus return and narrow displays. Avoid obstructing the composer or approvals.

## Harmless props, same comic timing

Every equipped prop must work with the hit animation. Keep the existing grip, toss, catch and quick tap against the glass. Attach each prop to the same hand anchors and give it a contact point so the effect lands at its tip. Use only silly, everyday objects. No attacks on people, realistic weapons or injuries.

| Prop | Task | Brief screen effect |
| --- | --- | --- |
| Tiny pencil with a worn eraser | Word and document help | A crooked graphite doodle |
| Squashed paintbrush | Drawing and illustration | A paint splat in the current accent color |
| Little wooden palette | Picking and comparing colors | A row of accidental thumbprints |
| Hand-cranked twin-reel film camera | Generating video | A few frames of wobbling film leader |
| Overhead projector and marker | Embedded firmware and architecture | The pen taps the acetate and the projected line wobbles |
| Pocket ruler | Spreadsheets and tables | A row of uneven tick marks |
| Toy magnifier | Search and knowledge | A wobbling zoom ring |
| Pool noodle | General help | The existing temporary glass crack |

Keep effects cosmetic. They fade, ignore pointer input and never change the user's work. Honor sound and reduced-motion preferences. Selecting an icon must not trigger a new hit. If another tug follows, animate the equipped item. Keep the effect separate from any request, response or approval.

## A special projection for firmware and architecture

Use an old classroom overhead projector, not a slideshow. The lamp warms up. Taco nudges a wonky clear acetate sheet into focus. His hand casts a shadow as he draws a line on the sheet with a marker. A second, larger version of that exact stroke appears on the wall as he draws it. Let users see the little original and the big redraw together. Reuse the same underlying diagram for both. The marker does the comic tap. The projector stays on the desk.

- **Firmware.** Start with the actual board outline and pin labels. Stack transparent sheets for the selected wiring, protocols and firmware responsibilities. Selecting a sensor follows its connection through a pin to a firmware handler and, where configured, its 1-Wire telemetry. Highlight a warning at the matching connection. Use the existing board catalog, wiring draft, validation and firmware plan via the permitted embedded functions. Never invent a pin assignment or present a proposal as verified hardware.
- **Architecture.** Start with the project revision and draw components, their contracts and dependencies. A second sheet traces a selected requirement through the linked service, data and result. Show revision differences by lifting the top sheet. Use the existing project architecture service and permitted `project.architecture.get` briefing. Distinguish recorded links from proposed ones. Show missing evidence where information is unavailable.
- **Interaction.** Let the user switch layers, pause a trace, replay it or jump to the underlying permitted record. Synchronize the highlighted line with Taco's spoken explanation. Supply a static, zoomable view and a keyboard-readable list of connections. Keep the projector user-invoked and dismissible. Never flash firmware, write files, execute code or publish telemetry through a drawing gesture.
- **Test case.** Use a saved board and a single known sensor connection. Verify the small and projected traces agree, remain legible on a compact display and show the correct warning for an invalid draft. Repeat with a project revision and a missing link. No device or live execution is needed to view the result.

## Use existing LocalGPT permissions

- Keep the selection in the companion component and its scoped service. Trigger it from the completed user tug in `taco-reaction.js`, not every `taco-end` event. Render one reusable Blazor chooser inside the existing interactive boundary. Use the established explanation catalog for help and a typed mapping to existing capability identifiers.
- Reuse `TacoTools` and `TacoToolService`. Existing local discovery filters the DX registry through the MCP gateway. Read-only exposure is enabled by default and mutating exposure is disabled. A Council having a function does not grant Taco access. Discover paired tools through the chat's current MCP scope. Do not rely on an external tool's display name or schema for trust.
- Equipping only selects a task. Show the real target, proposed data and effects before invoking anything. Refresh availability at submission. Only automatic-safe functions may run automatically. Preserve explicit and deferred approvals for consequential calls. Keep the existing single-model, team and role scopes when handing off. Confirm the selected PublisherStudio session and document before proposing a change.
- With no eligible tool, show what is missing and still offer guidance. Keep help usable without a browser model or a network peer. Never send the current document or chat to another model just because a prop was selected. Clear stale selections when the conversation or permissions change.

## Checks before shipping

Test each prop's grip, contact point, random hit count, fading effect and return to idle. Confirm that hitting the glass never changes a document or calls a tool. Verify one chooser per genuine pull, canceled gestures, other anger events, touch and keyboard selection, reduced motion and a return to the noodle. Exercise a local draft, an allowed read, a pending edit, a rejected edit, changed permissions, a disconnected peer and a chat switch mid-request. A canceled or uncertain operation must never be resubmitted by the animation. Check the real tool inventory with MCP set to all, a subset and none. Verify the default settings separately from an explicitly enabled document workflow.
