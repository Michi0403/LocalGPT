# LocalGPT installed acceptance · 20261205-r3 · rx7900xtx

## Run and baseline

Windows 11 Pro x64 26300.9974, win-x64, Intel Core i7-14700K, AMD Radeon RX 7900 XTX, 68,464,369,664 bytes physical RAM. Started with 17.48 GiB free. Codex in-app browser. Times use Europe/Berlin on 2026-12-05. Both installed listeners were owned by the expected executable, one PID per port. LocalGPT 8.2.9+1006d72586ab30bc049969cab6a2999b085d7256, PID 6608, installed at C:/Users/micha/AppData/Local/LocalGPT/winx64/LocalGPT.exe, origin http://127.0.0.1:5000. PublisherStudio 5.2.2+005c5a1297572d44c98189f77d39d9ac9f2d3da6, PID 3656, installed at C:/Users/micha/AppData/Local/PublisherStudio/winx64/PublisherStudio.Web.exe, origin http://127.0.0.1:58071.

The attached handoff matched the repository copy by SHA-256 E3A863F46E7AE557E355696AFE2A438B6E2F69492AFD88F625BB4DA80823F4D3. The acceptance matrix defined the tests. The active profiles supplied installed evidence. The QA source checkout selected 1006d72586ab30bc049969cab6a2999b085d7256; LocalGPT main was 7c844c5d96560207b2ff0d074ac121bd0820cbeb. Companion PublisherStudio source base 005c5a1297572d44c98189f77d39d9ac9f2d3da6. Both reports use branch codex/qa/20261205-r3/rx7900xtx and path maintenance/validation/VALIDATION-20261205-r3-rx7900xtx.md in their respective repos. Native macOS, Linux and other Windows hosts need their own runs. Steam Deck, M1 Max and RTX 3060 observations below cover only provider discovery from this Windows host.

Pass applies to the specific mode in the row. Pending means additional evidence is needed. A Blocked row gives the prerequisite for a rerun. Raw build receipts are in artifacts/r3-receipts in the QA checkout and stay local.

## Launcher and setup on the installed instance

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| A01 · Installed version and serving | Pass | Verified current owner and rendered UI. Help opened Build status JSON with 8.2.9, HTML/PDF/XML availability and 18,857 XML members. Reload retained the result. At 11:35 CET, the installed Help manifest again showed 8.2.9 and HTML, PDF and XML availability. |
| A01 · Reboot, first launch and scratch file | Blocked | Reboot and installed-icon first launch need a maintenance window. Scratch file workflow has its own row below. |
| A01 · Scratch Datapack ZIP | Pending | At 11:07 CET, Test Lab showed HTTP 202. The inbox showed the bounded scratch action approved. Result still displayed the queued receipt and no finished ZIP was verified. Resume from the existing approved operation and verify the bytes before counting file serving. |
| A02 · Desktop launcher targets | Fail | Read both desktop Start shortcuts. They point to cmd.exe with LocalGPT Start.cmd and Start-NoBrowser.cmd respectively. Both target scripts are absent at the exact installed paths. The loopback server remained healthy. Repair these shortcut targets before testing reentry. |
| A03 · Quit/relaunch | Blocked | No approved window for stopping either installed app. Rerun persistence, ownership, file serving and transport after a user-run Quit/relaunch. |
| A04 · Source launcher checks | Pass | Assert-PowerShellCompatibility.ps1 passed its source parser and packaging fixtures in native pwsh and in a separate host Windows PowerShell 5.1 invocation, exit 0. Platform runtime integration remains separate from the source fixtures. |
| A04 · Native Mac DMG | Not applicable | macOS preflight fixtures ran on Windows. The actual disk-image gate needs macOS. |
| S01 · Discovery | Pass | Install/Toolchains and host inventory captured. Build CLI SDK 10.0.404, PowerShell 7.6.9, Node 24.18.0, npm 12.2.2, Python 3.14.6. The app listed Python 3.13.14 and 3.14.6 and PowerShell 7.7.0 in inventory. |
| S01 · Stored toolchain verification metadata | Pass | Installed gateway returned 31 tool records and two process profiles. Previously validated records include .NET 10.0.402, Node 24.18.0, npm 11.16.0, PowerShell 7.7.0 and Python 3.14.6 x64. These are stored records, with paths redacted by the gateway. |
| S01 · App execution receipts | Pending | Verified the app’s stored records and host CLI separately. Current app-dependent job execution and explicitly selected paths or architectures for those tools still need receipts. |
| S02 · Managed Python project | Pending | Python.NET initialized in Install. No app project stdout codex-python-ok 42 or relaunch receipt. |
| S02 · Node/npm project | Pending | No installed-app npm run receipt for codex-node-ok 42. |
| S02 · .NET/C# project | Pending | Host source builds passed where listed. No installed-app restore/build/run receipt for codex-dotnet-ok 42. |
| S02a · Missing dependency acquisition | Blocked | Use an approved scratch profile or test target to acquire a missing dependency without changing the active toolchain. |
| S03 · ASCII terminal | Pass | Embedded Auto pwsh.exe console returned :help and :council status. |
| S03 · Hyperlight readiness | Pass | Installed session.sandbox.runs marked all eight guests provisioned. Verified Python, .NET JIT, PowerShell, Node, QuickJS, PHP, Java and BusyBox. The isolated test session had zero recorded jobs. |
| S03 · Session Python and JavaScript execution | Pass | At 12:20 CET, submitted the owner-approved print-only fixtures through installed Chat in scratch session 891eaf42. Python run 3927d38e printed codex-python-ok 42 and QuickJS run a1008940 printed codex-js-ok 42. Both completed with exit 0. Refresh sandboxes showed both completed receipts again and zero running. |
| S03 · Hyperlight denied boundary | Pending | Actual guest runs report guest networking and host mounts disabled. A separate denied-boundary fixture still needs an observed result. |
| S04 · Browser WASIX compile and execute | Blocked | Opened the compiler from the installed Chat Session code sandboxes link. It reported the reviewed browser toolchain was not provisioned. Compile to WASM and Execute compiled module were disabled. Provision the reviewed local bundle in the designated environment, then compile and run the fixed 42 fixture. |
| S05 · Learnbase preview | Fail | Entered octocat/Hello-World, master, README-only policy and turned off database saving. Both preview attempts showed files under DOOM-master (165 downloaded, 149 matched, zero entries). The second attempt used native keyboard input. Stop before import. Reproduce in Test Lab and check that actual repository and policy match before approving the import fixture. |
| S06 · Intake, decision and review | Pending | Council run b9317531 finished three rounds. The broker first returned StalePreview, then PreviewReady. Reviewer responded and kept the goal incomplete. Its narrative claimed status tool execution, but the operation receipts observed were previews. Persisted choice, verified dispatch, skip, denial and retry still need evidence. |

## Compilation, installation and documentation

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| B01 · Restore | Pass | dotnet restore src/LocalGPT/LocalGPT.csproj --verbosity minimal, cold 45.3 s, warm 1.1 s, both exit 0. SDK 10.0.404 on win-x64. Checkout path contains a space. |
| B02 · Project Debug and Release | Pass | dotnet build src/LocalGPT/LocalGPT.csproj in Debug and Release, 759.8 s and 634.6 s, both exit 0. Four nullable warnings in InitialSetupAssistantPanel, DataManagement, CouncilTeams and MultiModelCouncilService.ParticipantExecution. |
| B05 · Existing installed app | Pass | Correct executable identity, loopback origin, visible chat and version verified. |
| B05 · Install, upgrade and recovery | Blocked | Requires a designated installer session and scratch settings/data retention checks. |
| B06 · Help, HTML/PDF, layout | Pass | Installed Help opened 8.2.9 HTML and embedded PDF viewer. Debug PDF 158,633,645 bytes and Release PDF 158,633,582 bytes, each 1,977 source HTML pages in 20 batches of up to 100. Actual layout gate validated 12 desktop/narrow checkpoints. Negative Mermaid fixture failed as expected. Sixteen exact and between-tier calls of Get-DocumentationBrowserPdfChunkPages matched expected values. Windows above 48 GiB produced a 100-page cap. |
| B06 · Rendered installed PDF labels | Pass | Poppler rendered the installed PDF (5,124 PDF pages). Page 36 shows the two-line Chat/Council and provider labels plus the complete three-line approved-peers label within its box. |
| B06 · PDF decorative Unicode glyphs | Fail | On installed PDF page 1, Poppler rendered the two halfwidth Japanese punctuation characters U+FF65 and U+FF9F as square boxes on either side of the ornaments. Pet emoji and surrounding text rendered. The build print CSS specifies those characters. |
| B06 · Live HTML Help theme refresh | Fail | Reproduced on the installed Help overview in both directions. The HTML theme changed immediately. The Mermaid node fill stayed dark RGB 31/32/32 after switching to Light and stayed light RGB 236/236/255 after switching to Dark. Refresh applied the new fill, border and label colors. Restored Auto. |
| B06 · Remaining manual and platform checks | Pending | Detailed LocalGPT architecture-page layout, native macOS/Linux batching and remaining Unicode and CRLF/LF comparisons still need evidence. |
| B07 · Release traceability | Pending | Compared 7.7.5 at de206f85771f5142b89e7a82da5a1a335502edcc to the release base. 143 commits, 381 files, 17,066 additions and 5,253 removals. Complete shipped-change-to-case mapping and older-schema copy coverage still needed. |

## LocalGPT installed application

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| L01 · Ollama discovery and inventory | Pass | Installed refresh returned four providers and 245 tags across them. Identical tags on different hosts remain distinct inventory rows. |
| L01 · LM Studio, provider mutation and first setup | Pending | No LM Studio execution, provider add/edit/remove or restart evidence. Use the designated disposable profile for mutation and first-run cases. |
| L02 · Neo storage and reconnect | Blocked | Neo did not answer the provider version probe. Existing external storage is not observable from this Windows host. Rerun locally on the intended Neo and test its configured drive through Install. |
| L03 · Python device diagnostics | Pass | Install → Local AI runtimes → Probe Python.NET initialized the interpreter and reported rocm/cuda with AMD Radeon RX 7900 XTX. Eight specialized runtime models were listed. |
| L03 · Managed media after relaunch | Pending | No real managed media execution receipt, interruption/repair check or post-relaunch media execution. |
| L04 · Catalog and role probes | Pending | Catalog and provider inventories captured. Actual dense/MoE route verification and sampled specialist outcomes still needed. |
| L05 · Council streaming smoke | Pass | Installed Chat streamed joined text and a result for the local Council. The first run was stopped during the retry. |
| L05 · Steam Deck direct Chat | Fail | The installed app selected the Steam Deck gemma4:e2b route and reported the dispatched request, then one bounded retry and a visible failure after two attempts. The inventory endpoint responded. |
| L05 · Local and RTX direct Chat | Pass | On localhost gemma4:e2b accepted the stream, returned the exact steamdeck-chat-ok 42. marker, and recalled it on the next turn. Repeating the follow-up through the selected RTX 3060 gemma4:e2b route also streamed the exact marker. |
| L05 · Stop affordance during direct retry | Fail | Sent a third synthetic prompt to the Steam Deck route. During the visible bounded retry the empty composer showed Send disabled and no Stop or Cancel. The request completed with the same two-attempt failure. Cancellation of an active accepted stream remains untested. |
| L05 · Extended direct Chat interactions | Pending | Attachments, history persistence, reload, additional errors, and phone and desktop drawer measurements remain open. ASCII view replayed the same scratch conversation. |
| L06 · Teams and single-host trial | Pass | Inventoried 50 teams. Setup Council b9317531 finished 3 rounds of 3 lanes around 11:01–11:04 CET. qwen3.5:4b used the localhost Ollama route, with observed participant durations 5–24.8 s. |
| L06 · All teams and active rejoin | Pending | The other 49 teams, editable scenario persistence and refresh during an active run need evidence. |
| L06 · Five-host/all-eligible runs | Blocked | Neo unreachable. Validate the fifth route, reserve the agreed staggered host lanes and verify a contribution per configured host. |
| L07 · Context, scheduler and quality | Pending | Fixed 4K/larger-route comparisons and long-context evidence not recorded. |
| L08 · NUTS and per-role benchmarks | Pending | Per-route inventory accompanies this report. Actual NUTS role fixtures, save/reload, rejoin and numeric scoring still need receipts. |
| L09 · LoRA | Pending | No scratch adapter, training receipt or identical held-out before/after scores. |
| L10 · M1 Max direct translation | Pass | M1 Max translategemma:4b accepted two installed Chat streams. The ASCII view of the same Chat history showed both German replies retaining 06:30 and {name}. Tests covered English to German. |
| L10 · Literal placeholders in the main Chat display | Fail | In both fixtures the main Chat displayed the user turn and German reply with {name} omitted. The composer showed it before submission. The ASCII console replay of the same conversation displayed it in both user turns and both German replies. Evidence confirms a main Chat display discrepancy. |
| L10 · Broader specialist matrix | Pending | Additional languages and provider comparisons, OCR, embedding, vision, function, guard and decision dispatch need measured receipts. |
| L11 · Installed Chat C# and Python guest execution | Pass | Python receipt 3927d38e and .NET JIT receipt 062372bb completed with exit 0 in installed Chat. The C# run at 12:21 CET printed codex-dotnet-sandbox-ok 42. Refresh kept all completed receipts visible. |
| L11 · Managed workspace execution and download | Pending | App approval UI displayed an approved diagnostic request. C#/Python managed workspace dispatch, its receipts and download remain open. |
| L11 · Copied-profile boundary tests | Blocked | Requires a designated scratch profile for negative cases. |
| L12 · Additional menus, fixtures and responsive states | Pending | Observed Help, Test Lab, Projects, Project Maintenance, SQLite Database, Remote Control and DX Functions & 1-Wire pages. Other destinations, representative editor/grid actions, copied-profile backup, and responsive states remain open. |

## Media and integration

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| LM01 · Image, edit, understanding, OCR | Pending | Requires actual installed generation and inspection with the common known-text fixture. |
| LM02 · Video generation and understanding | Pending | No generated file, source use, timing or playback receipt. |
| LM03 · Transcription, speech and audio | Pending | No measured transcription, generated speech/audio or installed playback receipt. |
| LM04 · Delivered media | Blocked | No live trusted link. Renew existing trust and verify each transfer and recipient-side open. |
| W01 · Story translation | Blocked | PublisherStudio found LocalGPT but reported Not connected. Renew the intended existing trust and rerun with the multilingual placeholder fixture. |
| W02 · OCR, spreadsheet AI and Council | Blocked | Same trust prerequisite. Verify correlated dispatch and editor result for each covered capability. |
| W03 · LocalGPT document/media delivery | Blocked | Same trust prerequisite. Verify a file and publication object arrive and open once. |
| W04 · Linked AI Chat and reconnect | Blocked | Same trust prerequisite. A reconnect/interruption run needs the designated disposable environment. |
| W05 · Capabilities and diagnostics | Pending | PublisherStudio displayed 1-Wire 2.1 with minimum 2.0, local origin discovery, trust diagnostics and capability picker. No live request/response. Enumerate and check both apps after trust is restored. |

PublisherStudio trust UI showed a formerly MFA-verified record with validity ending 2026-10-27 and no current trusted peers. Discovery of the LocalGPT origin, saved trust and live transport are separate observations. The active profile pair had no verified transport or correlated response.

## Ollama routes and role coverage

| Host | Ollama | Tags | Actual work observed |
| --- | --- | ---: | --- |
| RX 7900 XTX localhost (LAN alias ending .68) | 0.33.3 | 65 | qwen3.5:4b Setup Council, 3 rounds × 3 lanes. gemma4:e2b streamed the exact direct Chat marker and recalled it on the next turn. |
| RTX 3060 (ending .66) | 0.40.21 | 59 | gemma4:e2b streamed the exact direct Chat context-probe marker. |
| M1 Max (ending .81) | 0.40.19 | 110 | translategemma:4b accepted two direct Chat requests and returned German text retaining the placeholder in the ASCII history view. |
| Steam Deck (ending .74) | 0.40.16 | 11 | gemma4:e2b direct Chat request and bounded retry failed. |
| MacBook Neo (ending .77) | Unreachable | Unknown | Read-only version attempts timed out. |

See [Ollama per-route inventory](VALIDATION-20261205-r3-rx7900xtx-ollama-inventory.md) for all 245 responding-route rows, digest and available family and quantization. One route received actual Council work. Direct Chat work and attempts are listed separately in the host table. Chat/coding/translation/function/decision/guard/vision/OCR/embedding/media role quality, full preset persistence, cross-host inference, contention, NUTS and LoRA remain open.

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| Five-host · Inventory | Blocked | Four live identities and 245 tags. The Neo route needs restored reachability and a successful app refresh. |
| Five-host · Preset and participation | Blocked | Save, reload and verify per-host route settings and actual contributions when all five hosts are reachable. |
| Five-host · Role scores and contention | Pending | One localhost Council run. Single-route baselines, cross-host specialist runs and coordinated load/quality fixtures need measurements. |

## Additional build modes and final installed process check

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| B02 · Wrapper solution Debug | Pass | dotnet build src/LocalGPTWebviewWrapper.sln -c Debug exited 0 in 687.9 s with four nullable warnings and zero errors. |
| B02 · Wrapper solution Release | Pass | dotnet build src/LocalGPTWebviewWrapper.sln -c Release exited 0 in 377.7 s with zero warnings and zero errors. Reused the validated 5,110-rendered-page PDF and validated the Pages snapshot. |
| B03 · Development in sandbox | Fail | Debug and Release stopped at application restore with exit 1. |
| B03 · Debug development with host access | Pass | Build-LocalDevelopment.ps1 -Configuration Debug completed in 946.1 s, exit 0. Installed no output. It built the app, installer and WinUI wrapper, then validated the Help and Pages outputs. |
| B03 · Release development with host access | Pass | Build-LocalDevelopment.ps1 -Configuration Release completed in 917.6 s, exit 0. It built the app, installer and WinUI wrapper and validated Help with 5,110 PDF pages. It did not install the output. |
| B03 · Compile-only in sandbox | Fail | Build-Release.ps1 -CompileOnly exited 1. MSBuild reported an access-denied move into the Hyperlight guest image cache and MSB3077. The direct solution Release build passed. |
| B03 · Compile-only with host access | Pass | Build-Release.ps1 -CompileOnly completed in 40.4 s and Build-Release.cmd -CompileOnly completed in 37.9 s. Both exited 0 with zero reported warnings and errors. |
| B03 · Native win-x64 release | Pass | Build-Release.ps1 completed in 310.7 s, exit 0, with WslLinux Off and the validated prepared Windows Help payload. It staged app and setup, stamped both 8.2.9, provisioned and verified eight Hyperlight guest runtimes, verified complete embedded Help, and cleaned 10 generated bin/obj directories. Independently verified all 11 SHA256SUMS entries. winx64.zip was 506,922,037 bytes, setupwinx64.zip 33,362,753 bytes and LocalGPTInstallerConsole.exe 74,158,294 bytes. None of these QA outputs were installed. |
| B03 · Other native RIDs | Pending | Native win-x64 completed. Other installed platform and native packaging checks require their target environments. |
| B03 · WSL delegation | Not applicable | Host-level WSL inventory returned exit 0 with zero installed distributions. |
| B04 · Cleanup preview | Pass | Clean-Build.ps1 -WhatIf would remove 1,965 items and skipped an overlapping protected documentation root. Preview ran in the isolated QA checkout. |
| B04 · Applied and repeated cleanup | Pass | Apply removed 1,963 generated items and skipped the protected documentation root. Repeat removed zero. The protection marker hash matched before and after. |
| B04 · Recovery cleanup | Pending | Controlled interruption and lock contention are open. Sandbox cleanup of the separate completed cold-restore cache hit Access Denied. After verifying the target and that it held no reparse points, removed that disposable cache with host access and recovered about 1.4 GB. The supported cleanup procedure ran separately. |

At 12:22:21 CET, both installed roots and Help HTML files returned HTTP 200. LocalGPT still owned port 5000 as PID 6608 and served 8,924 bytes of Help HTML. PublisherStudio still owned port 58071 as PID 3656 and served 8,832 bytes of Help HTML. Both PDF endpoints returned HTTP 206 and `%PDF-1.7` for bytes 0–7, with totals of 154,691,416 and 63,234,169 bytes respectively. Ollama still served 0.33.3 on port 11434 as PID 21612. QA build processes completed and the installed processes remained running.
## LocalGPT release changes and case coverage

| Shipped changes since 7.7.5 | Validation case and evidence |
| --- | --- |
| macOS launcher, lifetime, quit and DMG verification (abe1b97d, 8ac2f306, 1006d725) | A02–A04 and B05. Windows source checks passed. Native macOS launch, normal quit, and disk-image verification require a Mac. |
| Setup Council starter, confirmed choice and visible verdict (1381b305, 17c45cce, 288ebcf2, c761e080, 0f916612, e285f092) | S06 and L06. Observed the installed Council reach a visible review. Older-schema copy, persisted confirmation and verified approved dispatch remain open. |
| Translation language catalogs, literal preservation and Story Editor link (1e8b70d0, 09bd5a8a, eae787b8, 4e25c7ff) | L10 and W01. English–German literal survived in ASCII history. Main Chat omitted it. Linked translation needs 1-Wire trust. |
| Chat team selection, streamed errors and restored Council transcripts (cafce792, 1f207880, 6d79861e, cda4407e, b02aa57a) | L05 and L06. Local and RTX accepted direct chat. Steam Deck returned a visible bounded error. Active-stream stop, refresh/rejoin and archived transcript coverage remain open. |
| Provider changes, first-run routes, Council budgets and role evidence (bab0c2f1, e706f04a, 6870b5bc, bc70b909, d865284f) | L01–L02 and L04–L08. Four inventories and one local Council trial. Needs Neo, scratch profile for provider mutation, scheduler trials and measured role cases. |
| NUTS recovery, held-out scoring and LoRA (4c9d0750, 6f8d155d, cda4407e, 47624300, dda2af72, f5cc8105) | L08–L09. Inventory is available. NUTS fixture scores, persistence, no-adapter baseline and post-training scores remain open. |
| Wrapped and parallel builds, source closure, cleanup and tool provisioning (66e6e675, f185af97, 3f3c14bf, f42a66e3, d0389fca, c1ced1d8) | B01–B05 and S01–S04. Isolated Windows rows above contain build and cleanup receipts. Controlled interruption, lock contention and unprovisioned guest/browser execution remain open. |
| Documentation batching, Mermaid readiness and snapshot production (a2fd6e7e, a2367384, d7c714ac) | B06. Windows Help, PDF and Mermaid gates passed. Native non-Windows sizes and manual rendered exhibit comparisons remain open. |
| Media work, managed runtime and durable delivery (2bd97772, 0e530b2f, 5dc65d37, b2219952, 55d42479, edd49325) | L03 and LM01–LM04. Device probe passed. Actual local generation, held-out understanding and linked delivery need receipts. |
| Authenticated handoff, receipt reconciliation and publisher capability contracts (dcc887ba, e400650a, 4c643a0a, b2677ec7, e701d513, aeee5345) | W01–W05. Installed discovery and stored-trust diagnostics were observed. End-to-end dispatch, one-time receipt and reopen need renewed trust. |

Windows QA can rerun the local application and build cases. The desktop/profile owner is needed for an older-schema copy or designated reload and installation fixtures. Access to the other four test systems and the existing 1-Wire trust is needed to score the multi-host and linked cases. This table covers the shipped feature groups reviewed and leaves commit-level traceability open.
### Live HTML Help theme evidence

On the installed LocalGPT Help overview at `/help-docs/index.html`, open **Choose documentation theme**. The baseline was **Auto**, resolved to Dark. Choose **Light**. The page reported `data-bs-theme=light`, but the existing Mermaid node kept fill `rgb(31, 32, 32)` and the existing label kept `rgb(204, 204, 204)`. Reloading changed them to `rgb(236, 236, 255)` and `rgb(51, 51, 51)`. Choose **Dark** and observe the reverse. Reload restored the dark render. Returned the preference to Auto and verified the dark diagram rendered again. The checked-out Mermaid loader chooses its palette at initialization and renders the page's diagrams once. The observed installed behavior matches that code path.
