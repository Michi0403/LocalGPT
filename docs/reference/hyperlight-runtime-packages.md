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

## Supply locally built NuGet packages

Build the SDK packages and pass the resulting feed directory to the normal release script.

```powershell
./build/New-HyperlightRuntimePackages.ps1 -OutputDirectory ./artifacts/hyperlight-feed -CacheDirectory ./artifacts/hyperlight-downloads
./Build-Release.ps1 -ToolchainArtifactsDirectory ./artifacts/hyperlight-feed
```

The local bundler builds all five packages on macOS and the four Windows and Linux packages on Windows or Linux. The macOS arm64 package uses `codesign` on macOS for its hypervisor entitlement. Use `-RuntimeIdentifier` to build a subset. The release script uses the supplied packages and automatically provisions any missing target, along with the browser compiler. Keep `SHA256SUMS.txt` and `PACKAGE-VERSION.txt` with the `.nupkg` files.

## Optional GitHub Actions artifact

The **Prepare LocalGPT release toolchains** workflow builds the five NuGet packages on an arm64 macOS runner and adds the shared BrowserCC and Wasmer SDK archives. Extract the `localgpt-release-toolchains` artifact and pass its directory to `-ToolchainArtifactsDirectory`. A maintainer can enable **Publish to GitHub Packages** on the default branch. Published package versions are immutable.

To restore the Hyperlight inputs separately, use the workflow artifact as a local feed or provide an authenticated HTTPS NuGet feed. Supply the checksum manifest from the same package build. The browser compiler still provisions automatically.

```powershell
./build/Restore-HyperlightRuntimePackages.ps1 `
  -Source /path/to/nuget-feed `
  -ChecksumManifest /path/to/nuget-feed/SHA256SUMS.txt `
  -OutputDirectory /path/to/hyperlight-prepared

$env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES = '/path/to/hyperlight-prepared'
./Build-Release.ps1
```

Use `-RuntimeIdentifier` to build or restore a subset and `-PackageVersion` to select the same nondefault NuGet revision in both commands. Private feeds use the normal NuGet credentials. The Full application carries its verified bundle and can run guests offline on supported hosts. The package workflow covers build-time distribution. A post-install updater needs a separate authenticated package catalog and a versioned per-user runtime store.

Native guest execution still needs acceptance on each claimed target with KVM, Windows Hypervisor Platform or Apple Hypervisor.framework enabled as applicable.
