# Chat controls

Open **Local Chat** in the drawer. **Chat configuration** above the conversation sets up the next request. The row below it gives quick access to the team, model lineup, performance and voice. **Running session tools** follows work already in progress.

For a quick explanation, turn on the paw beside the theme brush and drag across a button or label. A short click still activates the control. Use **F1** on a focused control, especially when editing text or selecting a value. Press **Escape** to dismiss the companion.

## Compose

**Send** submits the current draft and pending attachments. For a first check, choose a provider, type “What is six times seven?” and press Send. Look for an answer of 42 and check which model responded. A successful connection check alone only establishes that the host answered.

- If **Send** is disabled, enter a message, wait for the current response to finish and check that the selected model is available. If it stays disabled, open **Install** and test the provider, then refresh models under **Provider → Open actions**.
- **Attach files** opens the file picker. Review the pending files before sending. Count and size limits come from the application settings. A provider can receive file contents along with the prompt. Remove anything it should not see.
- **Prompt suggestions** supply starting requests. Check the provider before selecting one. **Start new chat** clears the current working conversation. Save a thread you want to recall first.
- During a live Council conversation the send control can offer to add a message to the running Council. It queues an update to that run. Use [Sessions](#sessions) to check which run is active.
- **Copy** puts message content on the clipboard. **Stop** interrupts a response. An interrupted answer may be incomplete. Check saved results before repeating an operation.

## Provider

Open **Chat configuration** and choose the provider section. Check both the model name and host. The same model on a second machine can have a different context, adapter or speed. The model properties show the capabilities that LocalGPT detected.

**Open actions** links to setup, model refresh, pairing security, teams, knowledge import and the database. After bringing a host online, refresh the model list and verify the route before sending.

**Reuse context when switching AI** keeps the conversation available across a provider change. Consider which history the new provider should receive. **Auto-load latest memory** affects what opens the next time you visit Chat. Disable it for independent tests.

## Tools

Pair servers under **Install**. In the provider section choose the solo AI’s MCP scope. In the Council section choose the scope for Council work in this conversation. Select **Apply to this chat** in the section you changed.

**All** permits the configured set within the applicable restrictions. **Selected** with no checks allows none. **None** explicitly closes access. A Council member still needs access through its team, role and model. A chat restriction follows the conversation when its team changes.

One tool round can contain multiple requests. Configure the round count and total calls per reply separately. Choose **Inherit both** to clear local overrides. Review unavailable pairings before forgetting them. See [MCP clients](mcp-clients.md).

## Council

1. Pick a team for the workflow and select models on the intended hosts. **Select host** and **Clear host** change the selection together. Removing an unavailable route from the selection leaves the installation on its host intact.
2. Decide whether to include saved context and project guidance. For a clean comparison, leave previous work out. Enable artifacts for work that needs downloadable files.
3. Choose review rounds and the completion review. Extra rounds use the database default at zero. A required file count of zero uses automatic evaluation. A verified file count alone cannot establish that the contents are correct.
4. Submit a request or use a direct starter for a fresh run. Compare the final response with the request and inspect the files.

For example, ask for a worksheet and a short explanation of its totals. Check the worksheet formulas as well as the explanation.

## Hardware

| Setting | What to check |
| --- | --- |
| GPU mode and layers | Use automatic placement as a baseline. Limited mode caps Ollama layer offload. A CPU route uses zero GPU layers. |
| Context and output | Include history, tool descriptions and reply space in the context budget. Output caps the answer length. |
| Load | The percentage selects a position within the model’s token ranges. A model override takes priority over the shared slider. |
| Hardware routes | Match the provider, model, device type, index and name. Enable only the routes you intend to use. |
| Scheduling | Host-balanced scheduling serializes requests on a host. Hardware scheduling can overlap work subject to both the host ceiling and the lane limits. |
| Timeout | Allow for cold model loading as well as generation. The limit applies to one attempt. |

When the editor identifies a live run, changes apply to upcoming requests in that run. Already running requests keep their settings. Record a profile before comparing machines.

## Presets

**Team** selects roles and workflow. **Models** loads a model selection and its limits. Saving a model preset with an existing name updates that entry. Archive a lineup to retire it.

**Performance** applies benchmark ranges to matching model routes while retaining the current lineup. Refresh after a benchmark. Name a saved profile with enough hardware detail to identify it later. Before deleting, verify the selected profile name and host.

## Memory

Choose **Memory actions → Save memory** to keep a conversation locally. **Recall latest** opens the most recent saved thread. To return to a particular test, use the saved conversation selector and **Recall selected chat**. Check the last message before sending a follow-up.

Select a project to associate the conversation and tool activity with it. Select the corresponding saved version to identify the exact revision. **Former model thoughts** can show earlier recorded reasoning. Compare those notes with the actual responses and evidence.

## Architecture

Choose the language and toolchain, UI stack, solution layout, hosting model and desired resemblance to the reference. For example, specify ASP.NET Core, the existing DevExpress controls and the Blazor render mode that the project uses.

List decisions that need review in the notes. Specify whether the team can choose remaining routine sandbox details. **Add Decision To Chat** places the brief in the conversation. **Reset** resets the form. Neither setting grants permission for consequential actions.

## Voice

Open the microphone options near the quick settings. Choose an installed speech model, transcription task and language hint. **Use chat language** copies the current chat language. If no model is ready, use local runtime setup or review the Council’s proposed setup steps.

Allow microphone access when you want to record. Stop to process the take, or cancel to abandon it. Check names, numbers and commands in the transcript.

## Terminal

Open **Show ASCII terminal** above Chat. Compact, Comfortable and Full window change the area available to the scene. Contextual ASCII fun permits occasional pictures and brief sequences while the terminal is open. The reactive gameplay preset prepares interactions for a game session. See [Embedded systems and games](embedded-and-games.md).

## Sessions

Open **Running session tools**. Refresh the session list and compare the run ID and status. Rejoin a live session to follow its transcript, or load a saved transcript to inspect previous evidence. Expand a member for its recorded output and provider stream when available.

Enable human participation to contribute. **Share without stopping generation** queues information for the next heartbeat. **Skip current round** advances the workflow. **Stop active Council** requests cancellation of the run. Check the current run before using either action.

Expand a function call to inspect the request and result. Compare saved evidence and downloadable artifacts with the original goal before accepting the final report.

## Feedback

After an answer, select the response under the session tools. Enter an optional local comment and choose **Helpful** or **Not helpful**. Use **Clear rating** to remove a rating. A useful note describes a specific difference, such as a missing row or an incorrect unit.

## Approval

Review the exact request, proposed destination and scope. Check whether a decision will be reused. Edit a suggested reply before sending it to the team. **Approve and save** and **Decline and save** record distinct decisions. The shared history shows saved decisions across Chat and Human Collaboration.

## Files

The upload advisor suggests ways to process files. Check availability before running optical character recognition on reviewed pages. Inspect the extracted text. You can use a recommendation in Chat, ask the suggested team or request independent review. Promotion has its own approval step. Open a preview or download the result to check the actual content.

## Benchmark

Open a model’s actions to inspect properties or benchmark it. Select an adaptive or evenly spaced plan, token bounds, tasks per profile, timeout and stopping criteria. Comparing thinking effort adds trials for supported values. Use the same input and host when comparing profiles. Check success rates alongside speed.

In the Council benchmark, select independent reviewers and the minimum valid reviews for a recommendation. Review a proposed adapter against the right base model and role. Check the evidence before requesting approval for any defaults.

For NUTS, distinguish a direct role assessment from an assessment through the native Council. Save the original ID. To resume, choose the matching model and preview missing cases or operational failures first. Verify the proposed call count. The difficulty panel lists harder practice separately. See [Learning exchange](learning-exchange.md).

## Sandbox

Select a session and check runtime readiness. Review the runtime or plugin setup before installing anything. For a small C# check, fill in a namespace, class, method and return text, then generate the source. Inspect what the program actually prints. Enter the expected standard output and enable comparison before running.

Refresh the list to check progress. Verify the run before stopping a micro-VM. A revision request produces a draft for review. Replacing the editor contents and running the revised source against the saved check are separate actions. The browser compiler opens a separate C or C++ workspace.
