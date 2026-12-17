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

## Mac handoff

Please rerun the documentation regression and normal developer build on macOS and verify the four tracked source files remain unchanged at the same version. Check the actual ASP.NET Core runtime bundled or required by each release target against [Microsoft's advisory](https://github.com/advisories/GHSA-rqwp-67g9-2w53). Use the patched 10.0.16 or later servicing release for .NET 10. The WinUI package fix does not service a machine's installed runtime or prove the contents of a release bundle. No release, upload or deployment was performed here.
