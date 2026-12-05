# LocalGPT acceptance on RTX 3060, 20261205-r3

Installed LocalGPT 8.2.9+1006d72586ab30bc049969cab6a2999b085d7256, port 5000, PID 19936. Windows x64 build 26300, RTX 3060 with 12 GiB VRAM and 15.79 GiB system memory. Installed evidence is from the in-app browser and read-only loopback checks. Source evidence is from the isolated `codex/qa/20261205-r3/rtx3060` checkout. See the [companion PublisherStudio report](../../../PublisherStudio/maintenance/validation/VALIDATION-20261205-r3-rtx3060.md).

7 Pass · 7 Fail · 8 Blocked · 0 Not applicable · 23 Pending. Counts include submodes and checks shared by both reports.

| Case or mode | Result | Observation and remaining verification |
| --- | --- | --- |
| A01 | Blocked | Warm reopen passed. PublisherStudio reopened the scratch publication, and LocalGPT served the same 20-byte artifact before and after a browser refresh. The owner declined a reboot window. Cold boot remains blocked. Receipt in installed-round4-browser-receipts.md. |
| A02 | Pass | Each duplicate Start activation preserved exactly one original listener and HTTP 200. LocalGPT used PID 19936 on port 5000 and PublisherStudio used PID 18424 on port 58071. Both original tabs stayed responsive. LocalGPT navigated Home → Test Lab and PublisherStudio received a 1-Wire Pong. Receipts in installed-round2-native-activation.log and installed-round4-browser-receipts.md. |
| A03 | Blocked | The owner declined the Quit/reboot window and reported that closing had worked on Windows. The running profile was kept available for the integration checks. |
| A04 | Pending | Windows PowerShell 5.1 and modern pwsh passed the source compatibility gates for both checkouts. PublisherStudio also passed its installer workflow and runtime ownership gates in both hosts. Installed update or repair and native macOS launcher verification remain open. |
| S01 | Pass | Installed initial setup and runtime inventory opened. Read-only initial setup status, toolchain inventory, and DevExpress AI tool discovery returned actual receipts. App detected Chocolatey Python 3.14.6 with managed Python disabled. |
| S02 Python | Blocked | The installed app detects external Python 3.14.6 and reports its managed environment needs setup. The requested managed run and relaunch repeat have no receipt. |
| S02 npm | Pass | Installed Install → Toolchains executed the scratch npm profile. Exit 0, codex-node-ok 42, and an independently reopened output file. Receipt: installed-round2-toolchains.log. |
| S02 .NET/C# | Pass | Installed Install → Toolchains executed restore, build, and run in the scratch C# project. All exited 0. The output reopened with codex-dotnet-ok 42. Receipt: installed-round2-toolchains.log. |
| S02a | Blocked | Controlled acquisition of a missing runtime requires a disposable install/profile. |
| S03 terminal | Pass | Installed Chat → Show ASCII terminal → operator opened. Auto selected pwsh.exe. Job 512b4e4c executed a harmless arithmetic command, displayed codex-ascii-ok 42, exited 0 and returned to zero active jobs. Receipt in installed-round4-browser-receipts.md. |
| S03 Python sandbox | Fail | Session sandbox Run inside sandbox returned a failed receipt: the Python Hyperlight guest image was not provisioned. The arithmetic and isolated-path success checks cannot run on this installation. |
| S03 JavaScript sandbox | Fail | Session sandbox returned a failed receipt for Node.js 22: the Hyperlight node guest image was not provisioned. QuickJS is also listed as unprovisioned. |
| S03 Hyperlight | Fail | C# entered the real session sandbox and returned a failed receipt: no dotnet-jit Hyperlight guest. Install readiness listed all supported guest images as unprovisioned. Receipt: installed-round2-discovery.log. |
| S04 WASM build | Fail | Installed browser workbench opened. It reported the reviewed Wasmer/Clang bundle absent and disabled compilation. The reviewed fixture could not compile on this version as installed. |
| S04 WASM execution | Blocked | Installed workbench lacks the reviewed browser toolchain, and the optional Hyperlight Node.js transfer target is also unprovisioned. Receipt: installed-round2-discovery.log. |
| S05 Learnbase | Pending | The installed Test Lab previewed octocat/Spoon-Knife main, returned two files, matched README.md, and imported one scoped knowledge entry after its review gate. The octocat/Hello-World master preview matched one file and left the import disabled when approval was withheld. Ref enumeration and a later Council citation remain open. Receipt: installed-round2-learnbase.log. |
| S06 | Fail | The older exact QA follow-up was answered to skip all setup changes. Saved approval was Consumed, version 1. The spooler reached Completed and the transcript opened the same run in Chat. Its final text still described the consumed request as pending and blocking progress. Retry deduplication remains open. Receipt in installed-round4-browser-receipts.md. |
| L01 | Pending | Install/discovery opened. Four distinct Ollama hosts responded, one timed out. Provider edits and LM Studio need a controlled profile. |
| L02 | Blocked | Neo .77 timed out. External-drive path, missing-drive behavior and model changes require the Neo and a disposable profile. |
| L03 | Pending | Installed app identified external Python 3.14.6 and reported managed Python disabled. Accelerator, install, repair and interruption checks remain open. |
| L04 | Pending | Read-only toolchain inventory returned. Role-specific model behavior remains open. |
| L05 | Fail | The ordinary installed Chat spot check streamed thinking and returned No final answer was emitted. Chat configuration rendered at 1540 and 390 CSS pixels with no horizontal page overflow. Attachment, stop/retry and history remain open. |
| L06 | Pending | 33 shipped Council teams were visible. A real setup run used loopback qwen3.5:2b. Run 92d000d1-0594-4946-8653-ccd4fb22a7d4 reached Completed after consuming its saved follow-up, and transcript rejoin opened the same ID. Five-host, NUTS and all-team cases remain open. |
| L07 | Pending | Fixed 4K and larger-context probes were not completed. |
| L08 | Pending | 245 model-host tags on four responding hosts. One direct Ollama chat-role probe per reachable host passed. Full model, specialist role and NUTS coverage remain open. |
| L09 | Pending | No LoRA training or held-out before/after dataset executed. |
| L10 | Pending | Repository SQLite-backed translation placeholder gate passed. No installed specialist dispatch and correlated role result. |
| L11 | Pending | The installed DX Function Workbench queued exact deferred approval for the scratch npm profile. Denial left its file timestamp unchanged. A separate exact one-use approval ran the fixture, updated its file, and produced the expected 42 marker. Reopened inbox showed Consumed and Declined decisions with the two Codex testing notes. Chat/Council C# and Python workspace execution, isolation and cancel/retry remain open. Receipts: installed-round2-approval-decisions.log and installed-round2-approvals-reopen.log. |
| L12 | Pending | Projects, Project Maintenance, SQLite, Remote Control, DX Functions, 1-Wire Security, Minecraft builder, Test Lab, Install and Help opened. Other menu entries and fixture saves remain open. |
| LM01 | Pending | Image generation, OCR and editing fixtures remain open. |
| LM02 | Pending | Video generation and understanding fixtures remain open. |
| LM03 | Pending | Speech and audio fixtures remain open. |
| LM04 | Pending | Authenticated 1-Wire is available after reciprocal pairing. Generated-media delivery and result reopen remain open. |
| B01 | Pass | Cold and warm native restores passed in 59 s and 2 s in an independent QA package cache. Windows x64, .NET SDK 10.0.404, MSBuild 18.9.15.53019, PowerShell 5.1 and pwsh 7.6.9, Node 26.13.1, npm 12.0.1 and shell Python 3.15.2. |
| B02 | Pass | The app project and Windows wrapper solution both exited 0 in Debug and Release with documentation gates active. The Release wrapper took 1644 seconds. Receipts in LocalGPT-native-build.log and LocalGPT-native-release-wrapper-round2.log. |
| B03 | Pending | Under the approved Windows shell, PowerShell 5.1 Debug development exited 0 in 1735 seconds and verified the 5,124-page DocFX PDF. Build-Release.cmd CompileOnly win-x64 with WSL off previously exited 0 in 212 seconds. Windows Release development, its .cmd wrapper, and native production did not yet have final receipts at this checkpoint. Mocked macOS notarization passed in both PowerShell versions. WSL is unavailable. See LocalGPT-native-scripts-approved-round4.log and LocalGPT-native-scripts-round3.log. |
| B04 | Pending | Disposable cleanup preview and two real passes removed two generated paths and then zero, preserving tracked input and the custom release root. While a scratch process held the real checkout lock, Clean-Build failed with the expected contention. After stopping that scratch holder, the cleanup succeeded and preserved both the protected obj fixture and tracked docs. Interruption inside cleanup and post-clean rebuild remain open. Receipt in cleanup-lock-recovery-round3.log. |
| B05 | Blocked | Running installed executable and version confirmed. Owner-window first launch, update and failed-update recovery remain open. |
| B06 | Pending | Installed XML Help and the 5,124-page landscape A4 PDF opened. Rendered sampled API-index page 3 and checked the three columns visually. Chunk recovery and four dry tier checks passed. Fresh app Debug and Release and Debug wrapper builds ran the real Mermaid gate, passing 12 desktop and narrow layouts each. PDF diagram edge cases and cross-OS observations remain open. |
| B07 | Pending | Reviewed the 143-commit installed source range from 7.7.5 de206f85 to 1006d725. Mapped launcher lifetime abe1b97d to A02, Quit 8ac2f306 to A03, macOS disk images 1006d725 to B05, setup choice and reviewer 0f916612 and e285f092 to S06, and Council approval UI 90fd9951 to L11. Full per-change traceability and older-schema recovery remain open. |
| W01 | Fail | German returned with the number and placeholder intact, but mistranslated observatory and jacket, doubly escaped characters and added headings and an assumptions table. A separately approved French request reached the LocalGPT Council. It selected spreadsheet-team despite General Council being selected in the editor. It consumed the owner's authorized text-only guidance, and PublisherStudio recorded a 599.9-second timeout. Neither result was inserted. Receipt in installed-round4-browser-receipts.md. |
| W02 | Pending | PublisherStudio Picture Studio OCR returned both lines and all three readings from the synthetic sign via deepseek-ocr:3b after LocalGPT consumed the exact one-use approval bbe5ed41. The result added a Markdown heading marker. Workbook assistance and an owning-editor short Council result remain open. See installed-round4-browser-receipts.md. |
| W03 | Pending | Authenticated link restored during the retest. Document and media delivery, deduplication and read-back remain open. |
| W04 | Blocked | PublisherStudio initially reported one trusted peer saved and disconnected transport. Connect transitioned to Connected and linked. The required restart-during-request and reject/deny/replay checks require a user-approved restart and disposable environment. |
| W05 | Pending | PublisherStudio Organic Plugins → Test 1-Wire round trip succeeded over 1-Wire 2.1 and reported 256 negotiated LocalGPT capabilities. LocalGPT Security displayed one reciprocal peer. Full per-capability tests and corresponding LocalGPT packet receipts remain open. Receipt: installed-round2-wire.log. |

## Installed approval retest

The four December 2 approvals for Council revisit, PublisherStudio text proposal, PublisherStudio spreadsheet inspection, and public web search were reviewed again. Their fingerprints and visible summaries did not identify an exact acceptance fixture, so they stayed open. The older Council feedback request was traced to the exact S06 setup run. Its skip-only answer was saved with a Codex testing note and the reopened inbox showed a Consumed version 1 decision. The legacy saved guidance editor did not display the note on read-back. The Council subsequently completed. A newer screen capture request was also left open because it could not be tied to the synthetic text fixture. Earlier saved decisions included both consumed and declined actions. The historical sample showed nine saved Codex testing notes, including both L11 decisions. The later exact OCR and AI Chat decisions were also annotated.

The W01 German and French requests used separate one-use approvals annotated in the inbox. German approval fcd48b52 was consumed. French approval 86621882 left the open list after submission. The owner separately authorized sending text-only guidance to the exact French Council run. That open request disappeared after submission. The PublisherStudio request timed out. See installed-round4-browser-receipts.md.

The new L11 fixture used the installed DX Function Workbench and the exact saved Codex scratch npm profile. The two approval records were 837503ba (Declined) and 8b65446f (Consumed). Both persisted with version 1 and their Codex testing notes in a fresh browser circuit. The pre-approval and denied file timestamps were unchanged, and the approved execution regenerated the fixture output. No approval policy was edited. This tested the installed approval path independently of the still-open Chat/Council workspace execution case.

## Model coverage

| Responding host | Model tags | Direct chat probe |
| --- | ---: | --- |
| RTX 3060, loopback and .66 counted once | 59 | gemma3:1b, stopped normally, 3.597 s |
| RX 9070 XT, .68 | 65 | gemma3:1b, stopped normally, 2.794 s |
| Steam Deck, .74 | 11 | gemma3:1b, stopped normally, 2.490 s |
| M1 Max, .81 | 110 | gemma3:1b, stopped normally, 2.099 s |
| MacBook Neo, .77 | Unknown | Repeated timeout on Ollama port 11434 |

Direct tests used `POST /api/generate`, temperature 0, context 2048 and a 12-token cap. All four returned the expected single word. The installed setup Council independently used qwen3.5:2b on loopback. Setup receipts include `initial.setup.status` 05a62ccc-730b-48d9-a7a0-4a992af411f2 and `toolchain.installation.list` 8e208242-62a4-4904-8898-326dad5f2c4e. Run 04169241-ff92-4ee7-aef6-dfdd1feae164 displayed the setup choices and accepted the skip selection.

## Shared packaging defect

The installed-release source emitted PDFsharp’s license as `licenses/PDFsharp-6.2.4-MIT-LICENSE.txt/LICENSE`. PublisherStudio required `licenses/PDFsharp-6.2.4-MIT-LICENSE.txt`. The QA patch stages the original license under its expected filename before PackTool. `dotnet pack src/LocalGPT.ReleasePackaging/LocalGPT.ReleasePackaging.csproj -c Release -o <QA>/verified-packages --no-restore` succeeded. `tests/Test-ReleasePackagingPackageNotices.ps1` verified both original notices byte-for-byte and rejected a tampered fixture. PublisherStudio accepted the resulting package and successfully prepared it from adjacent LocalGPT QA source.

## Evidence

Build receipts are in the adjacent QA folder under `LocalGPT-native-build.log`. Installed Help is `LocalGPT-installed-help.pdf`. The installed process and origin were independently rechecked with `Get-NetTCPConnection` and `Invoke-WebRequest`. No app restart or new 1-Wire trust was performed. The cleanup fixture receipt is `LocalGPT-cleanup-fixture.log`. The NuGet fix is committed on the QA branch as `015f3ad8`. The separate Debug and Release compile receipts are `LocalGPT-compile-matrix.log`.
