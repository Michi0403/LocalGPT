# Browser-owned WASIX C/C++ compiler

LocalGPT places **Browser WASIX / Clang** and **Hyperlight micro-VM** side by side in the shared **Session code sandboxes** panel. Open it from Chat session tools, Install → Toolchains, or Project Maintenance → Compiler installations. On narrow screens the two workspaces stack. Each workspace has its own source editor, execution controls, and results.

## Build and package the toolchain

The standard LocalGPT build commands download and verify the Wasmer SDK and BrowserCC Clang from the public npm registry. The same assets are used for Windows, Linux, and macOS. The build reuses the cached archives and stages the compiler, SDK, licenses, and verification manifest in `wwwroot/browser-compiler/toolchain` inside the build output.

```powershell
pwsh ./Build-Release.ps1
```

For an offline build, reuse the build cache or supply the complete artifact through `-ToolchainArtifactsDirectory`. A reviewed pair of extracted inputs can also be selected with `LOCALGPT_BROWSER_COMPILER_SDK` and `LOCALGPT_BROWSER_COMPILER_CLANG`. [Local NuGet and runner options](hyperlight-runtime-packages.md)

## Use both runtimes

1. Open Chat session tools, Install → Toolchains, or Project Maintenance → Compiler installations. The C/C++ editor loads inside **Session code sandboxes** alongside the Hyperlight editor. Use HTTPS or trusted localhost. The standalone link is available for browsers and WebViews with embedding limitations.
2. Select C or C++ and the desired standard in the browser pane. Paste or import one local source file, compile, then run the validated module with a separate click. The pane also supports explicitly running an imported WASM module. Download the module or its local receipt from the browser pane.
3. Select a Hyperlight runtime in the adjoining pane. Paste source or generate a runnable C# sample with CodeDOM. Use **Run inside sandbox** and approve the specific submission. Hyperlight execution belongs to the backend and can continue if the browser disconnects.

The browser worker checks the Clang, LLD and sysroot digests and compiles in transient browser filesystems. It runs modules through Wasmer without a mounted directory or network bridge. The compiler emits WASI Preview 1 and uses the bundled libc++ without C++ exceptions. Stop and timeout terminate the owning worker. Browser receipts are client-reported and cannot satisfy server-side or Council artifact verification.

The workbench can wrap a small standalone WASI Preview 1 module as a Hyperlight Node.js guest snippet. The export validates its imports and entry point, then includes the module bytes and digest for inspection. Hyperlight execution still requires the installed Node.js guest to support WASI and a separate explicit submission.

Open the **ASCII terminal** from the app toolbar. Use `:guest list` for available Hyperlight languages and `:guest run <runtime> <source>` to submit code. `:guest status` shows run IDs, stdout, stderr, and exit status. `:cpp` opens the shared compilers. Use the standalone C/C++ link on pages that lack browser worker isolation.

The workbench links to the WASI and .NET plugin starters under **Install → Toolchains → Runtime extensions**. A WASI plugin accepts WAT or a small WASI Preview 1 module with exported memory and `_start`. Hyperlight builds or validates it before loading. JSON parameters arrive as the first argument after the command name. Browser WASIX binaries with additional imports remain compatible with the browser runner.

The hosted .NET starter uses `ILocalGptRuntimePlugin` and `IHostedService`. Select a configured .NET SDK, save the definition, build the package, review and self-sign it, then load it. `Unload` withdraws the function and calls the service's stop method. The signed package stays available to load again. A hosted plugin runs inside LocalGPT with its permissions. Sign packages you trust to run with those permissions.

## Release acceptance

- Run `build/Assert-SessionSandboxIsolation.ps1` and the normal .NET build. The guard checks all three shared-component entry points, independent runtime controls, isolation scoping, and the Windows and Unix packaging hooks.
- Install a release payload and open Chat, Install → Toolchains, and Project Maintenance → Compiler installations through normal navigation. Confirm both editors are available as soon as the section is visible. Switch between C and C++ and check desktop and narrow viewports.
- Check the initial response headers of each compiler page and an unrelated page. Confirm `window.crossOriginIsolated` in the embedded document and verify DevExpress controls and SignalR continue to work. A Council run should be rejoinable after an intentional reload.
- With Internet access disabled, compile and execute known C11 and C++17 samples. Verify exit codes, exact output, downloadable artifacts and browser receipts. Check malformed source, cancellation, stale artifact invalidation, imported WASM and the standalone link. Verify missing or modified bundles fail with a visible error.
- Compile and execute separate C++17 samples using `<iostream>` and `<string>`. Ensure the string fixture constructs and modifies a string using runtime input so the standard-library operations survive optimization.
- Approve one print-only Hyperlight run while the browser pane remains open. Check that the backend receipt and browser receipt stay independent. Validate any newly advertised browser standard or WASI guest-transfer path with its own known-good sample.
