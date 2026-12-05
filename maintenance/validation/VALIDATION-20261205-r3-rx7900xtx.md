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
| A02 · Installed icon reentry | Pending | Original port was healthy. Reopening the exact installed launcher and comparing pre/post PIDs was not observed. |
| A03 · Quit/relaunch | Blocked | No approved window for stopping either installed app. Rerun persistence, ownership, file serving and transport after a user-run Quit/relaunch. |
| A04 · Source launcher checks | Pass | Assert-PowerShellCompatibility.ps1 passed its source parser and packaging fixtures in native pwsh. |
| A04 · Native Mac DMG | Not applicable | macOS preflight fixtures ran on Windows. The actual disk-image gate needs macOS. |
| S01 · Discovery | Pass | Install/Toolchains and host inventory captured. Build CLI SDK 10.0.404, PowerShell 7.6.9, Node 24.18.0, npm 12.2.2, Python 3.14.6. The app listed Python 3.13.14 and 3.14.6 and PowerShell 7.7.0 in inventory. |
| S01 · App execution receipts | Pending | Toolchains discovery lacks executable path, architecture and successful app job receipts for each runtime. |
| S02 · Managed Python project | Pending | Python.NET initialized in Install. No app project stdout codex-python-ok 42 or relaunch receipt. |
| S02 · Node/npm project | Pending | No installed-app npm run receipt for codex-node-ok 42. |
| S02 · .NET/C# project | Pending | Host source builds passed where listed. No installed-app restore/build/run receipt for codex-dotnet-ok 42. |
| S02a · Missing dependency acquisition | Blocked | Use an approved scratch profile or test target to acquire a missing dependency without changing the active toolchain. |
| S03 · ASCII terminal | Pass | Embedded Auto pwsh.exe console returned :help and :council status. |
| S03 · Session Python, Session JavaScript, Hyperlight | Pending | Assert-SessionSandboxIsolation.ps1 passed the source contract. Installed Python output, JavaScript output and Hyperlight guest execution each need a receipt. |
| S04 · WASM | Pending | No reviewed app-built module or installed answer() = 42 execution receipt. |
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
| B06 · Manual glyph, longest-label and platform checks | Pending | Individual rendered PDF labels and native macOS/Linux measurements still need separate evidence. |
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
| L05 · Direct Local Chat and recovery | Pending | Needs direct route streaming, stop/retry, attachments, history, multi-turn state, provider failure and phone/desktop drawer checks. |
| L06 · Teams and single-host trial | Pass | Inventoried 50 teams. Setup Council b9317531 finished 3 rounds of 3 lanes around 11:01–11:04 CET. qwen3.5:4b used the localhost Ollama route, with observed participant durations 5–24.8 s. |
| L06 · All teams and active rejoin | Pending | The other 49 teams, editable scenario persistence and refresh during an active run need evidence. |
| L06 · Five-host/all-eligible runs | Blocked | Neo unreachable. Validate the fifth route, reserve the agreed staggered host lanes and verify a contribution per configured host. |
| L07 · Context, scheduler and quality | Pending | Fixed 4K/larger-route comparisons and long-context evidence not recorded. |
| L08 · NUTS and per-role benchmarks | Pending | Per-route inventory accompanies this report. Actual NUTS role fixtures, save/reload, rejoin and numeric scoring still need receipts. |
| L09 · LoRA | Pending | No scratch adapter, training receipt or identical held-out before/after scores. |
| L10 · Specialists and translation | Pending | Verified model tags on responding providers. No measured multi-provider translation, OCR, embedding, vision, function, guard or decision dispatch. |
| L11 · Benign app execution and approval | Pending | App approval UI displayed an approved diagnostic request. C#/Python workspace execution, receipts/download and session execution still need verification. |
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
| RX 7900 XTX localhost (LAN alias ending .68) | 0.33.3 | 65 | qwen3.5:4b Setup Council, 3 rounds × 3 lanes. |
| RTX 3060 (ending .66) | 0.40.21 | 59 | Inventory. |
| M1 Max (ending .81) | 0.40.19 | 110 | Inventory including a TranslateGemma specialist. |
| Steam Deck (ending .74) | 0.40.16 | 11 | Inventory. |
| MacBook Neo (ending .77) | Unreachable | Unknown | Read-only version attempts timed out. |

See [Ollama per-route inventory](VALIDATION-20261205-r3-rx7900xtx-ollama-inventory.md) for all 245 responding-route rows, digest and available family and quantization. One route received actual Council work. Chat/coding/translation/function/decision/guard/vision/OCR/embedding/media role quality, full preset persistence, cross-host inference, contention, NUTS and LoRA remain open.

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| Five-host · Inventory | Blocked | Four live identities and 245 tags. The Neo route needs restored reachability and a successful app refresh. |
| Five-host · Preset and participation | Blocked | Save, reload and verify per-host route settings and actual contributions when all five hosts are reachable. |
| Five-host · Role scores and contention | Pending | One localhost Council run. Single-route baselines, cross-host specialist runs and coordinated load/quality fixtures need measurements. |

## Additional build modes and final installed process check

| Case and mode | Status | Expected and observed |
| --- | --- | --- |
| B02 · Wrapper solution Debug | Pass | dotnet build src/LocalGPTWebviewWrapper.sln -c Debug exited 0 in 687.9 s with four nullable warnings and zero errors. |
| B02 · Wrapper solution Release | Pending | The build reached the HTML access/link and responsive-layout gates and reused the validated PDF. Capture the final MSBuild status. |
| B03 · Development and release wrappers | Pending | Build-LocalDevelopment.ps1 in each configuration, release compile-only, native installer packaging and other wrapper entry points need separate receipts. |
| B04 · Cleanup preview | Pass | Clean-Build.ps1 -WhatIf would remove 1,965 items and skipped an overlapping protected documentation root. Preview ran in the isolated QA checkout. |
| B04 · Applied, repeated and recovery cleanup | Pending | Wait for the solution build to release the checkout. Then record applied/idempotent cleanup and rebuilt output with the protected release marker and feeds still present. |

At 11:35 CET both apps returned HTTP 200 on their original loopback ports. LocalGPT still owned port 5000 as PID 6608. PublisherStudio still owned port 58071 as PID 3656. Ollama still served version 0.33.3 on port 11434 as PID 21612.
