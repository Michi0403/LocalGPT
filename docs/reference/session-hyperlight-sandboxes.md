# Hyperlight guest runtime build and session execution

LocalGPT bundles Hyperlight Unikraft `hluk` and eight pinned guest images: Python, C#/.NET JIT, PowerShell, Node.js, QuickJS, PHP, Java and BusyBox shell. Each guest has its own runtime inside the micro-VM.

## Build-time provisioning

After a successful LocalGPT `dotnet build`, `ProvisionLocalGptHyperlightGuestsForBuild` runs `build/Provision-HyperlightGuestRuntimes.ps1`. It checks the output directory and uses a persistent per-user cache to avoid repeated downloads. When a bundle is missing, it downloads an upstream `hluk v0.19.1` release archive, verifies its SHA-256 against the upstream checksum file or GitHub release asset SHA-256 digest, then uses `hluk init --template ... --image-version 0.19.1` to download the matching OCI guest images. The Hyperlight CLI checks OCI layer digests. It then copies the images into the app output and writes an integrity receipt.

A normal `dotnet build` and `dotnet publish` require all eight images, the target-specific launcher and manifest, and the pinned WABT compiler on supported targets. An offline build can reuse a verified output or the cached downloads. The release coordinator verifies the published files before packaging them. Unix bundles preserve the guest launcher's executable permissions.

Only the LocalGPT application project has these new targets; PublisherStudio and repository-owned PowerShell build validation remain separate.

Built application layout:

```text
LocalGPT application directory/
  hyperlight/
    bin/hluk[.exe]
    runtimes/
      python.cpio
      dotnet-jit.cpio
      powershell.cpio
      node.cpio
      quickjs.cpio
      php.cpio
      java.cpio
      bash.cpio
      manifest.json
    wabt/wabt.js
    wabt/LICENSE
```

To provision manually from the repository without running guest code:

```powershell
./build/Provision-HyperlightGuestRuntimes.ps1 -OutputDirectory ./src/LocalGPT/bin/Debug/net10.0 -Mode Release
```

To run the **actual isolated guest acceptance smoke tests** on a supported machine with virtualization enabled:

```powershell
./build/Assert-SessionSandboxIsolation.ps1 -RunGuestSmoke -RuntimeOutputDirectory ./src/LocalGPT/bin/Debug/net10.0
```

This checks the full bundle, runs a separate program in each of the eight guests, and checks guest network denial and literal Python stderr. Run it on each target host to validate its hypervisor and execution path.

Download repair and host diagnostics are available from the LocalGPT Install workbench. Its **Test Hyperlight** action checks a real Python guest. See [Hyperlight setup and repair](hyperlight-runtime-packages.md#install-and-test-hyperlight) for platform prerequisites and offline repair.

## Target compatibility

- Windows x64 and ARM64: Windows Hypervisor Platform (WHP) is required to run the guests.
- Linux x64 and ARM64: hardware virtualization with accessible KVM (or a verified alternative Hyperlight backend); use `pwsh` for the LocalGPT repository build pipeline.
- macOS Apple Silicon: Hypervisor.framework with an entitlement-signed `hluk` binary, applied during provisioning. Each `hluk` invocation is a separate subprocess; Apple's one-VM-per-process restriction still applies.
- Windows x86 and Intel macOS: the LocalGPT application targets remain, but this Hyperlight guest provider is unavailable. No host-code execution fallback is allowed.
- Cross-publishing for a supported RID requires a prepared bundle. Run the provisioner on its native target and transfer that output's `hyperlight` directory under `<prepared-root>/<rid>/hyperlight`. Set `LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES` to `<prepared-root>` before publishing. The Windows WSL release bridge passes the same directory to its Linux build using the translated path. The build verifies the target identifier and payload hashes before copying the prepared files.

## Trust and execution

The backend owns sandbox runs by Chat/Council session ID, not by a Blazor component. A navigation/disconnect only stops observing. Only the explicit Stop command or timeout terminates guest execution. No guest network access, host project mounts, or host functions are supplied. Only the explicitly confirmed snippet enters the guest; sandbox execution receipts include source SHA-256, status, bounded stdout/stderr and exit code. Artifact hashes are validated again before runtime start.

The guest images are large and are **not stored in source control**. The pinned release binaries and rootfs images are fetched during build and are bundled into the runtime payload, not attached to the source archive. Third-party licenses and provenance should be reviewed before distributing a bundled release. Runtime inference and language-provider extensions can be integrated later without changing Council lifetime semantics.

## Correct a checked result

1. Select **Compare printed output with expected text**, enter the expected stdout, review the source and run it. An empty expected value checks for empty output. LocalGPT normalizes CRLF to LF and ignores one final newline.
2. If the guest exits successfully but the complete output differs, inspect the receipt and edit the source in the workbench. Use the same session, conversation, project and language. After a restart, paste the revision back into the editor. The receipt retains a source digest.
3. On the original receipt, select **Run revised source against saved check**. This explicitly submits the current editor contents once. The saved stdout digest stays fixed even if the expected text box has changed. **Run inside sandbox** starts a separate run.

The second receipt links to the first and records both source digests, the original mismatch and the new result. Both attempts use the same verified guest image and launcher. A changed runtime stops the correction before launch. The repair slot is reserved before execution. Stopping, timing out or losing the application after reservation consumes the slot. There is no automatic resubmission.

The approval-gated `session.sandbox.run` function supports the same operation. Find a run with `repairGuidance` through `session.sandbox.runs`. Set `repairOfRunId` to that run's ID, supply revised source and the original session, project, conversation and language, and omit `expectedStandardOutput`. Each revision requires its own approval. Always inspect the terminal receipt before claiming success.

Runs without a comparison, legacy receipts, incomplete output and unsuccessful launches cannot open a repair. Corrections remain separate from the original NUTS evaluation. A matching stdout check measures only the specified output.

### Request a Council draft in Chat

1. On a checked run that printed the wrong output, open **Ask a Council member for a revision**. Keep the original snippet in the editor. After restarting, paste the exact source again so LocalGPT can verify its digest.
2. Describe the task in up to 2,000 characters and choose an installed chat model with a known revision. Select **Request draft for review**. The selected provider receives your task, original source (up to 12,000 characters), runtime and general feedback. Omit private data and answer keys from the text and code you supply. The app excludes the expected and observed output, both output digests and the conversation history.
3. Inspect the proposal. You can cancel a pending request, keep the original editor contents or select **Replace editor contents with this draft**. Previewing or copying the draft does not execute code.
4. Review the editor before choosing **Run revised source against saved check** on the original receipt. This consumes the remaining attempt. If you submitted the exact draft, the execution receipt links the Council request and the original mismatch. If you changed the code, the run is attributed to a manual edit.

The preview is temporary. The saved receipt retains digests and run IDs, so it cannot restore your source after a restart. A corrected run leaves the original learning verdict intact.

## Client-owned WASM compilation

The separate [browser WASIX compiler](browser-wasix-compiler.md) is available from the Chat sandbox panel. It is not a Hyperlight runtime image and cannot create server-side execution receipts. It complements the existing backend guest lifecycle without changing its permissions or fallback policy.
