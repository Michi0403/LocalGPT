# LocalGPT acceptance on RTX 3060, 20261205-r3

Installed LocalGPT 8.2.9+1006d72586ab30bc049969cab6a2999b085d7256, port 5000, PID 19936. Windows x64 build 26300, RTX 3060 with 12 GiB VRAM and 15.79 GiB system memory. Installed evidence is from the in-app browser and read-only loopback checks. Source evidence is from the isolated `codex/qa/20261205-r3/rtx3060` checkout. See the [companion PublisherStudio report](../../../PublisherStudio/maintenance/validation/VALIDATION-20261205-r3-rtx3060.md).

3 Pass · 1 Fail · 11 Blocked · 0 Not applicable · 30 Pending. Counts include submodes and checks shared by both reports.

| Case or mode | Result | Observation and remaining verification |
| --- | --- | --- |
| A01 | Blocked | Both original listeners returned HTTP 200 again at the end of the installed smoke. Reboot and cold first-launch require the owner’s session. LocalGPT artifact download/reopen at both boundaries is open. PublisherStudio reopened the scratch publication. |
| A02 | Pending | Observed the original installed process and endpoint. Duplicate launcher activation and single-instance focus were not exercised. |
| A03 | Blocked | Normal Quit and relaunch require the owner’s session. |
| A04 | Pending | pwsh passed installer workflow and runtime ownership gates. PowerShell 5.1 shell sandbox denied direct execution. Native launcher smoke remains open. |
| S01 | Pass | Installed initial setup and runtime inventory opened. Read-only initial setup status, toolchain inventory, and DevExpress AI tool discovery returned actual receipts. App detected Chocolatey Python 3.14.6 with managed Python disabled. |
| S02 Python | Pending | Installed runtime discovery succeeded. No app-run output receipt for the Python 42 fixture. |
| S02 npm | Pending | Shell Node 26.13.1 and npm 12.0.1 detected. No app-run npm 42 fixture. |
| S02 .NET/C# | Pending | Shell .NET 10.0.404 and MSBuild 18.9.15.53019 detected. No app-run C# 42 fixture. |
| S02a | Blocked | Controlled acquisition of a missing runtime requires a disposable install/profile. |
| S03 terminal | Pending | Console and session help opened. No disposable session execution receipt. |
| S03 Python sandbox | Pending | No completed installed sandbox fixture. |
| S03 JavaScript sandbox | Pending | No completed installed sandbox fixture. |
| S03 Hyperlight | Pending | No completed installed sandbox fixture. |
| S04 WASM build | Pending | No completed installed WASM build fixture. |
| S04 WASM execution | Pending | No completed installed WASM execution receipt. |
| S05 Learnbase | Pending | Public Git inspection and review form opened. No preview/import receipt. |
| S06 | Pending | Live setup poll was answered with Skip all setup changes. The card cleared and the run continued. Saved decision, final result, retry, and rejoin remain unverified. |
| L01 | Pending | Install/discovery opened. Four distinct Ollama hosts responded, one timed out. Provider edits and LM Studio need a controlled profile. |
| L02 | Blocked | Neo .77 timed out. External-drive path, missing-drive behavior and model changes require the Neo and a disposable profile. |
| L03 | Pending | Installed app identified external Python 3.14.6 and reported managed Python disabled. Accelerator, install, repair and interruption checks remain open. |
| L04 | Pending | Read-only toolchain inventory returned. Role-specific model behavior remains open. |
| L05 | Fail | Ordinary installed Chat streamed thinking and showed No final answer was emitted in the spot check. Attachments, stop/retry, and history cases remain open. |
| L06 | Pending | 33 shipped Council teams were visible. A real setup run used loopback qwen3.5:2b. Five-host, all-team, and final/rejoin receipts remain open. |
| L07 | Pending | Fixed 4K and larger-context probes were not completed. |
| L08 | Pending | 245 model-host tags on four responding hosts. One direct Ollama chat-role probe per reachable host passed. Full model, specialist role and NUTS coverage remain open. |
| L09 | Pending | No LoRA training or held-out before/after dataset executed. |
| L10 | Pending | Repository SQLite-backed translation placeholder gate passed. No installed specialist dispatch and correlated role result. |
| L11 | Pending | No installed C#/Python workspace execution, approval or artifact receipt. |
| L12 | Pending | Projects, Project Maintenance, SQLite, Remote Control, DX Functions, 1-Wire Security, Minecraft builder, Test Lab, Install and Help opened. Other menu entries and fixture saves remain open. |
| LM01 | Pending | Image generation, OCR and editing fixtures remain open. |
| LM02 | Pending | Video generation and understanding fixtures remain open. |
| LM03 | Pending | Speech and audio fixtures remain open. |
| LM04 | Blocked | No saved mutual 1-Wire trust or authenticated media delivery. |
| B01 | Pass | Cold and warm native restores passed in 59 s and 2 s in an independent QA package cache. Windows x64, .NET SDK 10.0.404, MSBuild 18.9.15.53019, PowerShell 5.1 and pwsh 7.6.9, Node 26.13.1, npm 12.0.1 and shell Python 3.15.2. |
| B02 | Pending | Debug and Release compiled for the app project and wrapper solution. The Debug app and wrapper builds also completed with fresh documentation. The full Release documentation runs remain open. |
| B03 | Pending | Mocked macOS release notarization passed in both PowerShell versions. WSL is unavailable on this host. Windows script and wrapper matrix remains open. |
| B04 | Pass | Preview and two real cleanup runs passed using a disposable fixture repository. The first run removed two generated paths and preserved tracked input and a custom release root. The second removed zero. The active build checkout received a preview only. |
| B05 | Blocked | Running installed executable and version confirmed. Owner-window first launch, update and failed-update recovery remain open. |
| B06 | Pending | Installed XML and PDF Help opened; PDF served as 154,691,416 bytes. Chunk-recovery gate and four dry tier checks passed. Fresh Debug documentation built, rendered Mermaid cases and native cross-OS baselines remain open. |
| B07 | Pending | Base delta since 7.7.5 reviewed at summary level. Full case mapping and old-schema/recovery checks remain open. |
| W01 | Blocked | Story Editor opened. No authenticated 1-Wire link for translation. |
| W02 | Blocked | No authenticated link for OCR, spreadsheet assistance, or a joined Council. |
| W03 | Blocked | No authenticated link for document or media delivery and read-back. |
| W04 | Blocked | PublisherStudio offered Reconnect. Cancel returned to the editor. LocalGPT showed 0 saved peers. Live authenticated transport and a correlated result were not observed. |
| W05 | Blocked | LocalGPT DX and 1-Wire Diagnostics opened. No authenticated cross-app capability round trip. |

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
