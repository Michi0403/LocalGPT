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

## Client-owned WASM compilation

The separate [browser WASIX compiler](browser-wasix-compiler.md) is available from the Chat sandbox panel. It is not a Hyperlight runtime image and cannot create server-side execution receipts. It complements the existing backend guest lifecycle without changing its permissions or fallback policy.
