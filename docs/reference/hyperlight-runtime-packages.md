# Hyperlight runtime packages

Run **Prepare LocalGPT release toolchains** from the repository’s Actions tab. The manual workflow uses one standard arm64 macOS runner. It downloads pinned launchers and architecture-specific guest initrds, signs the macOS launcher with its hypervisor entitlement, creates one data-only NuGet package per supported target, and restores and verifies every package. It runs without a guest hypervisor.

| Release name | Runtime identifier | Hyperlight 0.19.1 |
| --- | --- | --- |
| `winx64` | `win-x64` | Available |
| `winarm64` | `win-arm64` | Available |
| `linarm64` | `linux-arm64` | Available |
| `linx64` | `linux-x64` | Available |
| `macos64` | `osx-x64` | Blocked by upstream platform support |
| `macosarm64` | `osx-arm64` | Available |

Hyperlight 0.19.1 supplies a macOS launcher for Apple silicon. The existing Intel macOS application package can still be built. Adding Hyperlight there requires a supported Intel launcher, signing and a native guest acceptance run. The bundler rejects an explicit `osx-x64` request.

## Produce and consume a release feed

Extract the `localgpt-release-toolchains` workflow artifact and pass its directory to the normal release script.

```powershell
./Build-Release.ps1 -ToolchainArtifactsDirectory /path/to/localgpt-release-toolchains
```

The script restores the five packages from the local feed, checks their hashes and verifies each target’s runtime files. It also checks the BrowserCC and Wasmer SDK archives included under `browser-compiler`. These browser assets are shared by every application target. The regular package and WSL build paths consume the restored files. Your release output directory still contains the application packages and upload checksums.

The workflow artifact includes the package version, pinned input catalog and `SHA256SUMS.txt`. Enable **Publish to GitHub Packages** on the default branch to publish just the NuGet packages under the repository owner’s feed. Choose a new package version when the published package contents change. Keep the matching checksum manifest with the release inputs.

Standard runner compute and public package storage are free for public repositories and packages. GitHub initially makes a newly published NuGet package private. The five 0.19.1 packages total about 1.26 GB, so the owner’s private storage allowance and artifact retention matter. See the [GitHub-hosted runner reference](https://docs.github.com/en/actions/reference/runners/github-hosted-runners) and [GitHub Packages billing](https://docs.github.com/en/billing/concepts/product-billing/github-packages).

Build the same feed locally on macOS with PowerShell 7.4 or later and the repository’s .NET SDK.

```powershell
./build/New-HyperlightRuntimePackages.ps1 -OutputDirectory /path/to/nuget-feed -CacheDirectory /path/to/hyperlight-cache
./build/Restore-BrowserCompilerReleaseInputs.ps1 -Download `
  -ArchiveDirectory /path/to/nuget-feed/browser-compiler `
  -OutputDirectory /path/to/reviewed-browser-inputs
./Build-Release.ps1 -ToolchainArtifactsDirectory /path/to/nuget-feed
```

To restore the Hyperlight inputs separately, use the workflow artifact as a local feed or provide an authenticated HTTPS NuGet feed. Supply the checksum manifest from the matching trusted workflow output and set the normal browser input environment variables to the reviewed browser directories.

```powershell
./build/Restore-HyperlightRuntimePackages.ps1 `
  -Source /path/to/nuget-feed `
  -ChecksumManifest /path/to/nuget-feed/SHA256SUMS.txt `
  -OutputDirectory /path/to/hyperlight-prepared

$env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES = '/path/to/hyperlight-prepared'
./Build-Release.ps1
```

Use `-RuntimeIdentifier` to build or restore a subset and `-PackageVersion` to select the same nondefault NuGet revision in both commands. Use the normal NuGet credentials for an authenticated feed. The Full application carries its verified bundle and can run guests offline on supported hosts. The package workflow covers build-time distribution. A post-install updater needs a separate authenticated package catalog and a versioned per-user runtime store.

Native guest execution still needs acceptance on each claimed target with KVM, Windows Hypervisor Platform or Apple Hypervisor.framework enabled as applicable.
