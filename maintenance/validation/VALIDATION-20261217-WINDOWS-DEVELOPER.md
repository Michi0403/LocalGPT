# Windows developer checkout, 17 December 2026

A clean, detached checkout at `8876332e` included Mac main `9fc819cb`. This was a developer build on the RX PC with .NET SDK 10.0.404, Windows PowerShell 5.1 and the local DevExpress license. The running isolated assessment used a different binary directory. No installed application was replaced.

## Reproduction

Run `.\Build-LocalDevelopment.cmd -Configuration Debug -Platform x64` from the checkout root. The source protocol graph, application, eight Hyperlight guests, installer and documentation built. The PDF had 5,575 pages and the HTML output included 2,148 pages. The script generated the expected Pages ZIP. After 1,491 seconds the final WinUI restore stopped at NU1903. The restore graph brought in Microsoft.Extensions.Validation 10.0.15 through Components.Forms.

The same build also rewrote four tracked LF files on Windows with mixed line endings. Check `git ls-files --eol docs/docfx.json docs/index.md docs/pdf-cover.html docs/pdf/toc.yml`. The generated Pages ZIP is a separate, intentional build output. It is excluded from this change.

## Targeted verification

* Pin Microsoft.Extensions.Validation 10.0.16 in the wrapper. Repeat its restore and Debug x64 build with the same project graph and properties as the last stage of Build-LocalDevelopment.ps1. Restore and compilation passed, with zero warnings and errors. The wrapper's deps.json resolves 10.0.16. `dotnet list src/LocalGPTWebviewWrapper/LocalGPTWebviewWrapper.csproj package --include-transitive --vulnerable --no-restore` reported no affected packages. Auditing remains enabled.
* Normalize the four documentation writes to LF. Run `pwsh -NoProfile -File ./build/Assert-DocumentationSourceWrites.ps1` on both platforms. Also run with Windows PowerShell 5.1 on Windows. The fixture failed with the original writer and passed with the fix in both shells, including unchanged timestamps, actual version changes and copies of all four tracked files. The PowerShell compatibility suite also passed in both shells.

## Full Windows rerun

A second clean checkout at `63e08fb6` passed the same command end to end in 1,802 seconds, exit 0. Protocol, application, installer, documentation and WinUI all completed. The final wrapper build reported zero warnings and zero errors. The fresh wrapper dependency file resolved Microsoft.Extensions.Validation 10.0.16 and the transitive vulnerability check reported no affected packages.

The PDF check confirmed 5,575 pages from 2,148 source HTML pages. All four documentation sources retained LF in both the working tree and the index. The only tracked difference after the build was the generated Pages ZIP. These checks cover Windows developer builds. They do not establish release readiness or macOS behavior.

## Integration checks on 616fc6bc

The RX merge tree at `5328d996` matched `616fc6bc`. The Windows x64 Release test build succeeded with zero warnings and errors. The test build redirected the user root to a required disposable profile and disabled documentation, guest and compiler provisioning. All nine `--verify-benchmark` modes passed (default, scheduler, neural, planner comparison, mixed runtime, strategy drafts, transfer, portable scenario and workspace). The new scheduler fixture verified that an independent export can complete during an approval wait, and that declining the request holds its dependent report. Fixture outcomes are excluded from model results.

Run `pwsh -NoProfile -File ./build/Test-LocalGptReleaseRuntime.ps1` from the checkout. On Windows also run it with `powershell.exe`. The test uses synthetic directories and ZIPs, putting a valid package in the process working directory and a different package at the PowerShell location. With the original verifier both shells incorrectly accepted all six negative cases when given relative paths. Resolving each literal path in PowerShell before opening the file fixed both input modes. Both shells accepted the valid pair, rejected outdated Core and ASP.NET runtimes independently and rejected a different minor line. This reproduces a relative-path problem in the standalone checker. It does not show that an earlier release using absolute paths was mischecked.

## Clean Windows checkout at 5c4681d1

The documented developer build passed again from a fresh checkout with the SDK selection in `global.json` (10.0.404, latestPatch). The command returned 0 after 1,869 seconds. The final WinUI stage reported zero warnings and zero errors. The wrapper dependency file resolved Microsoft.Extensions.Validation 10.0.16 and the transitive vulnerability check reported no affected packages.

All 23 PDF sections completed, producing 5,662 pages. HTML preflight covered 2,190 files, including 2,136 API pages. The four tracked documentation sources kept LF in the index and working tree. Only the generated Pages archive changed. This check used the existing Windows tool installation and package caches.

## Windows follow-up at d6d6c8e2

The disposable profile build described above passed with zero warnings and zero errors in 137 seconds. All nine benchmark verification modes returned 0. The scheduler check covered historical Council declines, failed approvals and missing required answers. It reported the old failures without changing their receipts or replaying operations. The 456 guest receipts in the strategy test are synthetic and contribute zero RX observations.

## Benchmark command routing at 73fe0158

The RX merge at 7d7312ea differed from Mac main only in two validation reports. Both Release builds used the disposable profile override described above. The build with benchmark checks enabled took 85 seconds and the build without them took 61 seconds. Each reported zero warnings and zero errors.

Windows PowerShell 5.1 and PowerShell 7 each ran `tests/Test-BenchmarkCheckArguments.ps1 -LocalGptBin <checks-directory>`. Both passed the positive scheduler control and all 12 invalid argument cases. The nine developer suites also returned 0, including both workspace modes.

With checks disabled, `dotnet LocalGPT.dll --verify-benchmark --scheduler` returned 2, wrote the developer build instruction to stderr and produced no stdout. The scratch directory contained only the two redirected streams. No installed copy or existing user profile was used for this test.

## Standalone file planning

Eight development replies from Qwen2.5-Coder 0.5B repeated both C# example paths from the default Council instruction during Python tasks. The revised instruction asks for the requested standalone file or the actual project and source files. It retains explicit .NET target and DevExpress constraints. Only an exact match for the previous shipped text and type gets upgraded on startup. A fresh assessment is needed to tell whether model behavior changes.

On Windows, both isolated Release builds passed with zero warnings and errors. The test build took 79 seconds and the ordinary build took 100 seconds. Both PowerShell argument suites and all nine benchmark verification modes passed. The ordinary build still rejected the developer command with exit 2.

For macOS, build with `-p:LocalGptBenchmarkChecks=true` and run `dotnet LocalGPT.dll --verify-benchmark --workspace <scratch>` with a fresh scratch directory. The disposable SQLite fixture verifies the exact legacy upgrade, two custom values including a whitespace-only edit, and stable timestamps on repeat initialization. The workspace test also builds a valid .NET project and checks that an intentionally missing reference fails.

## Clean Windows checkout at b7a18be9

A fresh checkout on a local NTFS drive passed `.\Build-LocalDevelopment.cmd -Configuration Debug -Platform x64` in 1,679 seconds with SDK 10.0.404. Protocol, application, eight Hyperlight guests, browser compiler provisioning, installer, documentation and WinUI all completed. The final wrapper build reported zero warnings and zero errors. Its dependency file resolved Microsoft.Extensions.Validation 10.0.16 and the transitive vulnerability check found no affected packages.

HTML preflight covered 2,190 files, including 2,136 API pages. All 23 PDF parts rendered from scratch. Structural verification counted 5,663 pages and 174,782,101 bytes from 2,183 source HTML pages. The four tracked documentation sources kept LF in the index and working tree. Only the generated Pages ZIP changed. See the [Apple Silicon developer run](VALIDATION-20261217-MAC-INTEGRATION.md#developer-build-and-documentation) for the corresponding arm64 command and results.

The separate Release build with the disposable profile override and benchmark checks enabled took 88 seconds with zero warnings and zero errors. All nine benchmark verification modes returned 0. PowerShell 7 and Windows PowerShell 5.1 each passed the scheduler control and 12 invalid argument cases.

### Chat and browser model installation

Edge painted the satellite over the chat panels at 1,440, 390 and 320 CSS pixels. The staged website also passed in day and night modes. The storage tests passed in both shells, including cancellation, truncation and rollback. Both the standalone worker and the Install picker rejected a corrupt mirror and passed GGUF export, load, CPU generation, browser storage, reload and removal with SmolLM2 135M Instruct Q4_K_M. This checks the local model workflow. It contributes no assessment scores.

To reproduce with Node, playwright-core and Edge, use a disposable app profile on loopback. Set `$port` to its port and `$fixture` to the 105,454,144-byte GGUF whose SHA-256 is checked by the smoke script. The staged site uses its own port and the `site` argument in place of `app`.

```powershell
$env:TACO_BROWSER = 'msedge'
pwsh -NoProfile -File build/Assert-TacoBrowserStorage.ps1
node build/Assert-DocfxSky.cjs app $port
node build/taco-wasm/smoke.cjs --assets $fixture
node build/taco-wasm/smoke.cjs "http://127.0.0.1:$port" $fixture
```

## Whisper split fixture on Windows

At `fedd35ac`, PowerShell 7 passed all 16 speech tests. Windows PowerShell 5.1 sent 15 question marks to Python in place of five fullwidth letters, breaking the transcript overlap check. Writing the same five letters with Python Unicode escapes preserved the intended input in both shells. Both then passed 16/16 and the PowerShell compatibility gate. The scoring rules are unchanged.

Run these checks in each shell with `$python` pointing to a Python interpreter with NumPy installed.

```powershell
.\tests\Test-LocalGptRuntimeAsr.ps1 -PythonExecutable $python
.\build\Assert-PowerShellCompatibility.ps1
```

## LearnBase consent on Windows

The RX merge `1c4f0a84` includes the [Mac consent and restart checks](ACORN-ZERG-CHECKPOINT.md) from `afbc63c6`. In a clean Windows checkout with a disposable profile, the Release build of `tests/NativeCouncilContext/NativeCouncilContext.csproj` completed with zero warnings and errors. Running `NativeCouncilContext.dll` passed all 70 context checks, including nine simulated loopback HTTP requests. Separate processes reopened the approved and revoked reviews against read-only SQLite. The independent recovery fixture reported zero repeated sends. A combined interruption and revocation test is still outstanding. These offline checks add no model scores.

## Council guidance and partial recovery

The Windows Release fixture at `9db58913` reproduced a standalone task's answer reaching an unrelated Council. With the routing change, two successive simulated Councils each received their own reply, the first received shared feedback once, and the standalone task kept its answer. The fixture uses disposable SQLite data. Run `dotnet run -c Release --project tests/NativeCouncilContext/NativeCouncilContext.csproj` on a disposable profile to repeat it.

The build completed with zero warnings and errors. The context suite passed all 70 checks including nine loopback requests. The partial restore cases from `aa48bc47` passed, including lost spooler state and recovery without a repeated send. The Chat and inbox cards compiled with an on-demand original request. The interactive card still needs a browser check.

## Interrupted delivery with a LearnBase attachment

The combined check passed on Windows x64 at `b2dc6fc1`, including Mac change `de5270d8` and RX change `cf8f6c79`. The Release build in a clean checkout took 57.5 seconds and reported zero warnings and errors. The test process exited successfully after the simulated interruption and two separate restarts. The original delivery stayed ungraded, the dispatch marker was unchanged and there were zero repeat calls both before and after revocation. All 70 context checks, including nine loopback requests, passed. A change to consent **before** the first dispatch is a separate test.

## Taco before provider setup

The setup guide changes on top of `016bc7f0` built in Release on Windows with zero warnings and errors. The 70 native context checks passed again. Headless Edge used a separate empty profile, an unused loopback provider endpoint and a local SmolLM2 GGUF. Run `node build/taco-wasm/smoke.cjs <loopback-origin> <gguf-path>` against an English test profile with the browser runtime built.

The test opened F1, switched between Ollama, LM Studio and llama.cpp instructions, read three two-role templates and checked knowledge, training and MCP help. It read saved pairing counts without making a tool call. It selected a local drive, checked the USB warning and edited free space with the 10 GiB reserve. At 10 GiB nothing fit. At 11 GiB SmolLM2 fit and Phi-4 did not. The larger estimate contained distinct models and the bubble fit a 390-pixel viewport.

CPU generation used the displayed storage instructions only. The test checked the worker input without recording it and verified that switching to Teams cleared the answer. Corrupt mirror rejection, export, saved model reload and removal also passed. This checks onboarding and local inference. No provider installation, external MCP call, weight training or model publication was part of this test.

## Switching browser models on Windows

The fixed Taco panel intercepted clicks on the catalog popup. Scrolling could also leave the popup with no usable height. After integrating the Mac browser library (`96c64454`) at `f5d18e46`, we switched both Install and Taco to a searchable inline DevExpress list. The library shows the browser origin and offers a refresh action. An isolated Windows Release build finished in 53.47 seconds with zero warnings and errors, with documentation generation and provisioning disabled. `build/Assert-TacoBrowserStorage.ps1` passed.

Run the [browser smoke test](../../build/taco-wasm/README.md) with and without `TACO_SECOND_GGUF`. Both runs passed in headless Edge. The test intercepted mirror and Hugging Face requests and served real SmolLM2 135M Instruct files from loopback (Q4_K_M, 105,454,144 bytes and Q2_K, 88,202,080 bytes). It searched and clicked the second model, loaded both models, checked both panels, refreshed and selected the first saved copy at 390 pixels, then verified retention after reload. A truncated second download in a separate run left the first file usable and added no entry. Corrupt mirror rejection, export, reload, removal and CPU generation passed. An interactive check also loaded a previously saved Q4_K_M in CPU WebAssembly and unloaded it without removing the download. These tests do not measure live host availability or contribute to assessment totals.

We repeated the two-file test on Windows x64 after merging the Mac platform service change (`a88d06e9`). A fresh local clone at `3924d604` built in Release in 64.87 seconds with the same profile isolation and build options, zero warnings and zero errors. Edge passed the drive estimate, USB guidance, offline topics, two-model switching, reload, CPU generation, export and removal checks. The served sky stylesheet also matched the documentation asset byte for byte.

## Model choices on mobile and desktop

The device guidance changes on top of `4ac92086` built in an isolated Windows x64 Release checkout in 129 seconds with zero warnings and errors. The 26 file identities and download pins stayed unchanged. Fifteen files fit Taco's 384 MiB file limit. Eleven require a compatible native runtime. Free RAM figures are planning estimates for short CPU text sessions. No NPU, GPU, physical phone or native model performance was measured by these UI tests.

Headless Edge passed the [picker smoke test](../../build/taco-wasm/README.md) with two real loopback GGUF files and again with a truncated second file. The test waits for filtering to finish before clicking. It checked the CPU-only browser guidance, Qwen3 0.6B, 4B and 8B memory and device guidance, optional accelerators, unavailable in-browser load controls for larger files, saved selections and the 390-pixel layout. The browser storage checks and the documentation sky asset comparison passed.

For the site, run the built public host with default local fixture settings on an unused loopback port. Run `dotnet run --project tests/PublicSite -- --check-local-training <port>` from the checkout root. The fixture check verified the rendered guidance and source link for every file. The public host's `--verify` check passed as well. This was a local test only.

## Taco replies in the companion bubble

The Windows x64 Release build with the conversation changes over `10ef781d` passed in an isolated checkout with zero warnings and errors in 57 seconds. It used the disposable profile and developer build options above. Browser storage and public site advice checks passed. Both Edge smoke runs passed, including a truncated second file, at 390 pixels. The tests used real CPU WebAssembly inference for the question, highlighted reply, Replay, contextual follow-ups, Enter, reset, topic change and unload. They checked local voice selection and cancellation with simulated speech voices, including a remote-only configuration.

In the Windows preview, open chat, focus the composer, press F1 and load a saved model under **Optional local AI helper**. The settings collapse and the model name appears beside the conversation. Ask a question. Check that the question stays above Taco’s answer and select **Explain simply** or **Give an example**. If an answer pauses after 96 tokens, **Continue reply** extends the same generation up to 288 tokens. **New question** restores the original help and clears the pause notice. The preview retained both browser downloads. System audio confirmed the usual Taco sound on an automatic reply and on Replay. SmolLM2 135M sometimes repeated or contradicted itself. These are interaction checks, separate from model scoring.

On macOS and iOS, please check Safari playback, mute, Replay and touch layout. Check **Read aloud** with a matching local device voice and verify that changing topics stops reading. The Windows preview did not expose a matching device voice, so spoken words on real hardware remain unverified.

## Mac handoff

Please rerun the documentation regression and normal developer build on macOS and verify the four tracked source files remain unchanged at the same version. Check the actual ASP.NET Core runtime bundled or required by each release target against [Microsoft's advisory](https://github.com/advisories/GHSA-rqwp-67g9-2w53). Use the patched 10.0.16 or later servicing release for .NET 10. The WinUI package fix does not service a machine's installed runtime or prove the contents of a release bundle. No release, upload or deployment was performed here.

## Windows stop and cleanup on 18 December 2026

The owner stopped Windows testing. The recurring RX continuation was removed. No application, assessment, training, build or release was started during cleanup. The earlier isolated-profile results describe those runs only. They do not verify the owner's developer test database or the combined Mac and RX code.

- The conversation results above cover the changes recorded in `9f461a27`. The later voice timing and outburst changes in `a4fdeca6` received a JavaScript syntax check and a listening check of a generated WAV sample. A full integrated build and real device speech check remain unverified.
- The [coverage snapshot](VALIDATION-20261217-RX-NUTS-CALIBRATION.md) records 64,620 final and 15,773 outstanding positions. Final includes ungraded. The [G05 development result](VALIDATION-20261217-RX-ACORN.md) was ungraded after four valid JSON replies and no admitted program. Keep uncertain deliveries on hold and leave the original closed run closed.
- The Mac main tip observed during cleanup was `a3bff122`. The RX source tip was `a4fdeca6`. The attempted earlier merge was aborted without subsequent edits. Review the overlapping Taco UI, browser worker, helper, JavaScript integrity and browser test changes together before making any release claim.
- Removed 13 redundant Windows QA copies, 59 generated test app directories and five detached QA worktrees. Source differences, test evidence, generated documentation, packages and release tools were retained privately under the main checkout's ignored artifacts directory. Release outputs and historical release checkouts were excluded from cleanup.

Future work uses the owner's existing checkout and configured developer test database under [the collaboration rules](../../AGENTS.md). If the target cannot be confirmed, stop and report it. No alternate profile or database is permitted.
