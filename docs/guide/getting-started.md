# Getting started

## Get a first result

After downloading a model, open **Install → AI providers**, refresh the host and select that model. Try one small request in **Local Chat**. For example, ask for a C# console program that prints the sum of 4, 6 and 9. Check for 19. A code block by itself gives you source to copy. Look for an actual build result before assuming a model ran it.

For a document, open the target publication in PublisherStudio and connect LocalGPT. In Chat choose **Create document → Check open publications**. Approve the read-only check, verify the page and choose PDF or Excel. Review the content and approve each document on both sides. Open the returned preview or workbook under **PublisherStudio files**. For audio conversion, open **File → Media Converter Studio** in PublisherStudio and check FFmpeg and the extension. [Watch the three examples](https://localgptbymichi0403.legendarymichi.eu/features#first-files).

## Add a cloud model

On the computer running LocalGPT, open **Install → AI providers** and find the provider tabs beside Ollama. Each tab keeps its own credentials, model list and selection. Local models stay available.

1. Choose **ChatGPT Plan** for delegated sign-in. Prepare sign-in and follow **Continue with ChatGPT** on this computer. Eligible requests consume plan limits or credits. [Manage usage](https://chatgpt.com/settings/usage) in ChatGPT. The **OpenAI (Cloud)** tab uses API billing separately.
2. For Claude, DeepSeek, Qwen, Groq, Mistral or OpenRouter, open that provider's tab. Check the displayed endpoint before entering an API key. Qwen uses the international DashScope endpoint. Choose **List available models**. Discovery sends no test prompt.
3. Review the model and any supported reasoning settings. Choose **Save locally and enable for Chat and Councils**. Reopen Chat and pick that model or add it as a Council member. Enabling a route leaves local sessions in place.

Cloud requests send conversation context and permitted tool results to the selected provider. A Council can make multiple calls. Start with a text-only request and check project permissions before adding any private context. Disconnect in the corresponding tab. Revoke API keys separately with their issuer.

### Choose reasoning effort

Astra 6.3 starts at High when available. Choose **Provider default** on its setup tab to leave effort unspecified. In Chat, a solo override applies to the selected session. Use **Check reasoning options** to inspect local model capabilities. Some models support only On and Off. Models without known support have no effort picker.

The same model may offer different levels on different hosts. [OpenRouter](https://openrouter.ai/docs/guides/best-practices/reasoning-tokens) reports the choices per model. The picker omits **none** when the model always reasons. For [Groq](https://console.groq.com/docs/reasoning) and [Mistral](https://docs.mistral.ai/inference/conversations/reasoning), LocalGPT matches the exact catalog ID to the provider’s documented options. Refresh and save the model again after a provider adds new levels.

For a single-model benchmark choose an effort or compare the supported values. Each additional comparison runs more requests. Under **Hardware spooler** choose reasoning for each Council participant, then **Save current**. Approved presets match the exact provider, host and model and check the revision when known.

### Review scheduled activities

Open **Scheduled activities** for a timeline of planned and unread jobs in local time. Select a bar to bring its agenda entry to the top. Waiting jobs stay in the list until they have a start time. Use **Full calendar and history** for read results or to change a plan. Viewing the timeline leaves the schedule unchanged.

## Try the companion

Open **Actions** with touch, **F2**, **Y** or **Menu** to jump to computers, the current workspace, the message editor or local model help. The D-pad moves focus and the bumpers step through controls. Use A or the right trigger to choose and B to go back. Swap A and B in Actions for the connected standard gamepad.

### Connect a phone to your own computers

Open [My LocalGPTs](https://localgptbymichi0403.legendarymichi.eu/companion/) in Edge or Safari. You can install it from Edge’s Apps menu or Safari’s Share → Add to Home Screen. Open the installed app online once. Browser storage may be separate from the original tab. The saved computer list contains only names and addresses. Closing the workspace ends access to the session credential on that device.

1. On the host, check **Install → Remote endpoint**. A phone needs a reachable HTTPS address and a trusted certificate. Loopback addresses reach only the device running the browser. Keep the listener private to your LAN or VPN. In 9.1.3, **1-Wire Security → Browser pairing** shows a QR for the official website and checks the current private addresses against the certificate. An address match alone cannot verify trust on a different device.
2. In **My LocalGPTs** enter the computer name and full HTTPS address, then choose **Request pairing**. Open **1-Wire pairing** beside the host approval tools or go to **1-Wire Security → Browser pairing**. In 9.1.2, look for **Browser pairing requests** above the menu. Choose **Review request**. Verify the website address and all twelve match characters. Select the duration and permissions, enter MFA on the host only and choose **Approve browser**. The tab loads its models automatically. Decline unexpected requests. On 9.1.5 with the updated web client, **Check later** pauses this tab’s checks. Choose **Resume pairing** in the same tab to see the same code. Pending reviews last up to 48 hours while LocalGPT stays open. Recheck the code before approving. The access period starts at approval, so return to the phone before it ends. To stop, choose **Cancel pairing** or decline on the host. A browser reload or a discarded tab loses its private keys. Decline that old request and start again.

   **Using the same phone for MFA on 9.1.4 or earlier?** The five-minute request can end sooner if the browser disconnects when you switch apps. Use **Invite a device manually** on the host first, complete MFA and then redeem the short-lived invitation in My LocalGPTs. This also works if you cannot keep the requesting tab open.
3. Choose a local model for a direct reply. The host saves the chat. A vision model can receive a picture. Videos are saved for review. Direct model chat has automatic tools disabled.

   **Voice prompts.** Allow media on the computer and install a local speech recognition model. Choose **Record voice**, watch the level and elapsed time, stop, and play back the WAV. With **Use my voice as the prompt** enabled you can send it without typing. Additional text follows the transcript. On 9.1.6, check the transcript shown in chat. If speech recognition is unavailable, install a speech model on the host and refresh the phone.

   **More permissions in 9.1.6.** On a trusted HTTPS connection the host can separately allow Councils, Taco Gent tools and downloads. Approve only what you need. New access defaults to 1,440 minutes and can last up to 10,080 minutes. Revocation, closing the tab or restarting the host can end access sooner. Existing grants do not gain permissions.

   **Run a Council.** With Council access, **Send to** starts on **Auto Council**. LocalGPT plans the work across enabled teams. You can also choose a specific preset or one local model. Review **Participants** before you send. The client preselects installed models assigned to that preset. Choose Excel, PDF, Word or CSV under **Deliver a file**. For other formats describe the output and select **Require a file with the answer**. If PublisherStudio finishes after the Council, choose **Check results** again to collect the document. If your voice or text asks for a document without selecting a format, review the proposed format and the editable prompt. The phone tells you if PublisherStudio needs to be started or reconnected. Choose **Start Council** once to submit the reviewed request. Accepted work continues on the host if the browser disconnects. Use **Check results** in the same paired tab to see progress and completed work. If an approval is pending, review it in **Approvals & team** on the host. For a verified file up to 16 MiB, choose **Get** and then **Save**. The device checks the digest and creates a local download. Larger or unverified files stay on the host.

   **Excel from your phone.** Choose **Auto Council** and **Excel**. With LocalGPT 9.1.8, the enabled Spreadsheet Team prepares cells and formulas for approval. A manually selected team stays selected. Check the proposed data in LocalGPT and in PublisherStudio before approving it. PublisherStudio 5.4.0 can add a page to the same publication if the current one is full and the order allows flexible placement. **Check results** in the original tab updates the delivery status. Choose **Get PublisherStudio.xlsx** when the verified workbook arrives, then **Save**.

   **Taco Gent tools.** Load the available tools, search by purpose, and inspect the input schema. Type the arguments or choose a local model, describe the task and choose **Draft inputs only**. Review the JSON before choosing **Request selected tool**. The host checks availability again and applies the same approval policy as its Taco Gent panel. Review any deferred operation on the host.
4. Open **Calendar** and select one model for text only or a Council team and its members. Choose the first start in device time. Repeats follow UTC. To check for a phrase, include it in the instructions and **Required answer text**. The host checks for that phrase without regard to capitalization. A missing phrase fails the run and holds follow-ups. This check alone cannot verify the accuracy of the answer.
5. Approve the exact proposal under **Approvals & team** on the computer, then choose **Check approval and schedule**. Use **Check results** to follow this connection’s meetings. Missed starts and results remain under the host’s calendar rules. Never resubmit after an uncertain response without checking the host.
6. To draft locally, open **Ask Peanut**, select and load an optional browser model such as Qwen, and check the members you want to use. Enter a goal and choose **Draft a Council prompt**. Review and edit the suggestion before sending it yourself. Preparing a draft sends no messages to a computer and grants no model access.

For another computer, repeat the connection steps. Each has separate permissions, messages, drafts and meetings. If the browser denies local network access, check its site permissions and the host’s HTTPS certificate. No private message is relayed through the public website.

### Keep a connection when the address changes

In **LocalGPT 9.1.7**, choose how your phone finds the host before you pair.

- **Fixed or reserved IP** — Keep the existing certificate and saved address. If Wi-Fi starts late, LocalGPT waits for that exact private address and resumes HTTPS when it returns. A DHCP reservation on your router can keep the address stable.
- **Changing IP** — Open **Install → TLS certificate → Check addresses and trust file**. Choose the private address and enter an existing **Stable DNS name**. For example, use the Mac’s [local hostname](https://support.apple.com/guide/mac-help/find-your-computers-name-and-network-address-mchlp1177/mac) such as `studio.local` if both devices support Bonjour, or use your router’s DNS or VPN name. LocalGPT does not register names. Both devices must resolve the name.
- **Existing named certificate** — If the active PFX lists that exact name, select **Use name with current certificate** and review the remote endpoint. An IP-only certificate cannot acquire a new name. Either reserve its IP or create and verify one new certificate using the steps below.

After saving and restarting, open **1-Wire Security → Browser pairing**. Use **Pairing QR** beside the **name**, even if both an IP and a name are listed. On the phone, save the named HTTPS address. Switching from an IP to a name requires one new pairing. Later lease changes within the approved adapter, IP family and subnet keep the same name, certificate and active session. When DNS catches up, retry the connection in the same tab. Check the status of an interrupted request before sending it again.

If the name resolves to several non-loopback addresses of the selected family, the address is absent, or the adapter or subnet changes, the listener waits. Check the network and choose **Check addresses**. To approve a different network, check the selected address and name again with the current certificate. To return to a fixed address choose **Use fixed address** under **Remote endpoint**. Check certificate coverage before saving. Grant expiry, revocation, closing the tab and restarting the host still apply.

### Send a public certificate to another device

If the receiving device already opens your host's HTTPS address without a warning, keep that setup. Otherwise use a trusted certificate for a stable hostname or follow these steps on each host you own.

1. Open **Install → TLS certificate → Check addresses and trust file** on the host. Choose the private address your other devices can reach. For a changing address, enter the stable name described above before creating the certificate. Confirm and select **Create LAN certificates**. This creates a new password-protected server PFX and a public certificate for one year. LocalGPT discards the issuer key after signing this server. Keep the PFX, settings and password private.
2. Choose **Review remote endpoint**. Check the port, firewall and any other pending changes. Save and restart only if you intend to enable the network listener. Open **1-Wire Security → Browser pairing**. You can also save the public file before restart from **Install → TLS certificate**.
3. On LocalGPT 9.1.4 or later, **Certificate QR** points directly to `GET /api/network/certificates/lan.cer` on the selected HTTPS address. On the other device, scan it on your private network or VPN, or choose the saved HTTPS computer in **My LocalGPTs → Connect another device → Download .cer**. This read-only endpoint returns only the verified public issuer of the current LAN certificate. It works before pairing and grants no session. A missing file, old server, inactive listener, changed IP or different certificate can prevent the download.
4. If the browser blocks the first connection, leave the warning in place. On the original computer choose **Share .cer** or **Download public certificate (.cer)**. From a Mac, use **Finder → Share → [AirDrop](https://support.apple.com/en-ie/guide/mac-help/mh35868/27/mac/27)** with Wi-Fi and Bluetooth on. For compatible receivers use Quick Share, [Bluetooth file transfer](https://support.microsoft.com/en-us/windows/hardware/bluetooth/send-and-receive-files-over-bluetooth-in-windows) or a trusted USB connection. On 9.1.3 the download is in **Install → TLS certificate → Check addresses and trust file**.
5. On the receiving device, compare the **entire SHA-256** with the fingerprint on the original computer. Choose **Check a saved .cer** in My LocalGPTs or examine the certificate details if Settings opened directly. The checker reads the file in the browser without uploading it. On Windows, PowerShell can also show the file hash with `Get-FileHash .\LocalGPT-example.cer -Algorithm SHA256` using the actual filename. A trusted root affects other apps. If you cannot verify the file, stop. On managed devices, contact your administrator.

| Receiving device | After verifying the public .cer |
| --- | --- |
| iPhone or iPad | Allow the profile download and choose the receiving iPhone or iPad if asked. Within eight minutes go to [Settings → Profile Downloaded](https://support.apple.com/en-us/102400) or **General → VPN & Device Management → Downloaded Profile**. Open the LocalGPT LAN profile, check the fingerprint in **More Details**, then tap **Install**. Enter the device passcode only in Settings and review any additional confirmations. Under [General → About → Certificate Trust Settings](https://support.apple.com/en-us/102390), enable full trust only for the verified LocalGPT LAN root. |
| Android | Save the file. Search [Settings](https://support.google.com/pixelphone/answer/2844832) for **Install a certificate**, choose **CA certificate**, confirm the device lock and select the file. [Some apps](https://developer.android.com/privacy-and-security/security-config) ignore user-added certificates. |
| Windows | Open the file, choose [Install Certificate](https://learn.microsoft.com/en-us/troubleshoot/developer/visualstudio/installation/warnings-untrusted-certificate) → Current User → Place all certificates in the following store → Trusted Root Certification Authorities → Finish. |
| macOS or Linux | On macOS, use [Keychain Access](https://support.apple.com/guide/keychain-access/kyca11871/mac) and change only SSL trust for this certificate. On Linux, use the browser’s Authorities store or your distribution’s CA installer. |

Reopen the exact host HTTPS address on the receiving device. Once there are no warnings, use **Pairing QR** to open the official client, allow network access and request pairing. Enter MFA only in LocalGPT. Repeat per host and retire old roots when you replace the certificate.

For a self-hosted site, use **Invite a device manually** in **1-Wire Security**. Enter the exact site origin and permissions. After MFA, choose **Approve one device**. Scan the QR or paste the five-minute invitation under **Have an invitation or a QR code?** after checking the computer address.

Both routes authorize a temporary 1-Wire peer. The tab keeps its private keys in memory. Commands, media and successful replies use signed, encrypted 1-Wire messages over HTTP on loopback or HTTPS on the network. The host checks expiry and replay protection for every command. This grant does not authorize PublisherStudio operations or general 1-Wire tools. Reloading the tab requires pairing again. Revoke unused grants on the host. Only pair websites whose code you trust.

### Host the website yourself

The optional **LocalGPT WebServer** archive includes the website and browser client. Choose the server’s operating system and architecture. Install the matching ASP.NET Core 10 runtime, extract the archive to a clean application directory and run `dotnet LocalGPT.Public.dll`. Serve the site at the root of a dedicated HTTPS origin. Set that exact origin in **1-Wire Security** when pairing. Keep private settings outside the web root and deployment ZIP. Desktop setup does not install this server.

Open Taco Gent and select **Armory** or pull the pool noodle. Pick **Overhead pen** and choose **Open Projects**. In a saved project, open **Architecture projector** and select a revision and a requirement. Follow the highlighted links to see which artifacts support it. For hardware plans, use **Open firmware projector** with an exported `wiring-draft.json` or `localgpt-plan.json`.

To keep a browser conversation, save a snapshot and export it before closing the tab. In **Running session tools → Ask browser advisers → TacoLogs**, select the turns you want to share. Review the draft before sending it. Copying a question into a tool request also leaves submission up to you.

For a short exercise without a model, open **Install → Training studio → NUTS role assessment → Conversation practice**. Pick a situation and compare the suggested replies.

## Check two LocalGPT computers

A version check shows which copy is running before and after an update. Use LocalGPT 9.2.2 or newer on both computers. You need a private network or VPN, a working HTTPS listener on the computer being checked and a certificate matching the address you enter. You can use a stable DNS name that resolves to private addresses. No GitHub account is required.

1. In the builder’s local **1-Wire Security → Pairing & trust** screen, select **Open pairing on this computer**. Leave that screen open. Only one public computer ticket can be received during the window.
2. On the requesting computer, enter the builder’s private HTTPS address and select **Check builder certificate**. Compare the full SHA-256 shown on both computers. Stop if it differs. Select **Certificate matches · exchange public tickets**. Compare both 1-Wire fingerprints on the two screens, name the builder on the requesting computer and approve on each computer using its own MFA code.
3. In **Trusted peers**, select the saved builder. Choose **Check version** beside its fingerprint. Compare the LocalGPT version, operating system and CPU architecture. A different process architecture can indicate emulation.
4. Keep the checking page open while updating the other computer. Check again after it opens. A new instance indicates that another application process responded. Verify the expected version separately. If trust expires, renew it on the affected computer. Revoke a peer to stop future checks.

The requesting app remembers the name, address and exact server certificate with its local trust record. This does not install an operating system certificate. Pair again if the certificate or saved address changes. Prefer a stable private DNS name included in the certificate. To keep using system certificate trust and exchange tickets yourself, expand **Manual ticket exchange**. The regular integration ticket is for PublisherStudio and other clients.

After a successful check, **Request update review** or **Request restart review** sends one request to that running instance. On the other computer, open the local window and choose **Trusted peers → Refresh peer status**. Each request expires within five minutes. Dismiss it if you did not expect it. Only one request per computer can be pending at a time.

- For an update, open the official release page, compare versions, verify the package and install it manually. A peer cannot supply an installer or a download address.
- For a restart, save your work before selecting **Review restart**. Enter the receiving computer’s MFA code there and confirm. This ends active sessions, stops LocalGPT and asks the original launcher or native application to open it again. The operating system stays running. If the launcher is unavailable, reopen LocalGPT manually.
- On the first computer, check the version again. A request receipt only confirms that the other computer accepted the request for review. A new instance and the expected version provide separate evidence.

The Council function `onewire.computer.status` reports the local instance only. Computer tickets cannot dispatch generic 1-Wire functions. These controls do not start builds or synchronize project files.

### Request a build on another computer

1. On the builder, open **Install → Toolchains → Find Git**. Confirm which executable LocalGPT finds. The setup section links to Git installers. GitHub CLI is optional. Verify its download before installing it and sign in privately if needed.
2. In **Project maintenance**, register the Git root and matching project and branch. Use a clean checkout. Scan and approve the source files, validate the local compiler and review the build arguments. If tests are required, configure the local test arguments too.
3. On the requesting computer, select **Check version → Request a build on the checked computer**. Supply the registered project name, branch and full 40 or 64 digit commit. The source revision shown in a computer report identifies the running LocalGPT build. It cannot prove a clean project checkout.
4. On the receiving computer, select the project and revision. Review the request and local compiler settings and choose **Approve build and share result**. LocalGPT verifies the checkout before the build, before tests and after verification. A source change or missing required test prevents a passing result. Keep the approval window open during the run.
5. On the requesting computer, use **Check version** again and compare the request ID. The latest result is available during the same trust grant and application session. Closing the receiving application clears it. A missing result means the outcome is unknown.

### Run the build through a Council

Choose **Project Maintenance & Cross-Platform Publisher**. Check the host plan with `project.maintenance.get` and `releaseStep=hosts`. The built-in team offers these actions to its build operator. For a customized team, check its function policy before using them.

1. On the requesting computer, name your builder in the request. The Council can ask `onewire.computer.build` for `listDestinations=true` to see the active names. Use `destination` for a saved computer or supply the paired computer ID and private HTTPS origin for a manual connection. Ask the operator to call `onewire.computer.build` with the registered project name, branch, full commit and `includeTests` inside `build`. A local revision label is separate from the Git commit. Approve only the intended request.
2. On the builder, set up a project-specific workspace with a validated preferred compiler and saved build arguments. Ask the local Council for `onewire.computer.build.review` with `action=pending`. Review the sender and checkout. For a build without separate tests, use `action=verify` with that exact `peerId`, `requestId` and `build`, plus the local `projectId` and `revisionId`. Approve the verification separately. It uses Debug and the saved local command. For explicit test arguments or another configuration use **Project maintenance** instead. Both routes claim a request only once.
3. On the sender, check `onewire.computer.build` with the same destination plus `expectedRequestId`, omitting `build`. A missing or replaced receipt means the outcome is unknown. Record the matching result before a restart. If separately requested, the Council may send `requestRestartReview=true` with that exact successful receipt ID and destination. The receiving operator must review the request and approve with fresh MFA. Check the process instance again afterward. A passing build alone does not establish package readiness.

Individual requests leave Git pulls, branch switches, restarts, publishing and package transfers to separate steps. Saving settings on Linux or macOS replaces the settings file with an owner-only file.

## Coordinate a maintenance meeting

Open **1-Wire Security → Trusted peers** on both computers after pairing. Choose **Join maintenance meetings** for each named builder and its coordinator. Both ends must allow the exchange. Re-enroll after pairing again. The inventory includes project name, branch, checkout commit, platform, capacity and supported targets. Commands, local paths and credentials stay on the builder.

Register the same project name and branch on each computer. Select a unique revision for that branch on each builder, set its root to the Git checkout and scan the sources. Save a project workspace that contains the checkout, verify read and write access, validate the preferred compiler and save its arguments. The compiler can also be a local build tool that runs the project's own reviewed recipes.

Ask the **Project Maintenance & Cross-Platform Publisher** Council to plan a test build for your selected project. Try “Check our release branch against origin, then show who can build linux-x64 and linux-arm64 and who will make the handbook.”

1. The scheduler calls `onewire.maintenance.meeting` with action **plan**. It checks each available participant and pins an exact Git commit. The inventory compares saved file sizes and timestamps to flag a missing or outdated scan. Review any proposed scan refresh before dispatch. Only the build checks the full saved file hashes. Checking origin is optional and requires remote Git sync in project settings. Local changes, an unexpected upstream, a moved tip or divergent history stop a proposed fast-forward.
2. Review the scheduled tasks before **dispatch**. Each receiving computer reviews its own job in **Project maintenance** or through the receiving Council. An approved update fetches the branch, advances to the exact commit and refreshes the source scan. Test mode uses the saved Debug recipe. Include any test suite in that recipe and have it return a failing exit code if tests fail.
3. **Collect** checks the exact request IDs. Dispatch subsequent ready tasks after review. One job at a time runs per assigned computer. Unknown results need reconciliation. Unassigned targets remain visible. A plan lives in the initiating process for two hours. Restarting it discards the plan. A passed command still needs separate artifact verification and release approval.

### Configure each builder

Use the project workspace environment settings. List the exact targets in the meeting for a custom matrix. A test plan otherwise covers native and advertised targets. The default release plan covers Windows x86, x64 and ARM64, Linux x64 and ARM64, and both Mac architectures.

| Workspace variable | Local meaning |
| --- | --- |
| LOCALGPT_COUNCIL_TARGETS | Comma-separated extra targets such as linux-arm64 or browser-wasm. Cross builds need a runtime placeholder in the selected recipe. |
| LOCALGPT_COUNCIL_RELEASE | Optional release arguments for the validated compiler, including {runtime}. Set only a build recipe that enforces your project's release checks. Keep publishing separate. |
| LOCALGPT_COUNCIL_RELEASE_BRANCH | Exact allowed release branch. Defaults to main. |
| LOCALGPT_COUNCIL_SHARE | Existing shared directory mounted outside each checkout. Use the local path on each computer. |
| LOCALGPT_COUNCIL_DOCUMENTATION | Optional local arguments that create one new PDF at {handbook}. Consumers must reference {handbook} in their own recipe. |

The scheduler ranks eligible PDF producers by processor count and available memory. It prefers native builders, then the same OS, then explicitly supported cross builds, balancing assigned work against capacity. Apple release tasks require a Mac. The PDF travels through the configured share. The signed receipt carries its SHA-256. Consumers check the meeting file before and after the build. A missing or mismatched file blocks success.

### Git review and practice

Use `project.git` on the project computer for status, branches, tags, recent commit IDs, change counts, origin, fetch and fast-forward. Review one scanned file at a time for staging. Review the exact staged tree and HEAD before committing. Push is separately approved and checks the configured upstream and remote result.

Import NUTS-MAINTENANCE-SCENARIO.json from the repository into NUTS for practice across all five maintenance roles. These exercises use synthetic decisions and do not execute builds or publish anything.

## Application shape

LocalGPT is one local application with several cooperating surfaces:

- **Chat** for ordinary provider-backed conversation.
- **AI Council** for role-based multi-model work.
- **Projects** and **Project Maintenance** for durable requirements, revisions, artifacts, workspaces, and toolchains.
- **SQLite Database** for inspected local data and persistent configuration.
- **DX Functions & 1-Wire** for bounded callable functions and peer/device operations.
- **Embedded workbench**, **Minecraft Mod Builder**, **Test Lab**, and other focused tools.
- **Help** for the generated DocFX site and API reference.

The desktop wrapper and web host expose the same backend application. The wrapper is a host, not a second architecture.

## Ask the LocalGPT logo

For your first local model, follow [First model and training](setup-controls.md). The same scratch help works on installation, hardware, benchmarking and training controls.

Open **Set up LocalGPT without a model** in Taco. The steps work before a provider is installed.

* **Providers** walks you through Ollama, LM Studio or llama.cpp. Test one chat model before assigning it to a role.
* **Teams** gives you two round prompts for software, research or writing. Adapt them to your goal, bind reachable models and review the result in Council Teams. **Knowledge** shows how to add a first fact with a source and scope.
* **Models & storage** lets you enter free space or check a drive on the local host. Adjust the 10 GiB reserve for updates and temporary files. The list fits the smallest catalog file for each model into the remaining space, smallest first. The separate file-size estimate uses the entire remaining budget. Neither estimate predicts which models will fit in memory. An internal SSD is preferable to a USB stick for frequent use. You still choose where to download.
* **MCP** counts saved pairings and tools on request without contacting a server. Select access in the team and chat settings and review proposed calls. **Training** explains the difference between adding knowledge and training weights.

For AI advice, load a compatible GGUF in **Optional local AI helper**. In **Taco chat**, type a question and choose **Send**. The reply appears in the speech bubble. **Sound on** enables mascot effects. **Replay** repeats the sound and highlighting. **Read aloud** uses a local speech voice when the browser offers one for the page language. On a local Linux host with eSpeak NG installed, **Read with LocalGPT** sends up to 480 characters from the visible bubble to the same computer. It renders a temporary sound in memory. Choose **Stop reading** to cancel. If the browser blocks playback, choose **Play speech**.

Choose **Explain simply** or **Give an example** to use the previous answer. **Include last turn** includes a short excerpt on the next typed question. **Continue reply** can extend a paused answer for up to three sections. Choose **New chat** or unload the model to clear the transcript. The browser model receives only the help text or input you send. It has no direct access to other editors or your main chat.

In **Taco tools**, select a permitted MCP tool. You can ask the browser model to draft the arguments from a short note and the selected schema. Check the JSON before submitting. Review consequential operations in **Approvals & team**. Neither a model reply nor an imported schema grants permission.

Click Weaponized Taco in the navigation drawer for a hint about the current page. Focus a landing card and press **F1** for its explanation. The first welcome is quiet. Choose **Replay** to hear the same sound effect as the release site, or switch sound off and read the text. **Escape** dismisses the bubble. **Open guide** opens the relevant page on the public documentation site.

Select the **Scratch paw** beside the theme brush to turn scratch help on or off. Drag across a card to ask about it. On touchscreens, swipe sideways across the card so you can still scroll vertically. A normal click opens the card. The paw starts disabled and the browser remembers your choice.

The taco waves on the first visit to Home, nods when a local provider check succeeds and defends scratched cards with a pool noodle. Try pulling the noodle in the bubble and letting go, or focus the taco there and press **Enter**. The glass marks disappear after a few seconds. Reduced motion keeps the hints and skips the trick.

On the [Chat page](chat-controls.md), scratch a button or a setting label for a short tip. Press **F1** in an editor to keep your text selection intact. **Control details** opens the relevant section of the installed manual when available. **Help** opens LocalGPT’s documentation center.

The companion reads short explanations from the local database. No model download is needed. It looks up component names without reading your messages, selected text or form fields. In **SQLite Database** you can edit the title and message of a row in `CompanionExplanations` and reload the page. Keep the component and reaction keys intact. Startup fills missing defaults and preserves customized greetings.

## Switch browser models

Open **Install → Model catalogs** or Taco’s **Optional local AI helper**. Search by model or quantization, select a row and check the model name above the download buttons. Choose a download source. The progress bar reaches 100% after the catalog size and hash pass verification and the browser has saved the file.

Open **Saved in this browser** to switch between downloads. In Taco, select a small model and choose **Load selected model**. Loading replaces the running helper while keeping your other downloads. Select **Stop and unload** to release memory or **Remove selected download** to delete that file.

### Choose for the device running the model

On a phone, start with **SmolLM2 135M**. Taco is the assistant. **Browser · CPU (WebAssembly)** means that the browser runs the model on your device’s CPU. This helper accepts files up to 384 MiB and does not use GPU or NPU acceleration. For a larger **Native app** entry, choose **Save GGUF to disk** and open the file in a compatible mobile or desktop app.

**4B** and **8B** describe parameter counts. The file size tells you how much to download. The free RAM estimate for short text on CPU rounds the file size up to whole GiB and adds 1 GiB for the browser helper or 2 GiB for a native app. For example, plan for about 5 GiB free for Qwen3 4B Q4_K_M or 7 GiB for Qwen3 8B Q4_K_M. Allow extra room for longer contexts. Mobile apps and browsers can have lower limits than the device. On unified memory systems, CPU and GPU share one pool.

A compatible native CPU build can run without a GPU. Check the [llama.cpp build guide](https://github.com/ggml-org/llama.cpp/blob/master/docs/build.md) for optional NVIDIA CUDA, Apple Metal, AMD HIP (ROCm) and Vulkan support. Before relying on a small NPU, check your exact device, app, model and quantization. These GGUFs have no verified NPU path.

For your own GGUF, choose **Keep a copy in this browser** before loading the file. Use **Previous model** and **Next model** under **Imported file storage** to choose a copy, then **Load saved**. Two imports with the same filename can be distinguished by their size and short hash. An older copy appears as **Saved Taco model · legacy**.

If a model seems to be missing, check the address next to **Browser storage for**. Reopen the original browser profile at the same protocol, hostname and port, then choose **Refresh**. A different port, another browser or a private window has separate storage. To move a catalog model, choose **Save GGUF to disk** at the original address and import it at the new one. Clearing site data or running short of browser storage can remove copies. Keep your originals on disk.

## Personalize the sky and cards

Open **Themes** and find **Starry sky** in **Fusion Route**. Choose **Pick color** or enter a six-digit hex value and select **Apply color**. **Use base color** follows the current base theme again. Change **Glass effect** to adjust landing cards and panels. Zero gives solid surfaces. System settings for reduced transparency and forced colors take priority.

## Configure a model provider

Provider identity is more than a model name. LocalGPT addresses a model using:

```
provider kind + provider name + endpoint + provider-native model name
```

This prevents an Ollama model and an LM Studio/OpenAI-compatible model with the same visible name from being merged accidentally.

A practical first setup is:

1. Configure or discover one local provider.
2. Test its endpoint.
3. Select one discovered model for Chat.
4. Send a harmless request before enabling Council or tool workflows.
5. Add credentials only to the exact endpoint that requires them.

Credentials are not copied to fallback endpoints and are not displayed in documentation or diagnostics.

## Understand local data

LocalGPT stores durable application state in SQLite through EF Core. Depending on the enabled features, this includes projects, revisions, requirements, Council configuration, reviewed knowledge, runtime policies, presets, collaboration requests, and bounded operational records.

The database is not an authority source by itself. A stored row can describe a prior approval or preference, but it cannot manufacture a new approval for a consequential action.

## Work with Taco Gent

Open **Taco chat** in Chat. Choose a saved model and load it in this tab. The browser keeps downloads by profile and address, including the port displayed in the model picker. If the library looks empty, check both before downloading again. The installed Mac app tries its previous local port first. If that port is occupied, it can open at a temporary address.

Choose **Armory** or pull the prop toward an icon. The check mark shows your choice. Choose **Explain the equipped task** for guidance. Changing a prop does not start a task.

1. Choose **Review with Taco** beside a chat message. Remove private details and keep a short question. **Draft in Taco** fills the browser model’s input for review. Choose **Send** when ready.
2. After an answer, choose **Save to TacoLogs**. In **Taco tools**, preview the last saved turn. You can also select individual turns under **Ask browser advisers**. Saved snapshots belong to the tab.
3. Use **Append to chat draft** to ask the selected chat provider for help. Alternatively, **Share with taco.review** lets a permitted model request the edited snapshot in this chat. The provider may be remote. **Stop sharing** prevents future reads of that snapshot. It cannot retract text already sent.
4. To use a function, select a permitted MCP tool or opt into the local AI Chat catalog. Check the note, schema and arguments before submitting. Review consequential requests separately in **Approvals & team**. A model reply cannot grant permission.

## Report a problem

Open **Help** to find your LocalGPT version. Email [info@legendarymichi.eu](mailto:info@legendarymichi.eu) with the version, operating system, time and time zone, the steps you took, what you expected and what happened. The email link attaches nothing. You can report an issue without a log.

If a few lines would help, look on the computer running LocalGPT. These are the default locations unless you chose a different log path.

- Windows `%LOCALAPPDATA%\LocalGPT\LocalGPT.log`
- macOS `~/Library/Application Support/LocalGPT/LocalGPT.log`
- Linux `~/.local/share/LocalGPT/LocalGPT.log` or `$XDG_DATA_HOME/LocalGPT/LocalGPT.log` when set

Copy only the lines around the error. Remove names, private paths, prompts, chat content, keys, tokens and passwords. Never send the full log or database. If you are unsure, omit the excerpt.

## Read-only work versus execution

LocalGPT separates four stages:

1. **Inspect** — read bounded files, metadata, provider catalogs, logs, or project state.
2. **Plan** — create a reviewable proposal, command plan, firmware plan, or change set.
3. **Approve** — collect the required user decision for the exact target and scope.
4. **Execute** — perform the bounded operation and record a sanitized result.

A failure at any stage remains visible. The application should report the missing dependency, source, permission, compiler, provider, or capability rather than claiming success.

## Keep the menu clear on a handheld

Open **Tools** to reach **Approvals & team**, the Council spooler, scheduled activities, session progress and the ASCII terminal. **Collapse** hides the shortcuts for this page. You can reopen them without closing an editor.

Choose **Move tools** or go to **Install → Layout Studio → Move approvals and terminal**. Pick a corner and choose **Automatic**, **Collapsed** or **Expanded**. **Save position** stores both choices as versioned JSON in this LocalGPT profile’s settings database. Automatic collapses the shortcuts at widths up to 1,100 pixels or heights up to 740 pixels. To undo a move, choose **Use defaults** and **Save position**. Existing page layouts stay intact.

## Theme and documentation preference

In LocalGPT, open **Themes** and find **Starry sky** under **Fusion Route**. The sky follows the base theme and leaves the DevExpress style layer independent. Turn it off for a plain background, or enter a six-digit color such as `#A898FF` and choose **Apply color**. **Use base color** restores automatic matching. The setting stays in this browser. Printing and forced colors hide the stars.

Use **Glass effect** in the same panel to adjust the frosted background on the home cards, workbench headers, section menus and Approvals panel. Enter a percentage and press Tab. The default is **25%**. Choose **0%** for solid panels or **100%** for the strongest blur. The text, controls and approval details stay opaque. This browser remembers the setting even when the stars are off. Printing, forced colors and supported reduced-transparency preferences use solid backgrounds.

The documentation theme selector supports **Light**, **Dark**, and **Auto**. The selection is stored in both browser storage and a first-party cookie named `localgpt-docs-theme`, so it persists when revisiting the GitHub Pages site or the documentation hosted by the local application. The two hosts keep their own preference because browsers isolate storage by origin.

## Next step

Continue with [Chat and AI Council](chat-and-council.md), or jump to [Projects and workspaces](projects-and-workspaces.md) when your goal is code, documents, firmware, or another maintained artifact.

## Check the files from a Council

In **Chat configuration**, choose **Required downloads** and set the number of files when several are needed. The progress checklist separates finished model steps from returned files. A checked file has a download. If a team leaves only text, use **Create document** on the reply and review the title and contents. You can print or save a PDF in your browser without sending the text to a peer.

For PublisherStudio, open the target publication in its editor first. The AI Assist page alone cannot create a document. Choose the receiver and request approval in Chat. Review the exact order in **Approvals & team**, then approve in the PublisherStudio editor. Keep the editor visible while it renders. Open **PublisherStudio files** to preview or download the returned document. A local copy does not confirm a remote order.

When a tool is unavailable, check the connection, role permissions, runtime and model installation. Compare local results for the team before replacing models or training them. Extra rounds have a budget. A pending, failed or uncertain write needs review. In the Council calendar, use **Postpone unfinished work** to review the context and remaining objective before scheduling a new one-time meeting.

## Plan a first model set with Taco

On the project website, Peanut offers the same setup planner. Drag the paw across a heading or example for a hint. In the results grid, scratch a model or capability for specific advice.

1. In **Install → AI providers**, open **Ask Taco**. Two small browser classifiers compare your question against setup examples. They can suggest a topic or ask you to clarify. The guide works without a GGUF.
2. Choose a reference computer and an upper limit in billions of parameters per model. The reference describes where the tests ran. Check memory, storage and license requirements separately for your machine.
3. Pick one or more tasks. Taco considers reviewed tags with complete results for that role. It requires at least half the cases to pass, then prefers more passes, more first tries and smaller models, in that order. Each model appears once in the command list.
4. Choose **Save plan** to download a small JSON file. **Open plan** recalculates the selections using the current catalog. Rebuild stale plans by selecting your tasks again. Files, questions and replies stay in the browser.
5. To use the commands, install and start [Ollama](https://ollama.com/download). Inspect each [model pull](https://docs.ollama.com/cli) and run only the commands you want in your terminal. Return to LocalGPT to detect Ollama, refresh models and choose **Find teams for my models**.

**Fill a storage budget** ranks a separate list. Try “I want a colorful model set for M3 Max with 700 GB storage.” Choose quality, balanced or smaller downloads. The planner uses completed role scores and reference sizes from public manifests. It skips each model that would exceed the remaining decimal GB and keeps looking for smaller candidates. The optional family mix spreads similar scores across model families. The M3 Max comparison uses M1 Max results. Additional profiles are opt-in. The size of a download cannot predict its speed or memory use.

The optional installed-model check reads only the current computer’s [Ollama list](https://docs.ollama.com/api/tags) from this tab. If browser permissions prevent that request, run `ollama list` locally. Keep network protections enabled. You can still browse all results or enter a newer public tag manually. Check the license, tag and available space before running any commands.

To pass a role plan from Peanut to Taco, enter the running app’s loopback address and choose **Review plan in LocalGPT**. The tab rechecks the plan against its own catalog. The link cannot install models or change permissions. A setup step can also open a specific Install section or Council team suggestions. Check [Ollama hardware support](https://docs.ollama.com/gpu) for your GPU and use `ollama ps` during inference to verify placement.

For open chat, select **Smallest model** and **Download & load**. Add a second model and ask “Write a tiny poem about stars.” Each checked catalog model answers in turn. The next one sees the question and a short excerpt of the preceding answer. Check the names and reply count. Uncheck models to skip them. Close the guide to stop a round or choose **Clear chat** to clear its transcript. Saved models belong to the browser profile and site where you downloaded them. The worker checks their size and SHA-256 before use.

Try “Build a coding and spreadsheet bundle for RTX 3060, 8B”. A model can request a matching helper. If it does not, the **Setup guide** can still prepare the same reviewed plan. Only the plan card uses measured scores and approved tags. Treat free-form answers as suggestions. No chat reply runs a command. Ask about PublisherStudio or FFmpeg for installation steps.

In the Taco Gent popup, **Send** also uses saved browser models. Uncheck **Include saved browser models** to use the active model or the first available one. Use **Review a tool request** in Chat for actions that require permission.

Open **Train and compare Taco’s voters** inside LocalGPT to try a phrase in your own words. Pick the matching topic, enter a short example and choose **Teach and compare**. Review any misses and try another new question in chat. Both classifiers retrain in the current tab. Closing the guide discards your examples. Frequent tuning against the fixed questions may improve that score without helping with new requests.

## Make a first piece with Art School

In **Council Teams**, choose **Art School** and assign your available models. Start a Council chat with a brief such as “Write a twelve-line poem about the last tram in Dortmund. Keep it in chat.” The studio artist drafts, the critics respond, and the creative editor revises once.

For a second run, ask for a PDF and a spoken reading. Connect PublisherStudio for documents and select a compatible speech model for narration. Review requests in **Approvals & team** and in the connected editor. An illustration, short film or editable gallery website needs its own compatible capabilities. Check the returned files in the conversation. A missing model or declined request can leave an edition unfinished. The text remains available and the team does not deploy websites.

## Build a specialist and review its evidence

1. Open **Install → Council fusion**. Choose a pack and **Build in this browser**. The small mixture learns a gate and separate tool classifiers from example phrases. It leaves the original language model files intact.
2. Try your own requests and inspect the predicted function. To teach a missing phrase, select the expected function first. Keep sensitive words out of training because the weight file includes the vocabulary.
3. Choose **Use in Taco tools**. In Chat, open **Taco tools**, review the tool scope and choose **Suggest a tool**. You can draft a question for the chat model or let an active Taco model propose arguments. Check every field and the approval request before sending.
4. Choose **Load local designers and reviewers** to propose a creature, assign reviewers and export a signed text report. For an existing model, choose a saved NUTS run. Council Teams also lets each assigned local member choose an appearance with help from a teammate.
5. Inspect the model names, scores, public reasons and time zone before sharing. Ordered reviews use prior replies. Independent review can overlap translation with evidence checks. Both wait for the security review and finish with a decision. A hold needs human attention. A signature protects the record, but the stated scores and build still require independent checks.

A downloaded creature contains only its appearance. A reviewed text report contains no model weights, provider addresses, prompts or tool permissions. Nothing uploads automatically.

### Checking a PublisherStudio delivery

1. Open the main publication and choose a page. In Chat, choose **Check open publications**. If an approval appears, review the receiver and the read-only request. Select the destination by title, page and tab.
2. Review the content and format. The delivery card reports which renderer the connected version advertises. Keep older PublisherStudio tabs visible for a PDF. Newer receivers can use a server renderer while the main publication still owns the editable object.
3. Approve the exact order in LocalGPT and in PublisherStudio. **Preview PDF in new tab** and **Download PDF** become available when the file arrives. Check the publication again to compare the returned object and page with the actual layout.
4. After disconnection, reconnect to the same peer. **Recover existing file** requests a receipt without inserting another object. Older receivers may only return a receipt. Check the original page before issuing another order. LocalGPT keeps verified documents protected with the chat in its local profile.

### From a page or frame to Edit Story

1. Open a returned PDF or media file in a new browser tab. For a supported attachment from the current message, select **Prepare** first. Fit the page in the viewer or pause on the frame you want.
2. In the same chat, expand **Capture a tab with PublisherStudio**. Choose the paired app and request one still. To review movement, request a clip instead. Audio is optional. Review both approval prompts and select just the intended tab in the browser picker. Anything visible there can appear in the capture.
3. Choose **Review with models** on the returned file. This creates a quarantined workspace. For a still, check the installed vision model, read the text or describe the frame, and correct the draft. Choose **Compare image and format Story** for a second pass. Review uncertain words against the visible page. For video, choose editing, frame review or transcription of an available audio track.
4. Choose **Review for Edit Story**. Additional reviewed pages append to the open formatted Word draft. Check page order, select the publication and approve the Word document. PublisherStudio 5.3.8 can apply headings, emphasis and lists. Check the returned DOCX and the new Story in the main publication. Tables, exact typography and page geometry require manual review.

You can also start in PublisherStudio 5.3.8. In Picture Studio, choose **Tab or screen** to add a still as a layer. Review the visible canvas before requesting local OCR. Choose **Add reviewed Story to publication**, then finish or close Picture Studio to edit the text. Keep the original file for comparison.
