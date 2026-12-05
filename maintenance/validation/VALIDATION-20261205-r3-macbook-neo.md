# LocalGPT installed validation · 20261205-r3 · MacBook Neo

Recorded 2026-12-05 17:54:07 CET. This report records installed acceptance on the MacBook Neo under shared Ollama load.

QA branch `codex/qa/20261205-r3/macbook-neo`. This repository source base `7c844c5d96560207b2ff0d074ac121bd0820cbeb`.

Companion report on the same QA branch. [Companion report](</private/tmp/qa-20261205-r3-Neo PublisherStudio/maintenance/validation/VALIDATION-20261205-r3-macbook-neo.md>).

## Observed environment

- MacBook Neo Mac17,5, Apple A18 Pro, 6 CPU cores, 5 GPU cores, Metal supported, 8 GiB unified memory. macOS 27.2.1 (26B131), native osx-arm64. Edge 158.0.4370.45.
- Free space at start was about 333 GiB on the repository volume and 34 GiB on the system volume.
- Installed LocalGPT 8.2.9 at `http://127.0.0.1:49466`, PID 3086. Installed PublisherStudio 5.2.2 at `http://127.0.0.1:58071`, PID 3213. `lsof` mapped each process to its installed `/Applications` bundle. Ready timestamps were 10:56:02 and 10:56:16 CET.
- Ollama 0.40.19 was running on port 11434 from `/Volumes/LegendaryNeoSSD/Applications/Ollama.app`, PID 7072 at the follow-up check. Source SDK was .NET 10.0.404 / MSBuild 18.9.15. PowerShell 7.6.5, arm64 Node 24.20.0, npm 12.0.2 and CPython 3.14.7 were present on the host. QA checkouts were created at paths containing spaces.

## Case results

| Case and mode | Status | Observation and remaining verification |
| --- | --- | --- |
| A01 LocalGPT installed host | Pass | Owner opened the installed icon. Edge loaded loopback 49466. Launcher and listener confirm PID 3086, backed by the installed app bundle. |
| A01 LocalGPT file serving and refresh | Pass | The installed Help served its HTML index and a second User guide page. A different smoke case ran, and a scratch project persisted across refresh. |
| A01 LocalGPT scratch artifact | Fail | Chat accepted a scratch attachment but did not yield a verified file download. Test Lab Datapack ZIP requested one exact approval c57ae798. After approval, retry returned HTTP 400 Fresh, specific human confirmation is required. No ZIP receipt. |
| A01 PublisherStudio installed host and file round trip | Pass | Owner opened the installed icon. Edge loaded loopback 58071; launch log and listener confirm PID 3213. Saved native publication, opened it from Downloads and saw the PNG on page 1 of 4. After the Help check and browser refresh, reopened the native file again and verified the image and four-page count. |
| A01 console, themes and reboot | Pending | LocalGPT switched from Office White to Fluent Dark and back, with text and background colors responding and Chat controls present. Restored the two-step Office White route. An owner-approved reboot and a PublisherStudio-specific dark-theme check remain open. |
| A02 installed reuse | Pass | Both installed bundles received macOS Launch Services open events. LocalGPT and PublisherStudio retained one listener each at the existing origins with PIDs 3086 and 3213. Both health and static Help file requests returned HTTP 200 after the events. |
| A03 installed Quit/relaunch | Blocked | This case needs an owner-led quit and relaunch window. The user asked to keep both current installations running. |
| A04 macOS launcher PowerShell fixtures | Pass | Both repositories: `pwsh -NoLogo -NoProfile -File tests/Test-MacLauncher.ps1` exited 0 on arm64. Visible console, browser handoff, lifetime, reuse and graceful quit fixture checks passed. |
| A04 PublisherStudio native notarization fixture | Pass | `pwsh -NoLogo -NoProfile -File tests/Test-MacReleaseNotarization.ps1` exited 0. Simulated recovery and serial notarization accepted the arm64 package and image. No external notarization ran. |
| A04 LocalGPT macOS disk-image verification fixture | Pass | `pwsh -NoLogo -NoProfile -File tests/Test-MacReleaseNotarization.ps1` exited 0. Simulated transient DMG verification, retry, and notarization transactions passed. No live notarization in this fixture. |
| A04 Windows and Intel runtime | Not applicable | This machine is Apple silicon, osx-arm64. Windows and Intel runtime require their own native systems. |
| B01 LocalGPT clean restore | Pass | The network-approved cold restore and warm repeat succeeded in the QA checkout with a space in its path. Earlier NU1301 attempts preceded the successful retest. |
| B01 PublisherStudio clean restore | Pass | The network-approved cold and warm repeats succeeded with an isolated package cache and bundled wire package. Earlier DNS errors preceded the successful retest. |
| B02 LocalGPT Debug/Release | Fail | After restore recovered, Debug reached the macOS synthetic launcher check and failed. Release compilation and packaging entry points were exercised separately below. |
| B02 PublisherStudio Debug | Fail | The source build produced the assembly and fresh DocFX HTML, then failed at browser PDF chunk 7. Earlier npm DNS errors cleared on retry. |
| B02 PublisherStudio Release | Fail | The network-enabled direct Release build failed at Test-MacLauncher.ps1:122 because the fixture relaunch did not reopen the single expected host. |
| B02 Windows solution wrappers | Not applicable | Run on a supported Windows test host. |
| B03 LocalGPT release compile-only | Fail | After cold restore passed, compile-only hit an MSBuild command-path quoting failure. The documented unspaced build-storage override advanced the check to Test-MacLauncher.ps1:103, which exited 1. |
| B03 native release and development scripts | Blocked | Both Debug and Release development entry points and both compile-only entry points were invoked. Production signing and notarization require the authorized release window. |
| B04 clean WhatIf, both repos | Pass | `pwsh -NoLogo -NoProfile -File Clean-Build.ps1 -WhatIf` completed in both disposable checkouts. LocalGPT reported 0 targets; PublisherStudio reported 1 generated obj target. |
| B04 real cleanup and repeat, both repos | Pass | Ran the cleanup twice in each disposable checkout. All four exits were 0; tracked source diff was empty. |
| B04 rebuild and lock recovery | Pass | The native build commands restored and rebuilt from isolated checkouts after cleanup. Independent cross-process fixtures refused contention and recovered the same lock after the isolated owning PowerShell process was terminated in both repositories. Build outcome rows record other gates. |
| B05 live baseline, both apps | Pass | Installed bundle versions 8.2.9 and 5.2.2, arm64 Mach-O web hosts owned launcher-announced origins. Edge showed both app tabs with their icons and the PublisherStudio ribbon and canvas. |
| B05 live update/repair and restart | Blocked | A user-run installer or repair window is required for the installed update and restart checks. |
| B06 installed documentation files | Pass | Both installed Help menus loaded their DocFX HTML. `pdfinfo` read 5,124 LocalGPT and 2,813 PublisherStudio PDF pages. Visually inspected both Poppler-rendered covers. The product/version headings were readable; a few decorative LocalGPT cover glyphs rendered as squares. |
| B06 native documentation builds and Mermaid gates | Fail | Fresh PublisherStudio DocFX HTML and link preflight passed. The Debug build reached PDF chunk 7 and exited at the browser print gate. Separate installed-site desktop and narrow gates passed. |
| B06 PDF batch policy, both repos | Pass | Executed each source policy at 18 RAM values, exact and intermediate thresholds. Both returned 8 pages at 8 GiB, 75 on Mac/Linux at 32 GiB, and Windows native policy values 32 at 16 GiB and 100 at 49 GiB. Dry policy only. |
| B07 source coverage and change mapping | Pending | Source commits were mapped using LocalGPT v7.7.5 and the assumed PublisherStudio 5.0.8 comparison checkpoint. Installed LocalGPT schema replay passed on two synthetic copies. The PublisherStudio historical-format exercise is tracked separately. See B07-source-change-map.md. |
| S01 Toolchains and Setup inventory, installed | Pass | Setup guide reported A18 Pro, 8 GiB, 1 hardware device, 2 provider profiles and 70 installed model entries. Toolchains reported 32 profiles, Node 24.20.0 / npm 12.0.2 and Python 3.14.7; managed entries were marked unvalidated. |
| S01 Setup Council inventory and reviewer | Fail | Fresh run 7b5dba93-51b6-4e64-ab45-87a251170e73 picked local qwen3-embedding:4b through installed-model fallback. Runtime refused specialist-only chat routes and reviewer produced no valid bounded JSON. No setup intake receipt. |
| S02 installed operator / managed Python | Pass | Ran the installed-app operator console in a scratch directory with LocalGPT-managed Python, wrote and reopened receipt.txt. `codex-python-ok 42`, exit 0. Console operation 81cef102-81fd-4916-8476-ff630f61a776. |
| S02 installed operator / Node.js and npm | Pass | Ran `/usr/local/bin/npm run qa` with system Node in the installed ASCII operator. Wrote and reopened `codex-node-ok 42`, exit 0. Console operation 250659c0-95d2-4146-bebe-f17fda897efb. |
| S02 installed operator / .NET and C# | Pass | Ran `/usr/local/share/dotnet/dotnet restore`, `build --no-restore` and `run --no-build` in an `&&` chain through the installed operator and reopened `codex-dotnet-ok 42`, exit 0. Operation 0968db6b-d5d0-4ed4-89e4-cb2ab9c8b714. |
| S02 managed job after installed relaunch / development and Council lanes | Pending | Repeat Python after the A03 lifecycle test and verify through the dedicated process profile and Chat/Council workflows. The operator receipts above verify the actual installed-app execution path. |
| S02a missing-runtime detection and offer | Pass | The installed LoRA readiness check identified missing torch in the managed Python interpreter. Install lists an Apple Metal profile for arm64 CPython 3.10–3.15 and separates it from the generic pip profile. |
| S02a acquisition, interruption and resume | Blocked | The intended active installation lacks the media stack. Installation/repair in an approved scratch environment, verification and the dependent reruns remain open. |
| S03 ASCII terminal | Pass | Embedded Zsh operator ran `printf`, printed `codex-terminal-ok 42` and exited 0. Operation 91fc7e8a-2c2e-409a-b90e-bba0769f3934. |
| S03 Python Session sandbox | Fail | Guest queued, then failed before payload launch. Bundled CLI digest did not match build-time receipt. Run b5e4d2f3-8b74-4d2f-8111-d9c61aedc4b4. |
| S03 JavaScript Node.js 22 Session sandbox | Fail | Guest queued, then failed with the same CLI digest check. Run d0f319b4-295b-46de-be78-c7255c17541e. |
| S03 Hyperlight success and deny boundary | Blocked | Both attempts failed at CLI integrity before code launch. Installed signed arm64 `hluk` SHA-256 starts 7db6244752e3; the manifest expects 26cb748a3076. Reverify packaging receipt against final signed binary, then rerun the benign guest and boundary fixtures. |
| S04 WASM build and execution | Blocked | Opened standalone workbench and Chat browser sandbox. Standalone page explicitly reports reviewed Wasmer/Clang bundle missing; Compile and Execute disabled. The Setup Council failure also blocked the reviewed helper and approval lane. |
| S05 Learnbase preview, approved import, held approval | Pass | Test Lab previewed octocat/Spoon-Knife main. The filter matched README.md only. The approved import created 1 knowledge entry. A styles.css preview remained unapproved and Import stayed disabled. The initial extensionless Hello-World README matched but imported 0 entries. |
| S05 Setup Council and coding citation | Blocked | Setup Council stopped before Learnbase request intake. Repeat intake and later coding citation after a chat-capable provider responds. |
| S06 exact-once scratch approval retry | Fail | Test Lab queued c57ae798, the UI saved the approval with Exact request once, and the retry returned HTTP 400 asking for fresh specific confirmation. Setup Council skip/deny/poll and rejoin remain open. |
| L01 live provider connectivity refresh | Fail | Initially the Install page showed the live loopback inventory. At 11:28 CET its refresh and direct test returned a 3 s timeout while PID 1629 still listened. LM Studio 1234 and local 8080 returned connection refused. Saved Ollama-compatible and Ollama cards point to the same loopback host. |
| L01 disposable provider setup | Pending | First-run, add/edit/remove and service restart remain open in a disposable profile. |
| L02 external model store | Pass | Installed UI reported the live directory /Volumes/LegendaryNeoSSD/ollamamodels while separately displaying a different saved override. No model move occurred. |
| L02 provider pull and reconnect | Pending | Pull/reload, LM Studio equivalent and disposable drive/reconnect coverage remain open. |
| L03 macOS Python architecture | Pass | `Test-MacPythonArchitecture.ps1` loaded the installed LocalGPT.dll and accepted universal Python and its library, rejected an x86_64-only fixture, and confirmed the supported Metal profile. |
| L03 embedded Python.NET runtime | Fail | Install → Local AI runtimes → Probe Python.NET reproduced failure. Current launcher log identifies PythonNetRuntimeCoordinator.EnsureInitialized TargetInvocationException for runtime_probe. Operator Python on the same installed process passed its separate test. |
| L03 managed media and Metal inference | Blocked | Install showed zero specialized models, no detected embedded device, and a missing torch package on LoRA readiness. Provision/recover the intended media runtime then rerun the model and device receipts. |
| L04 role inventory and quality | Pending | Setup inventory and hardware labels were observed. Specialist capability measurements, model quality and all role recommendations remain open. |
| L05 Chat | Pending | Both standalone Ollama turns streamed successfully, remembered the nickname and reopened after reload through All saved chats with the original provider route. Regeneration passed. Stop, image, attachment context and provider-failure checks have separate dispositions. |
| L06 shipped Council teams and five hosts | Fail | All 33 enabled shipped teams received a fixture through installed Chat. The ledger records the actual verified outcomes and retests. Five distinct hosts completed the separate live General Council. |
| L07 context and synthesis | Fail | Explicit 4,096 and 16,384-token roads on the same RX 7900 XTX route completed both arithmetic fixtures. The structured fact-retention fixture missed required evidence at both budgets. The distinct 32,768-token M1 Max test reached the 360-second client deadline. |
| L08 NUTS and all model routes | Pass | The 71-case NUTS scenario completed across five model routes with 355 stored receipts and 109 correct. Rejoin resumed the original run ID. The separate per-variant inference coverage row records the broader inventory. |
| L09 LoRA readiness and training | Blocked | The installed Neo managed training backend reported missing torch. The RTX 3060 base and LoRA tags were compared separately against three new held-out cases. |
| L10 specialist translation, OCR/vision and tools | Fail | The German and French translation Council dispatched on two TranslateGemma hosts and synthesized on RX 7900 XTX Qwen. The first output retained the German fixture and truncated the French portion. Direct Neo guard, tool selection, OCR and embedding probes passed. |
| L11 Chat/Council development | Blocked | Direct installed operator jobs passed, but Setup Council failed at model selection and sandbox integrity failures stop guest execution. Separate Chat/Council C# and Python run with approvals and workspace checks remains open. |
| L12 Projects / Test Lab smoke | Pass | Created QA 20261205-r3 MacBook Neo with its disposable .NET project location. Project persisted after refresh. Test Lab Health returned HTTP 200. |
| L12 menu walk, themes and DevExpress actions | Pending | Opened every installed menu, including Projects, Game Studio, Project Maintenance, SQLite, Data Management, Remote Control, DX Functions, 1-Wire Security and Minecraft Mod Builder. Verified Theme Fusion lists light and dark palettes. Representative save, grid and form actions and theme switching remain separate. |
| LM01 image and OCR | Blocked | Installed managed runtime shows zero specialized models and embedded probe failure. Created a known-text PNG fixture. Browser file chooser timed out for the paired OCR attempt; OCR request and result remain open. |
| LM02 LocalGPT video | Blocked | No managed video model is installed and the embedded runtime probe fails. PublisherStudio trim tested separately. |
| LM03 speech, audio and music | Blocked | The installed managed runtime has no specialized models and the embedded probe fails. Whisper runtime/media backend and subsequent execution remain open. |
| LM04 media delivery | Blocked | The owner renewed 1-Wire and handshake passed. No generated LocalGPT media fixture is available from the failed managed runtime, so end-to-end media delivery remains open. |
| P01 native save/reopen smoke | Pass | Created four 320 × 180 mm pages. Native save and reopen retained page count and image. |
| P01 remaining authoring and imports | Pending | Template round trip, undo/redo, arrange, autosave recovery, guide/zoom and ODG/ODP cases remain open. |
| P02 Story Editor local text | Pass | Applied multiline text including the literal {name}, 06:30 and café. It appeared in the canvas. Story document used the existing frame style. |
| P02 Story Editor translation | Fail | The linked Story tab offered the shared language picker. Submitted English to German and got No TranslateGemma model is available. Additional rewrite/formatting range and a successful translated save/reopen remain open. |
| P03 spreadsheet authoring and calculation | Pass | Created a blank workbook in the ribbon, entered 12/18/30 and used the formula ribbon for Sum/Average. Editor, canvas and standalone presentation exposed 60/20. |
| P03 remaining spreadsheet operations | Pending | Chart binding, relative/absolute reference testing, style, sort, filter, workbook import/export and linked AI remain open. |
| P04 image/shape and Layers smoke | Pass | Imported qa-field-station.png; it rendered after native reopen and in standalone HTML. Inserted rectangle on page 2 and saw the shape in Layers. |
| P04 extended drawing and Picture Studio | Pending | Connectors/freehand, picture crop and adjustment, ordering round trip and raster/SVG export remain open. |
| P05 Video Studio trim | Pass | Imported known synthetic qa-observatory WebM, changed trim bounds from 0–2.07 s to 0.25–1.75 s and inserted a 1.5 s timeline clip. |
| P05 extended media, conversion and streaming | Pending | Playback sync, captions, audio edits, converter/cancellation and approved local streaming remain open. |
| P06 plain Chat panel smoke | Pass | Inserted Chat in Panel Studio, saved Readings chat, saw preview messages in standalone HTML on the readings page. |
| P06 sizing and AI Chat variants | Pending | Installed canvas numeric and drag resize passed, and the 390-pixel Component Studio preview scrolled long content with Send inside the frame. Independent phone-canvas and standalone-export resizing remain open. |
| P07 linked ribbon AI Chat | Pass | The earlier missing-participants error was visible. The installed AI Chat component then completed a linked retry through RX 7900 XTX qwen3.5:9b and showed the expected 60. The related formatting and server-alternate checks have separate dispositions. |
| P08 animation, data and component audit | Pending | Ribbon entries for barcode, animation and data were visible. Per-component actions, DevExpress AI coverage and exported interactions remain open. |
| P09 native and three export downloads | Pass | PublisherStudio launcher log confirms native JSON, interactive HTML, single-file site HTML, and structured ZIP. Structured ZIP reported 83 assets. Native JSON reopened. |
| P09 standalone interactive HTML | Pass | Opened local file in Edge, saw page 1 and PNG, then advanced to page 3 with Next/Right Arrow. Page 3 showed 12/18/30, 60/20 and Chat preview. With Next focused on page 3, Right Arrow advanced to 4 of 4. |
| P09 standalone video playback | Fail | Page 4 showed the exported video controls and 0.25 s trim position, but Edge reported the media could not be played. Recheck source playback and compare the preserved embedded WebM with the file and structured-site variant. |
| P09 complete matrix and other formats | Pending | The scratch fixture used default page labels and title; remaining controls, audio/captions/animation, complete offline matrix, structured ZIP playback, AI, responsive layout and other formats are open. Direct filesystem hashing in Downloads was denied by macOS. |
| W01 linked German translation | Fail | The encrypted 1-Wire call returned a real TranslateGemma result with the correct meaning, {name}, 06:30 and Café. The two paragraphs became one. One-use approval 924ca984 was consumed. Correlation 0b7c847f-7af8-49db-958b-862b4764029b. |
| W02 linked spreadsheet Council action | Fail | PublisherStudio generated the scoped spreadsheet work request. Both logs match WorkAccepted / WorkResult 920b0767-38e9-4aaf-a130-0295b535b7b3. Result lacked CouncilParticipants and the delivery tracker confirmed no content was inserted. |
| W02 linked Picture Studio OCR | Blocked | Live directory advertises localgpt.vision.ocr. The file chooser timed out while importing the synthetic sign in the alternate browser, before dispatch. Retry sign import and OCR in Edge. |
| W03 linked document and media return | Blocked | The scoped synthetic text note completed through the installed 1-Wire function, both approvals, PublisherStudio page 5 and LocalGPT download. Managed media generation still lacks its runtime prerequisite. The Council-initiated document and media workflow remains open. |
| W04 reconnect before renewal | Fail | The pre-renewal UI refused its transport reconnection and used an ambiguous trust message for its verification window. The tester confirmed the saved pairing remains valid. The same pairing completed the later translation request. |
| W04 renewed trust and reciprocal handshake | Pass | The owner renewed trust. PublisherStudio showed Connected and linked and 1 trusted peer. Both logs match TCP HelloAck and CapabilityResponse 3f08c9df-ba62-4d5e-b2ae-8423d26c1109. Both installed hosts retained their PIDs. |
| W04 one-use approval and French denial | Pass | German fixture consumed its one-use approval. French fixture opened its own exact approval, and declining it returned the tester note in PublisherStudio. Both logs match the denial Error ece7fab0-33e1-49bb-8b0f-f16638f17dfa. |
| W04 disposable restart, replay, cancel and retry | Pending | Remaining W04 scenarios need their own scratch operations and, for restart, the approved session. |
| W05 live capability directory | Pass | After renewal, the negotiated surface displayed localgpt.text.translate and localgpt.vision.ocr. Both logs matched the capability directory response. Actual translation, spreadsheet and ribbon Chat request results are tracked under W01, W02 and P07. |
| W05 remaining capability execution and audit | Pending | Complete the inventoried routes by capability, including remote and plugin services, with individual execution and result evidence. |
| All five endpoints, installed Ollama Test Connection | Fail | Neo loopback 127.0.0.1:11434 timed out with the listener present. Four LAN probes all returned No route to host: M1 Max .81, RTX 3060 .66, RX 7900 XTX reference .68, Steam Deck .74. Address ownership on .68 remains unconfirmed. Restored the unsaved URI draft to loopback. No provider settings were saved. |
| Five-host preset, model and specialist role coverage | Pass | Installed Chat saved and reloaded the named five-host preset. Council 4545b685-bfb1-4759-81f7-a4453e867574 preserved the prompt after rejoin, logged five independent provider-qualified routes and returned the expected total 60. |

## Follow-up case receipts

| Case and mode | Status | Observation |
| --- | --- | --- |
| A01 late health and installed Help retest | Pass | Both installed health endpoints returned HTTP 200. LocalGPT served 8,924 bytes and PublisherStudio 8,832 bytes at `/help-docs/index.html`. Both installed PIDs stayed attached to their origins. |
| B01 LocalGPT cold and warm restore retry | Pass | Network-approved isolated cold .NET restore completed using its fresh package cache. A repeat with the same cache exited zero and reported that all projects were up to date. |
| B01 PublisherStudio cold and warm restore retry | Pass | Network-approved isolated cold .NET restore completed, including the bundled wire protocol package. A repeat with the same cache exited zero. |
| B02 LocalGPT Debug gate retry | Fail | Exit 1. Embedded-resource and LocalAI validations ran. Test-MacLauncher.ps1 stopped at line 103 with Launcher did not start its own web host. The fixture had passed in its earlier standalone execution. |
| B02 PublisherStudio Debug gate retry | Fail | The C# assembly and fresh DocFX HTML were produced. Browser printing failed at PDF chunk 7 after bounded retries. The log also showed an Edge Crashpad access error. |
| B03 LocalGPT compile-only with spaced storage path | Fail | The macOS compile-only command restored packages. Its generated MSBuild shell command split the scratch path at the first space. A supported alternate build storage path was tested separately. |
| B03 PublisherStudio compile-only with spaced storage path | Fail | Launcher and compatibility fixtures passed. MSBuild split its generated shell-command path at the first space under artifacts/.build-storage/tmp. The supported unspaced storage was exercised separately. |
| B03 PublisherStudio development Debug and Release | Fail | Debug stopped at Test-MacLauncher.ps1:103, Launcher did not start its own web host. Release reached line 146, Terminating the launcher must gracefully stop its web host. Both exited 1. |
| B03 LocalGPT development Debug | Fail | Build-LocalDevelopment.ps1 -Configuration Debug -Platform arm64 exited 1 at Test-MacLauncher.ps1:103. |
| B03 PublisherStudio compile-only with unspaced storage | Pass | Build-Release.ps1 -CompileOnly -Runtime osx-arm64 exited 0 with FUTURE2_BUILD_STORAGE_ROOT under an unspaced scratch path. Release compilation and source gates passed for the installer and web solution, 0 warnings and 0 errors. |
| B04 PublisherStudio contention and retry | Pass | The repository lock helper refused a second acquisition while a scratch lock was held, then granted the retry after disposal. |
| A01 LocalGPT installed scratch-artifact readback | Pass | The installed diagnostic GET for the exact scratch upload returned HTTP 200 in 2.267 seconds and matched all 29 characters. The separate ZIP action remained blocked by confirmation. |
| A01 Test Lab custom-route input binding | Fail | After editing the scratch-read route, the Test Lab ran its previous engineering benchmark route. The incidental exact approval bce2f7f9 was declined. A subsequent request returned 403. The benchmark was never approved or executed. |
| B04 both repositories interruption recovery | Pass | Competing PowerShell process exited 1 while the isolated owner was still active. The owner was interrupted with SIGTERM and reacquiring the same lock succeeded in each repo. No installed process was involved. |
| B07 LocalGPT installed older SQLite upgrade | Pass | A program loaded the installed 8.2.9.0 assembly and migrated synthetic copies from the v7.7.5 terminal migration. Normal and missing-initial-history variants both reached 36 migration IDs, zero pending, one preserved marker, one ModelAdapterRevisions table and integrity_check ok. |
| L05 standalone Chat arithmetic and context | Pass | Installed Chat used the exact RX 7900 XTX qwen2.5:1.5b option. The two-turn fixture returned 60 and then recalled Linden. Ordinary reload returned to the default route without the fixture transcript on screen. |
| L05 saved standalone transcript and provider restored | Pass | With auto-load off, ordinary reload opened the default chat. Selected the exact fixture under All saved chats. It restored both user turns, 60, Linden and qwen2.5:1.5b on RX 7900 XTX. |
| A01 LocalGPT light and dark browser rendering | Pass | Office White had RGB 255,255,255 background and RGB 33,37,41 text. Fluent Dark had RGB 32,32,32 background and white text. The composer remained visible. Restored Office White and reset the scratch theme route to the original two entries. |
| B06 PublisherStudio fresh HTML and complete PDF | Pass | The native unsigned release preparation verified one new DocFX help snapshot. Link/accessibility preflight counted 813 HTML files, including 789 API pages. The PDF had 2,846 pages. Rendered pages 21 and 38 and visually checked their multiline diagram labels. |
| B07 PublisherStudio older-source templates through installed API | Pass | The installed publication API validated, saved and reopened both historical 5.0.8 source fixture files. Business Presentation retained 5 pages and 30 objects. Photo Blog retained 4 pages and 14 objects. All exact IDs and both titles stayed stable. Both source files used format 1.58. |
| L05 standalone Chat regeneration and stop control | Pass | The longer scratch turn displayed stream acceptance and rendered a list. Regenerate was scoped to its exact assistant response and the earlier two turns survived. No standalone per-response Stop control was exposed in the observed UI. |
| L06 Configuration Steward shared-load five-host retry | Blocked | Installed Chat bound the five-host QA preset but preflight refused that specific run while the exact M1 Max qwen3.5:2b route was unavailable. The same route had already contributed during the completed all-five runs. The read-only installed health endpoint returned separately. |
| P01 template recovery and measurement units | Pass | The recovery copy of the exact QA-named template contained all five pages. View > Units changed the ruler to inches and returned to millimetres. The selected dimensions stayed 297 × 167 mm in the page readout. |
| W03 text note through installed 1-Wire | Pass | LocalGPT consumed the exact approval 0c89bf59 once. PublisherStudio requested and received its case approval, then showed the note on page 5. Both logs match Invoke, ApprovalRequired and WorkResult e84419f8-ba38-47af-aea8-898b0bb9bc7d. The installed download returned HTTP 200 and all 65 bytes matched. An independent recovery copy held one object with the exact title and text. |
| W05 PublisherStudio editor directory via live 1-Wire | Pass | The read-only installed function returned a Completed receipt for the active five-page QA editor. It supplied that editor ID for the scoped document-delivery request. |
| P01 installed Business Presentation template | Pass | The installed template picker reported 5 pages and 18 animated objects. Created the editable fixture, navigated to Decision on page 5 and observed the save notice for Business Presentation.pubstudio.json. Independent access to that browser download could not be verified. |
| P08 installed Business Presentation entrance playback | Pass | On Decision, Preview page set the animated text and shape to opacity 0. Both returned to opacity 1 after the preview finished. |
| P06 installed AI Chat canvas height and drag | Pass | The numeric control changed 155 mm to 95 mm. The measured unscaled message list shrank from 458 to 252 px. A drag then increased the saved height to 119.69 mm and the message list to 337 px. The composer and Send stayed inside the chat frame. |
| P06 Component Studio responsive preview and long-message scroll | Pass | At the 390 px phone simulator the list was 281 px high and held 5,033 px of content, with scrollTop 4,752 at the newest reply. At the wide preset the list was 146 px high. The composer and Send stayed within both preview frames. |
| P07 related 1-Wire AI Chat request and result | Pass | PublisherStudio showed 60 for the short fixture. Both launchers recorded CouncilRequest, WorkAccepted and WorkResult with correlation c5027c81-57ac-4b4c-a7d1-5dcae6e2533d. LocalGPT durable audit b15f4928-a91d-4574-a02d-0f5e06a1b635 identifies RX 7900 XTX qwen3.5:9b. |
| P07 long Markdown and Unicode in phone preview | Fail | The 1,062-character fixture completed through LocalGPT run 0f3d575c-ab5c-440b-a653-76525dc15a2c and wire correlation 9a363ff7-6f5b-42e1-ba43-189ee2c8fbef. 06:30 and café survived and bold rendered. The returned Markdown heading and table appeared as literal markup. |
| P08 PublisherStudio JavaScript regression suite | Pass | Node standard test runner finished all 51 source regression tests, with 51 passed, 0 failed and 0 skipped. The suite includes separate reciprocal 1-Wire and responsive Mermaid contracts. |
| L10 LocalGPT installed OCR API and workspace upload | Fail | The installed capability endpoint identified glm-ocr:latest on Neo Ollama 0.40.19 as ready. The second bounded sign upload returned HTTP 200 and one quarantined file, zero warnings. The workspace OCR client hit its 90-second deadline, and the controller logged failure after 99.848 seconds. |
| L10 translation Council explicit larger-budget retest | Fail | Run 6307abc9-e769-4aea-acf4-9af2401d4a4e reached General consensus following provider startup recovery, then reported ObjectDisposedException for its CancellationTokenSource. |
| B06 installed Mermaid and negative fixtures | Pass | LocalGPT passed 12 installed desktop/narrow layouts and PublisherStudio passed six. Both gates rejected the synthetic direct Mermaid markup. PDF diagram pages 36, 21 and 38 were rendered and visually inspected. |
| S03 Hyperlight package verification | Fail | The deployed signed arm64 hluk digest starts 7db6244752e3. The manifest and the cached CLI digest start 26cb748a3076 and both binaries report the same Mach-O UUID. All eight guest image hashes match the manifest. |
| L09 stored base and adapter held-out comparison | Fail | Installed NUTS measured both stored RTX 3060 tags against the same three new 4K cases. All six returned ProviderHttpFailure. The comparison produced no quality score. Run 8c71ea4a-eced-4fb0-aaab-5c3320562190. |
| L10 Neo native specialist routes | Pass | The installed Ollama API returned exact OCR text for both lines, safe for the benign guard case, and the expected mock tool selection. Embedding relevance scored 0.805782 against a distractor score of 0.237956. |
| L10 installed Chat OCR upload | Blocked | Chat selected the exact glm-ocr:latest Ollama route. The known-image file chooser failed to return an attachment. The direct provider case completed separately. |
| P02 German Story draft persistence | Pass | Applied the linked proposal to the Story frame. The German content was visible on the canvas after refresh and a fresh browser session listed the dated QA draft for recovery. |
| P02 RichEdit reopen stability | Fail | Reopening/reapplying the Story sequence encountered an unhandled circuit error from DxRichEdit.OnMailMergeSettingsChangedAsync. The draft content recovered on refresh. |
| P09 exported file verification | Blocked | The three exact native, HTML and ZIP downloads were present with sizes and timestamps. macOS denied reads from the Downloads files in both shell attempts. The original standalone browser navigation evidence is in the P09 rows. |
| W01 German specialist transport and preserved variables | Pass | Matched Invoke, ApprovalRequired, WorkAccepted and WorkResult on both peers. PublisherStudio displayed translategemma:4b and LocalGPT consumed the exact approval once. |
| L06 large installed API Council | Fail | The installed diagnostics Council recorded 253 distinct routes, 253 independent answer attempts, 253 review attempts and 195 logged recoveries. It returned the expected sum 42 in 914ec3f8-343b-495f-8f70-010e3586f962. At the effective 2,048 context and 256 output token settings, 449 replies on 152 distinct routes were usable and 252 of 701 steps reported errors. |
| L06 five model-weight boundary routes | Fail | The closest excluded route on each host received a 2K arithmetic retest, c8ee8456-524c-4e7d-aeea-eeead2059604. Steam Deck returned nine usable steps. The other four exact routes reported eight errors across context, startup and reachability checks. Final answer was 2, expected 42. |
| L06 Neon Relay full match | Pending | Run dc0bd300 logs 15 consumed player inputs. Latest observed phase was round 30, Pass keyboard to Player 1 · loop 8/10 · X revision 8. |
| L10 Neo embedding route inventory | Fail | All 7 catalogued loopback embedding routes received the same relevance case. 6 passed cosine ordering. The route ledger records timeouts and successful scores. |
| L08 entire installed inventory, per-model execution | Blocked | Inventory contains 315 distinct provider-qualified rows. The large fixture selected 253 completion routes. The per-model file records 18 routes without text completion, 13 dedicated specialist routes and 31 above the selected shared-load weight ceilings. Dedicated sample results are tracked separately. |

## Shipped Council teams

Each team used a small synthetic fixture. Advisory smoke results cover the response requested in the fixture. The separate development, media and PublisherStudio rows carry the execution and delivery checks.

| Team | Trace | Started UTC | Status | Observation |
| --- | --- | --- | --- | --- |
| `initial-setup-assistant` | `518f0a3f` | 2026-12-05 12:33:41Z | Fail | Setup intake exhausted its retries and the final text contained discovery output in place of the requested runtime verification checks. |
| `ascii-doom-council-adventure` | `a3e4e6b0` | 2026-12-05 12:54:50Z | Fail | The corridor session bootstrapped. The opening player model returned no usable answer and the fixture did not get a door choice. |
| `ascii-hot-seat-showcase` | `dc0bd300` | 2026-12-05 12:55:05Z | Pass | Both human seats received and consumed controlled input. The workflow invoked deterministic arena resolution and ASCII rendering, then asked for the next pair of inputs. Full-match completion is tracked separately. |
| `configuration-steward` | `d1ff885d` | 2026-12-05 12:32:43Z | Fail | The 4K investigator exhausted three retries after empty replies. The final message gave neither requested endpoint check. |
| `dynamic-web-research` | `ba66fcae` | 2026-12-05 12:35:19Z | Fail | The function discovery handler dispatched. The final response returned a context-trimmed transcript and lacked two verified checks. |
| `embedded-firmware-wiring` | `7ab0d2c6` | 2026-12-05 12:36:05Z | Fail | Readiness and expert preparation ran. Synthesis returned tool-discovery content and gave no usable explanation of the series resistor. |
| `game-engine-extension-development` | `2a590161` | 2026-12-05 12:36:20Z | Fail | Architecture, design and verification ran. The final answer claimed an Ollama camera-clamping library and missed the requested pure function. |
| `game-project-development` | `bcad1e6d` | 2026-12-05 12:36:53Z | Fail | The workflow reported incomplete and named missing project.game.build and project.game.start receipts. |
| `game-project-discovery` | `f1c6db93` | 2026-12-05 12:38:19Z | Fail | Discovery completed without the requested keyboard-navigation criterion after an empty model reply. |
| `game-project-playtest` | `164c8747` | 2026-12-05 12:46:24Z | Pass | Returned a reproducible one-cell movement test with the expected grid-position check. |
| `game-scene-art-curation` | `a3ff126f` | 2026-12-05 12:47:09Z | Fail | The final report asked for clarification and omitted the pattern for scene-01 and scene-42. |
| `game-director-runtime` | `c70b063e` | 2026-12-05 12:47:36Z | Pass | Suggested a concrete pacing action at the specified 60-second threshold. |
| `general` | `4545b685` | 2026-12-05 12:44:21Z | Pass | The first fixture f0389833 had a failed completion review. The later installed Chat run used five distinct endpoints, preserved the original run on rejoin and returned the exact total 60. |
| `green-dragon-runtime-story` | `f508fc8f` | 2026-12-05 12:55:24Z | Pass | Five routes admitted, three story loops completed and the workflow emitted its story completion marker with a one-sentence dragon and lantern scene. |
| `adaptive-model-benchmark` | `6b3478fc` | 2026-12-05 12:48:39Z | Pass | Executed the one-target benchmark workflow and returned its recorded coverage verdict. The benchmark-specific output was verified separately from free-form arithmetic. |
| `java-hosted-development` | `545f573e` | 2026-12-05 12:49:17Z | Pass | Returned a valid Java integer sum. Further audit entries with the same test text require distinct user-message and derived-run correlation before classifying deduplication. |
| `kernel-creature-tournament` | `7b095c61` | 2026-12-05 14:13:02Z | Pass | Five distinct model tags across five Ollama hosts passed Chat admission. The tournament engine reached its completion condition after 12 trainer/creature loops and returned the TOURNAMENT_COMPLETE marker at 16:06:10 CET. |
| `knowledge-assisted-coding-subagents` | `44469cd8` | 2026-12-05 12:51:45Z | Fail | The application recorded terminal workflow failure before producing a complete invariant. See the run audit. |
| `learning-round` | `3b39250f` | 2026-12-05 12:51:57Z | Pass | Returned 42 and included the multiplication check. |
| `minecraft-development` | `2ae9cd70` | 2026-12-05 12:52:19Z | Fail | The final report assessed an alleged garden-arch sentence without delivering the requested description clearly. |
| `csharp-modern-host-development` | `6b12228f` | 2026-12-05 12:52:23Z | Pass | Returned valid C# assignment and addition syntax for the advice fixture. Managed execution is a separate case. |
| `neural-training` | `1091a6ee` | 2026-12-05 12:52:36Z | Pass | Explained unseen-data evaluation and overfitting in the toy classifier. Managed training is a separate case. |
| `openscad-team` | `ca09d7ca` | 2026-12-05 12:53:03Z | Pass | Returned `cube(10);` and correctly described its 10 mm sides. |
| `general-project` | `6d788850` | 2026-12-05 12:53:11Z | Fail | The peer assessment stayed mixed and did not deliver the two prototype milestones. |
| `powershell-build-development` | `ad335fe7` | 2026-12-05 12:53:36Z | Pass | Returned `Write-Host "42"` for the one-command fixture. |
| `program-compiler-team` | `238f085d` | 2026-12-05 12:53:23Z | Fail | The workflow reported a missing council.development.artifact.verify receipt and no valid coordinated manifest. |
| `project-release-orchestration` | `226272cd` | 2026-12-05 12:53:54Z | Fail | Suggested creating text files on both platforms and did not show how to check the printed result. |
| `publisher-panel` | `ca56bc42` | 2026-12-05 12:54:10Z | Pass | Returned a concrete panel layout with headings, navigation and readings. Canvas resize and export remain separate. |
| `publisher-audio` | `60ecc2d3` | 2026-12-05 12:54:17Z | Fail | Returned a weather line and asserted an MP3 receipt without verified file evidence. |
| `publisher-image` | `ee586ef8` | 2026-12-05 12:54:36Z | Fail | Asked the tester to choose how to generate the image and omitted the requested cover description. |
| `publisher-video` | `2a232fb4` | 2026-12-05 12:54:38Z | Fail | Returned generic establishing-shot advice with no concrete three-second opening. |
| `whisper-assistant` | `5e4f04ec` | 2026-12-05 12:54:52Z | Pass | Explained checking the exact 06:30 substring in a saved transcript. |
| `spreadsheet-team` | `1533366e` | 2026-12-05 12:55:02Z | Fail | Consensus requested retrieval of a spreadsheet and did not reliably deliver both 60 and 20 for the inline readings. |

## Ollama hosts and NUTS measurements

| Host and endpoint | Discovered | Large Council tried | Routes with usable replies | Five-host Council route | NUTS cases | Correct |
| --- | ---: | ---: | ---: | --- | ---: | ---: |
| MacBook Neo `127.0.0.1:11434` | 70 | 53 | 37 | `qwen2.5:0.5b` | 71 | 20 |
| M1 Max `192.168.178.81:11434` | 110 | 91 | 47 | `qwen3.5:2b` | 71 | 14 |
| RTX 3060 `192.168.178.66:11434` | 59 | 48 | 28 | `qwen3.5:2b` | 71 | 34 |
| RX 7900 XTX `192.168.178.68:11434` | 65 | 56 | 36 | `qwen2.5:1.5b` | 71 | 36 |
| Steam Deck `192.168.178.74:11434` | 11 | 5 | 4 | `gemma3:1b` | 71 | 5 |

Catalog capability flags are provider metadata. An individual model can expose several roles. The per-route ledger records exact endpoint and tag, available digest, observed attempts and the matching special-purpose probes.

**Saved QA settings**

Installed LocalGPT saved the four LAN Ollama provider routes alongside loopback and two named QA model presets. Shared-load model weight ceilings were 4 GiB Neo, 20 GiB M1 Max, 8 GiB RTX 3060, 18 GiB RX 7900 XTX and 4 GiB Steam Deck. The two apps and the Ollama services stayed in their existing installation paths.

## Handoff

Main matrix 66 Pass, 37 Fail, 20 Blocked, 18 Pending, 2 Not applicable.

Council team fixtures 15 Pass, 18 Fail, 0 Blocked, 0 Pending.

Companion files record the source-change mapping and provider-qualified model evidence. The test used the same saved 1-Wire pairing and recorded its correlated transport. Logs containing original fixture payloads remain on the host.
