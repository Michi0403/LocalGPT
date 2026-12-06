# LocalGPT 8.3.7 · Portable Pika

Changes since the public [LocalGPT 8.2.9 release](https://github.com/Michi0403/LocalGPT/releases/tag/v8.2.9).

## Coding and isolated runtimes

- Open the ASCII terminal globally and use the shared coding workbench in Chat, Install, and Project Maintenance. The browser compiler and Hyperlight have separate execution controls and receipts.
- Compile and run C and C++ in an isolated browser worker. The offline BrowserCC toolchain includes Clang and libc++ for C++17 programs using standard headers such as `<iostream>` and `<string>`.
- Run Python, .NET JIT, PowerShell, Node.js, QuickJS, PHP, Java, and BusyBox shell in Hyperlight guests. The PowerShell guest now loads the bundled Utility and Management cmdlets, so scripts can use `Write-Output`, `ConvertTo-Json`, and `Join-Path` directly.
- Create database-backed WASI plugins, compile WAT, and verify WASI modules before an approved DX function runs them. Build and self-sign C# plugins with a configured .NET SDK, then explicitly load or unload their functions and hosted services.
- See missing sandbox inputs and failed compiler probes in Project Maintenance. Resolve uploaded files by unique filename when the full relative path is unavailable. Ambiguous names return the possible paths.

## Model training, approvals, and Ollama

- See which served models support training and which checkpoints they require. Local LoRA conversion checks the bound Ollama revision and verifies that the converter loaded the required weights.
- Prepare DX function training cases with typed parameters and compare approved read-only handler results with expected outputs. Cases that require confirmation remain in preview during evaluation.
- Finish accelerator training before optional CPU checkpoint export, preserve completed training outcomes, and clean up canceled LoRA workers on Windows.
- Refresh deferred DX approval results by operation ID, including completed, declined, expired, and consumed approvals. Invalid Hyperlight language selections are rejected before approval.
- Honor Ollama's setting to disable automatic DX tools in streaming and non-streaming requests.

## Installation, release builds, and documentation

- Provision verified Hyperlight bundles and the offline browser compiler in the regular build. Hyperlight bundles are available for Windows x64 and arm64, Linux x64 and arm64, and Apple silicon macOS. A local NuGet feed or GitHub Actions artifact is optional. GitHub CLI can prepare and download the runner artifact.
- Download the verified Hyperlight NuGet packages from the regular release and reuse them as a local build feed. The same release folder keeps the installer, 1-Wire package, and managed packaging helper available as separate files.
- Preserve the executable permission on the Unix Hyperlight launcher and the hypervisor entitlement on Apple silicon. Windows release builds can forward verified Linux inputs to WSL. Native guest execution requires the target's supported hypervisor. Intel macOS can run LocalGPT and the browser compiler.
- Use polling for configuration changes in the macOS launcher to avoid startup stalls observed on some Macs.
- Merge and verify the full offline handbook with the repository-owned packaging helper. Release builds skip external PDF rewriting even on systems with Ghostscript or qpdf installed. The helper package includes the original PDFsharp license.
- Keep documentation staging isolated across builds, render portable PDF cover ornaments, and update Mermaid diagram colors when the documentation theme changes.
- Use an installed RPM builder when available. Homebrew RPM tooling is installed only with `-ProvisionNativePackagingTools`.

[Full source comparison from v8.2.9](https://github.com/Michi0403/LocalGPT/compare/v8.2.9...6520456041b3f987339d2a8c4fae327125106931)
