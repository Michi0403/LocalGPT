# Hyperlight runtime packages

Run the normal build command from the checkout. LocalGPT downloads the pinned Hyperlight launcher, the eight guest images for the requested runtime, and WABT when needed. It verifies those inputs and caches them under `artifacts/.build-storage`. The build can use the cache offline after the first restore.

```powershell
pwsh ./Build-Release.ps1
```

On Windows, `Build-Release.cmd` is also supported. The same provisioning runs for `Build-LocalDevelopment.ps1` and direct .NET builds. The standard build uses public upstream inputs and needs no GitHub account.

| Release name | Runtime identifier | Hyperlight 0.19.1 |
| --- | --- | --- |
| `winx64` | `win-x64` | Available |
| `winarm64` | `win-arm64` | Available |
| `linarm64` | `linux-arm64` | Available |
| `linx64` | `linux-x64` | Available |
| `macos64` | `osx-x64` | Blocked by upstream platform support |
| `macosarm64` | `osx-arm64` | Available |

Hyperlight 0.19.1 supplies a macOS launcher for Apple silicon. The existing Intel macOS application package can still be built. Adding Hyperlight there requires a supported Intel launcher, signing and a native guest acceptance run. The bundler rejects an explicit `osx-x64` request.

## Install and test Hyperlight

The Full application includes the launcher, all eight guest images and the WASI compiler for supported hosts. Open **Install** and go to **Hyperlight micro-VM** to see whether LocalGPT can access the host hypervisor. Select **Test Hyperlight** to boot a Python guest and check its stdout. The resulting receipt records the exit code and whether the output matched.

Select **Install or repair Hyperlight** to restore missing or damaged files for the current user. Setup also verifies the installed bundle and restores it when needed. The official recovery package is pinned by SHA-256 and selected for the host architecture. LocalGPT picks up repaired files immediately. For an offline repair, download the matching package from [LocalGPT 8.3.7](https://github.com/Michi0403/LocalGPT/releases/tag/v8.3.7) and use the Setup executable for your platform.

```text
LocalGPTInstallerConsole --hyperlight-package /path/to/LocalGPT.Hyperlight.<rid>.0.19.1.nupkg
```

- **Windows x64 and ARM64.** Enable **Windows Hypervisor Platform** in Windows Features or run `LocalGPTInstallerConsole.exe --enable-hyperlight` and approve the Windows prompt. Restart if prompted. Enable CPU virtualization in UEFI if it is disabled.
- **Linux x64 and ARM64.** Enable hardware virtualization and give the account running LocalGPT read and write access to `/dev/kvm`. Sign out and back in after a group membership change, or restart the account's service.
- **macOS on Apple silicon.** The Hyperlight launcher ships with the Apple hypervisor entitlement. Hypervisor.framework must be available to the OS.
- **32-bit Windows and Intel Mac.** The app and its browser C/C++ workbench are available. Hyperlight 0.19.1 has no compatible native launcher.

### AMD64 on Steam Deck

Use `linux-x64` on Steam Deck. The Linux x86-64 launcher and AMD64 guest images come from the same pinned runtime inputs on AMD and Intel. Check for KVM access in the actual launcher environment. The Flatpak recipe requests the [KVM device permission](https://docs.flatpak.org/en/latest/sandbox-permissions.html) and verifies the launcher mode and all eight image hashes before bundling. Host GPU acceleration and guest virtualization are independent. Check the [guest tests](session-hyperlight-sandboxes.md) for all eight languages.

## Download packages from a release

The upload-ready `artifacts/release/<app-version>` directory contains the existing installer assets, `LocalGPT.WireProtocolVersion.*.nupkg`, `LocalGPT.ReleasePackaging.*.nupkg`, and the Hyperlight NuGet packages for the supported targets in the build. A full macOS-coordinated build exports all five Hyperlight packages. A targeted build exports its supported target and any verified packages supplied with `-ToolchainArtifactsDirectory`.

Upload these files with the regular GitHub release. Public release downloads are independent of GitHub Actions artifact retention and GitHub Packages authentication. Each installed Full app already carries the Hyperlight bundle for its supported target, so app users can run guests offline. The separate NuGets are reusable build inputs.

Download the Hyperlight `.nupkg` files listed in the release's `SHA256SUMS.txt` and the matching `PACKAGE-VERSION.txt` into one directory. That directory can be passed directly to `Build-Release.ps1 -ToolchainArtifactsDirectory`. To restore a single runtime, download its package and use the explicit `-RuntimeIdentifier` example below.

## Supply locally built NuGet packages

Build the SDK packages and pass the resulting feed directory to the normal release script.

```powershell
./build/New-HyperlightRuntimePackages.ps1 -OutputDirectory ./artifacts/hyperlight-feed -CacheDirectory ./artifacts/hyperlight-downloads
./Build-Release.ps1 -ToolchainArtifactsDirectory ./artifacts/hyperlight-feed
```

The local bundler builds all five packages on macOS and the four Windows and Linux packages on Windows or Linux. The macOS arm64 package uses `codesign` on macOS for its hypervisor entitlement. Use `-RuntimeIdentifier` to build a subset. The release script uses the supplied packages and automatically provisions any missing target, along with the browser compiler. Keep `SHA256SUMS.txt` and `PACKAGE-VERSION.txt` with the `.nupkg` files.

## Optional GitHub Actions artifact

The **Prepare LocalGPT release toolchains** workflow builds the five NuGet packages on an arm64 macOS runner and adds the shared BrowserCC and Wasmer SDK archives. With an authenticated GitHub CLI, a maintainer can start the workflow, wait for that run, and download its artifact from the terminal.

```powershell
./build/Get-GitHubReleaseToolchains.ps1
./Build-Release.ps1 -ToolchainArtifactsDirectory ./artifacts/localgpt-release-toolchains
```

The optional command starts the workflow on `main` with package publishing disabled. Use `-Ref` for another branch or tag, or `-RunId` to download an existing run without starting a new one. Use `-OutputDirectory` to save a second artifact alongside the first. The regular release build verifies the downloaded inputs when it restores them.

Maintainers can also extract the artifact directly from GitHub Actions. The workflow offers a separate **Publish to GitHub Packages** option on the default branch. Published package versions are immutable.

To restore the Hyperlight inputs separately, use the workflow artifact as a local feed or provide an authenticated HTTPS NuGet feed. Supply the checksum manifest from the same package build. The browser compiler still provisions automatically.

```powershell
./build/Restore-HyperlightRuntimePackages.ps1 `
  -Source /path/to/nuget-feed `
  -ChecksumManifest /path/to/nuget-feed/SHA256SUMS.txt `
  -OutputDirectory /path/to/hyperlight-prepared

$env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES = '/path/to/hyperlight-prepared'
./Build-Release.ps1
```

Use `-RuntimeIdentifier` to build or restore a subset and `-PackageVersion` to select the same nondefault NuGet revision in both commands. Private feeds use the normal NuGet credentials. The Full application carries its verified bundle and can run guests offline on supported hosts. The build-time workflow can consume packages from this feed. LocalGPT's post-install recovery uses the pinned public release package for the host.

Native guest execution still needs acceptance on each claimed target with KVM, Windows Hypervisor Platform or Apple Hypervisor.framework enabled as applicable.
