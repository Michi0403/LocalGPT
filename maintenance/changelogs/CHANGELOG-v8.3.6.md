# LocalGPT 8.3.6 · Portable Pika

The global ASCII terminal, Hyperlight guests and browser C/C++ compiler are available from the same workbench. This release also makes the toolchain inputs reusable across platforms, so a release coordinator can stage the Windows and Linux bundles from an arm64 Mac.

## Programming and extensions

- Open the global ASCII terminal from the toolbar, or use the shared workbench in Chat, Install and Project Maintenance.
- Compile C and C++ in an isolated browser worker. The bundled BrowserCC Clang and libc++ now support C++17 programs using standard headers such as `<iostream>` and `<string>`. Compilation and execution have separate controls and produce local receipts.
- Run Python, .NET JIT, PowerShell, Node.js, QuickJS, PHP, Java and shell code in Hyperlight guests. Release bundles verify their guest images and pinned WABT compiler. Unix archives preserve the launcher’s executable permission, and macOS signing preserves its hypervisor entitlement.
- Create database-backed WASI plugins, compile WAT and verify WASI modules before an approved DX function runs them. Build and self-sign C# plugins with a configured .NET SDK, then explicitly load or unload their functions and hosted services.

## Approvals, Ollama and training

- Match deferred DX outcomes to the original operation, including rejected or consumed approvals. Invalid sandbox language selections are rejected before approval.
- Preserve the Ollama setting that disables automatic DX tools across streaming and non-streaming requests.
- Separate optional CPU checkpoint export from accelerator training, improve Windows cancellation cleanup, and preserve completed training outcomes before export starts.

## Installation and release tooling

- Use verified per-target Hyperlight NuGet inputs for Windows x64 and arm64, Linux x64 and arm64, and Apple silicon macOS. Normal builds provision these bundles and the shared browser compiler automatically. Use `-ToolchainArtifactsDirectory` to supply a local NuGet feed or an optional runner artifact, including Windows-to-Linux WSL builds.
- Use polling for configuration changes in the macOS launcher to avoid the filesystem-watcher startup stall observed on some Macs.
- Preserve the portable Help PDF ornaments and isolate documentation staging between release builds.
- Use the independently versioned LocalGPT release-packaging helper 1.1.3, which includes the original PDFsharp license in its package.

Intel macOS can run LocalGPT and the browser compiler. Hyperlight 0.19.1 supports macOS on Apple silicon. Native guest execution requires the target’s supported hypervisor.

## Known issues

- The bundled PowerShell guest fails to discover some standard cmdlets automatically on Apple silicon. A script that calls `Write-Output` can report a command error on stderr while the guest exits with code zero. Treat this as a failed PowerShell run when checking the release.
