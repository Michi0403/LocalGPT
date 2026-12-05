# Browser-owned WASIX C/C++ compiler

LocalGPT places **Browser WASIX / Clang** and **Hyperlight micro-VM** side by side in the shared **Session code sandboxes** panel. Open it from Chat session tools, Install → Toolchains, or Project Maintenance → Compiler installations. On narrow screens the two workspaces stack. Each workspace has its own source editor, execution controls, and results.

## Build and package the toolchain

The source archive contains no Wasmer or Clang binaries. Full Windows, Linux, and macOS release packaging requires the reviewed offline toolchain and installs it into each application payload. The browser serves those assets locally. The `runtime.json` descriptor pins the SDK and Clang versions, allowed language standards, and operation limits.

1. Obtain and verify the [Wasmer SDK 0.8.0 package](https://www.npmjs.com/package/@wasmer/sdk/v/0.8.0) against its [npm integrity metadata](https://registry.npmjs.org/@wasmer%2fsdk/0.8.0), then extract the npm package. Preserve the package license.
2. Obtain the [Clang 0.160000.1 WebC package](https://wasmer.io/clang/clang) from Wasmer and verify its SHA-256 against the registry record for that exact WebC version.
3. Set these environment variables before executing `Build-Release.ps1`. The WSL release bridge forwards the inputs from Windows with translated paths.

```powershell
$env:LOCALGPT_BROWSER_COMPILER_SDK = '/path/to/reviewed/npm/package'
$env:LOCALGPT_BROWSER_COMPILER_CLANG = '/path/to/reviewed/clang.webc'
$env:LOCALGPT_BROWSER_COMPILER_CLANG_SHA256 = '<verified 64-digit SHA-256>'
./Build-Release.ps1
```

For a development output or a running installation that already contains the workbench, provision the bundle explicitly. Use the actual application root for the build or runtime identifier.

```powershell
./build/Provision-BrowserCompilerToolchain.ps1 `
  -OutputDirectory /path/to/LocalGPT/application `
  -SdkPackageDirectory /path/to/reviewed/npm/package `
  -ClangPackagePath /path/to/reviewed/clang.webc `
  -ExpectedClangSha256 '<verified 64-digit SHA-256>'
```

The installer stages the SDK distribution and package license, the compiler WebC, and a manifest in `wwwroot/browser-compiler/toolchain`. The manifest inventories SDK asset hashes and records the reviewed compiler digest. The installer refuses to overwrite an existing bundle. Keep vendor licenses and provenance with a redistributed payload. Compile-only validation works without these binary inputs.

## Use both runtimes

1. Open **Session code sandboxes**. Select **Open C/C++ compiler here** in the browser pane. Opening the compiler in a normal page reloads the document once to enable cross-origin isolation, so keep unsent work before following the link. HTTPS or trusted localhost is required. The standalone link is available for browsers and WebViews with embedding limitations.
2. Select C or C++ and the desired standard in the browser pane. Paste or import one local source file, compile, then run the validated module with a separate click. The pane also supports explicitly running an imported WASM module. Download the module or its local receipt from the browser pane.
3. Select a Hyperlight runtime in the adjoining pane. Paste source or generate a runnable C# sample with CodeDOM. Use **Run inside sandbox** and approve the specific submission. Hyperlight execution belongs to the backend and can continue if the browser disconnects.

The browser worker checks the Clang digest, compiles in the SDK's virtual `/project` directory, and runs modules without a mounted directory or a configured network bridge. Stop and timeout terminate the owning worker. Save local results before reloading or navigating away. Browser receipts are client-reported and cannot satisfy server-side or Council artifact verification.

The workbench can wrap a small standalone WASI Preview 1 module as a Hyperlight Node.js guest snippet. The export validates its imports and entry point, then includes the module bytes and digest for inspection. Hyperlight execution still requires the installed Node.js guest to support WASI and a separate explicit submission. Browser WASIX execution is browser-owned. Hyperlight runtime plugins and AI-callable functions do not use that worker.

## Release acceptance

- Run `build/Assert-SessionSandboxIsolation.ps1` and the normal .NET build. The guard checks all three shared-component entry points, independent runtime controls, isolation scoping, and the Windows and Unix packaging hooks.
- Install a release payload and open Chat, Install → Toolchains, and Project Maintenance → Compiler installations. Expand the shared panel. Confirm both editors remain available after activating the browser pane and switching C and C++. Check a desktop and narrow viewport.
- Check normal and opted-in response headers. Confirm `window.crossOriginIsolated` in the embedded document and verify DevExpress controls and SignalR continue to work. A Council run should be rejoinable after an intentional reload.
- With Internet access disabled, compile and execute known C11 and C++17 samples. Verify exit codes, exact output, downloadable artifacts and browser receipts. Check malformed source, cancellation, stale artifact invalidation, imported WASM and the standalone link. Verify missing or modified bundles fail with a visible error.
- Compile and execute separate C++17 samples using `<iostream>` and `<string>`. Record both results. With the 0.160000.1 bundle on Windows 8.2.9, the template print fixture passed and both standard-library samples stalled during compilation.
- Approve one print-only Hyperlight run while the browser pane remains open. Check that the backend receipt and browser receipt stay independent. Validate any newly advertised browser standard or WASI guest-transfer path with its own known-good sample.
