# LocalGPT installed validation · 20261205-r3 · MacBook Neo

Recorded 2026-12-05 11:59:10 CET. This is a partial acceptance checkpoint. Rows count cases and separately tested modes.

QA branch `codex/qa/20261205-r3/macbook-neo`. This repository source base `7c844c5d96560207b2ff0d074ac121bd0820cbeb`.

Companion report on the same QA branch. [Companion report](</private/tmp/qa-20261205-r3-Neo PublisherStudio/maintenance/validation/VALIDATION-20261205-r3-macbook-neo.md>).

## Observed environment

- MacBook Neo Mac17,5, Apple A18 Pro, 6 CPU cores, 5 GPU cores, Metal supported, 8 GiB unified memory. macOS 27.2.1 (26B131), native osx-arm64. Edge 158.0.4370.45.
- Free space at start was about 333 GiB on the repository volume and 34 GiB on the system volume.
- Installed LocalGPT 8.2.9 at `http://127.0.0.1:49466`, PID 3086. Installed PublisherStudio 5.2.2 at `http://127.0.0.1:58071`, PID 3213. `lsof` mapped each process to its installed `/Applications` bundle. Ready timestamps were 10:56:02 and 10:56:16 CET.
- Ollama PID 1629 was listening on 11434. Source SDK was .NET 10.0.404 / MSBuild 18.9.15. PowerShell 7.6.5, arm64 Node 24.20.0, npm 12.0.2 and CPython 3.14.7 were present on the host. QA checkouts were created at paths containing spaces.

## Case results

| Case and mode | Status | Observation and remaining verification |
| --- | --- | --- |
| A01 LocalGPT installed host | Pass | Owner opened the installed icon. Edge loaded loopback 49466. Launcher and listener confirm PID 3086, backed by the installed app bundle. |
| A01 LocalGPT file serving and refresh | Pass | The installed Help served its HTML index and a second User guide page. A different smoke case ran, and a scratch project persisted across refresh. |
| A01 LocalGPT scratch artifact | Fail | Chat accepted a scratch attachment but did not yield a verified file download. Test Lab Datapack ZIP requested one exact approval c57ae798. After approval, retry returned HTTP 400 Fresh, specific human confirmation is required. No ZIP receipt. |
| A01 PublisherStudio installed host and file round trip | Pass | Owner opened the installed icon. Edge loaded loopback 58071; launch log and listener confirm PID 3213. Saved native publication, opened it from Downloads and saw the PNG on page 1 of 4. After the Help check and browser refresh, reopened the native file again and verified the image and four-page count. |
| A01 console, themes and reboot | Pending | Instrumented launcher fixtures check console handoff. Installed console, both themes, and first launch after an owner-approved reboot still need observation. |
| A02 installed reuse | Pending | Attempt to open the installed icons through Finder stopped when the computer-use continuation expired. The same listener PIDs survived regular feature navigation and browser refresh. Same-icon event remains unverified. |
| A03 installed Quit/relaunch | Pending | Needs an owner-approved quit window, release of listener, cleared endpoint, relaunch and workflow checks. |
| A04 macOS launcher PowerShell fixtures | Pass | Both repositories: `pwsh -NoLogo -NoProfile -File tests/Test-MacLauncher.ps1` exited 0 on arm64. Visible console, browser handoff, lifetime, reuse and graceful quit fixture checks passed. |
| A04 PublisherStudio native notarization fixture | Pass | `pwsh -NoLogo -NoProfile -File tests/Test-MacReleaseNotarization.ps1` exited 0. Simulated recovery and serial notarization accepted the arm64 package and image. No external notarization ran. |
| A04 LocalGPT macOS disk-image verification fixture | Pass | `pwsh -NoLogo -NoProfile -File tests/Test-MacReleaseNotarization.ps1` exited 0. Simulated transient DMG verification, retry, and notarization transactions passed. No live notarization in this fixture. |
| A04 Windows and Intel runtime | Not applicable | This machine is Apple silicon, osx-arm64. Windows and Intel runtime require their own native systems. |
| B01 LocalGPT clean restore | Blocked | Fresh and cache retry stalled at project discovery; compile-only restore logged NU1301 for api.nuget.org. The escalated NuGet retry was declined. Rerun cold and warm restore when the configured feed is available. |
| B01 PublisherStudio clean restore | Blocked | Cold isolated restore failed at NuGet DNS with NU1301. Normal cache restore succeeded with `--ignore-failed-sources -p:NuGetAudit=false`. Cold and warm acceptance still needs a reachable feed. |
| B02 LocalGPT Debug/Release | Blocked | The installed app remained usable. Source compile-only failed at NuGet restore before C# compilation. Run Debug and Release after restoring the isolated checkout. |
| B02 PublisherStudio Debug | Blocked | `dotnet build src/PublisherStudio.Web/PublisherStudio.Web.csproj --no-restore -c Debug` ran repository gates then failed at Prepare-DevExpressAssets with MSB3073. `npm ci` reported ENOTFOUND for registry.npmjs.org while resolving jquery 3.7.1. |
| B02 PublisherStudio Release | Blocked | `dotnet build src/PublisherStudio.Web/PublisherStudio.Web.csproj --no-restore -c Release` entered the repository gates and failed in the same npm asset step with ENOTFOUND for registry.npmjs.org. |
| B02 Windows solution wrappers | Not applicable | Run on a supported Windows test host. |
| B03 LocalGPT release compile-only | Blocked | `pwsh -NoLogo -NoProfile -File Build-Release.ps1 -CompileOnly` exited 1 when dotnet restore hit NU1301. See artifacts/validation/release-compile.log. |
| B03 native release and development scripts | Pending | Complete Debug/Release build scripts and native package build after source restore and browser assets succeed. Live Apple signing and upload need an authorized release session. |
| B04 clean WhatIf, both repos | Pass | `pwsh -NoLogo -NoProfile -File Clean-Build.ps1 -WhatIf` completed in both disposable checkouts. LocalGPT reported 0 targets; PublisherStudio reported 1 generated obj target. |
| B04 real cleanup and repeat, both repos | Pass | Ran the cleanup twice in each disposable checkout. All four exits were 0; tracked source diff was empty. |
| B04 rebuild and lock recovery | Pending | Rebuild after feed access is restored. Lock-contention and interruption/recovery fixtures remain open. |
| B05 live baseline, both apps | Pass | Installed bundle versions 8.2.9 and 5.2.2, arm64 Mach-O web hosts owned launcher-announced origins. Edge showed both app tabs with their icons and the PublisherStudio ribbon and canvas. |
| B05 live update/repair and restart | Pending | Observe installed update, repair and graceful restart in an approved test session. |
| B06 installed documentation files | Pass | Both installed Help menus loaded their DocFX HTML. `pdfinfo` read 5,124 LocalGPT and 2,813 PublisherStudio PDF pages. Visually inspected both Poppler-rendered covers. The product/version headings were readable; a few decorative LocalGPT cover glyphs rendered as squares. |
| B06 native documentation builds and Mermaid gates | Blocked | Both `Assert-MermaidLayout.ps1` gates ran against installed HTML and reported no result from Chromium. Installed metadata shows 32 GiB and 75-page chunks, so it is evidence of the original build. Fresh Neo HTML/PDF and negative fixtures remain open. |
| B06 PDF batch policy, both repos | Pass | Executed each source policy at 18 RAM values, exact and intermediate thresholds. Both returned 8 pages at 8 GiB, 75 on Mac/Linux at 32 GiB, and Windows native policy values 32 at 16 GiB and 100 at 49 GiB. Dry policy only. |
| B07 source coverage and change mapping | Pending | LocalGPT baseline v7.7.5 to 7c844c5d contains 135 non-merge commits. Full per-change case mapping, older-schema copies, interrupted builds and PublisherStudio baseline review remain open. |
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
| L05 Chat | Pending | Attached a scratch text file and submitted through loopback llama3.1:8b-instruct-q3_K_M. Logs show dispatch attempt and a 16K context configuration; final response, content and stop/retry remain open. |
| L06 shipped Council teams and five hosts | Fail | One of 33 advertised teams attempted. Default Setup Council rejected its automatically selected embedding route. Remaining teams, five-host selection and receipts, model persistence and Council/NUTS rejoin remain open. |
| L07 context and synthesis | Pending | Explicit 4K/larger A/B and long-context proof remain open. No context-quality claim from the Chat dispatch warning. |
| L08 NUTS and all model routes | Pending | No complete per-host inventory by route, model, revision and specialist role. No held-out retest or stored NUTS results measured. |
| L09 LoRA readiness and training | Blocked | Installed Check training readiness returned ModuleNotFoundError for torch and backend none. A managed candidate, training receipt, adapter and before/after measurements remain open. |
| L10 specialist translation, OCR/vision and tools | Pending | No measured specialist response, guard/decision call, embedding, OCR or vision task receipt. |
| L11 Chat/Council development | Blocked | Direct installed operator jobs passed, but Setup Council failed at model selection and sandbox integrity failures stop guest execution. Separate Chat/Council C# and Python run with approvals and workspace checks remains open. |
| L12 Projects / Test Lab smoke | Pass | Created QA 20261205-r3 MacBook Neo with its disposable .NET project location. Project persisted after refresh. Test Lab Health returned HTTP 200. |
| L12 menu walk, themes and DevExpress actions | Pending | Navigation exposed Projects, Project Maintenance, DX Functions, 1-Wire Security, Test Lab and Help. Remaining per-menu actions, phone, themes and storage recovery remain open. |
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
| P06 sizing and AI Chat variants | Pending | Numeric height field showed 0 again after input attempt. Full drag, numeric sizing, long-message and composer checks at desktop/mobile in canvas, preview and exports still need evidence. |
| P07 linked ribbon AI Chat | Fail | Loaded the ribbon-created AI Chat and sent a 42 fixture. Matching WorkResult 45f5f459-27c8-4f2b-a8d9-e2b0276405c5 reported missing CouncilParticipants. The component showed the error. Alternate provider and long Markdown remain open. |
| P08 animation, data and component audit | Pending | Ribbon entries for barcode, animation and data were visible. Per-component actions, DevExpress AI coverage and exported interactions remain open. |
| P09 native and three export downloads | Pass | PublisherStudio launcher log confirms native JSON, interactive HTML, single-file site HTML, and structured ZIP. Structured ZIP reported 83 assets. Native JSON reopened. |
| P09 standalone interactive HTML | Pass | Opened local file in Edge, saw page 1 and PNG, then advanced to page 3 with Next/Right Arrow. Page 3 showed 12/18/30, 60/20 and Chat preview. With Next focused on page 3, Right Arrow advanced to 4 of 4. |
| P09 standalone video playback | Fail | Page 4 showed the exported video controls and 0.25 s trim position, but Edge reported the media could not be played. Recheck source playback and compare the preserved embedded WebM with the file and structured-site variant. |
| P09 complete matrix and other formats | Pending | The scratch fixture used default page labels and title; remaining controls, audio/captions/animation, complete offline matrix, structured ZIP playback, AI, responsive layout and other formats are open. Direct filesystem hashing in Downloads was denied by macOS. |
| W01 linked German translation | Fail | After the owner renewed MFA trust, Story Editor selected English (United States) and Deutsch (Deutschland), and dispatched the multiline fixture with {name}, 06:30 and café. Matching Invoke/WorkResult e152c7a4-6f7b-4a37-9c9f-27c87e459e83. Exact one-use approval e3cff89b-9cb3-4978-8239-ec27c67cae92 was consumed. Editor returned No TranslateGemma model is available. Translated text, formatting and round trip remain open. |
| W02 linked spreadsheet Council action | Fail | PublisherStudio generated the scoped spreadsheet work request. Both logs match WorkAccepted / WorkResult 920b0767-38e9-4aaf-a130-0295b535b7b3. Result lacked CouncilParticipants and the delivery tracker confirmed no content was inserted. |
| W02 linked Picture Studio OCR | Blocked | Live directory advertises localgpt.vision.ocr. The file chooser timed out while importing the synthetic sign in the alternate browser, before dispatch. Retry sign import and OCR in Edge. |
| W03 linked document and media return | Blocked | Transport is active. The installed Council could not identify participants, and the managed media lane has no working generation fixture. Resume document and media delivery when those prerequisites are available. |
| W04 reconnect before renewal | Fail | PublisherStudio accepted a LocalGPT UDP beacon, then refused reconnect before TCP and displayed a message about expired trust. The source uses that same message for either an expired validity or MFA verification window. The available evidence did not establish which condition fired. |
| W04 renewed trust and reciprocal handshake | Pass | The owner renewed trust. PublisherStudio showed Connected and linked and 1 trusted peer. Both logs match TCP HelloAck and CapabilityResponse 3f08c9df-ba62-4d5e-b2ae-8423d26c1109. Both installed hosts retained their PIDs. |
| W04 one-use approval and French denial | Pass | German fixture consumed its one-use approval. French fixture opened its own exact approval, and declining it returned the tester note in PublisherStudio. Both logs match the denial Error ece7fab0-33e1-49bb-8b0f-f16638f17dfa. |
| W04 disposable restart, replay, cancel and retry | Pending | Remaining W04 scenarios need their own scratch operations and, for restart, the approved session. |
| W05 live capability directory | Pass | After renewal, the negotiated surface displayed localgpt.text.translate and localgpt.vision.ocr. Both logs matched the capability directory response. Actual translation, spreadsheet and ribbon Chat request results are tracked under W01, W02 and P07. |
| W05 remaining capability execution and audit | Pending | Complete the inventoried routes by capability, including remote and plugin services, with individual execution and result evidence. |
| All five endpoints, installed Ollama Test Connection | Fail | Neo loopback 127.0.0.1:11434 timed out with the listener present. Four LAN probes all returned No route to host: M1 Max .81, RTX 3060 .66, RX 7900 XTX reference .68, Steam Deck .74. Address ownership on .68 remains unconfirmed. Restored the unsaved URI draft to loopback. No provider settings were saved. |
| Five-host preset, model and specialist role coverage | Blocked | None of the five endpoints supplied a usable inventory at the follow-up probes. Initial UI inventory showed 70 entries without per-host proof. One distinct Neo chat route was dispatched in logs. No route produced a confirmed task response. Save/reload a five-host preset and probe matching model roles once connectivity is restored. |

## Handoff

32 Pass / 15 Fail / 21 Blocked / 25 Pending / 2 Not applicable.

Both installed origins and the Ollama listener still appeared in `lsof` on the last check. Unresolved rows remain open on the stated installed version or source base. The tested publication and exports are local scratch downloads. Full logs, fixture sources and binary downloads are outside Git.
