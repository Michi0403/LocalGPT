# Hyperlight runtime packages

On supported hosts, the normal build verifies the pinned launcher and WABT and caches those inputs under `artifacts/.build-storage`. The eight optional guest images are downloaded separately when you choose to install them.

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

1. Open **Install → Toolchains** and find **Hyperlight micro-VM**. Check host support below and allow 1 GiB of free space.
2. Review the [third-party notices](https://github.com/Michi0403/LocalGPT/blob/main/THIRD-PARTY-NOTICES.md#hyperlight-toolchains). Choose **Download or repair Hyperlight guests**. The first download is about 240 MiB. The app contacts GitHub Container Registry over HTTPS. No GitHub account is needed for these public layers.
3. Wait for verification, then select **Test Hyperlight**. The test boots a Python guest and checks its output. Check the execution receipt for the exit code and result.

On a standard installation, Setup also accepts `--repair-hyperlight` for the same explicit download. Use `--licenses` to review third-party terms before installing anything. For an existing pinned 8.3.7 offline archive, use `--hyperlight-package <path>`. Other archive revisions will fail the integrity check. If the launcher or compiler is damaged, reinstall the application first.

Ordinary installation, chat and updates require no guest download. Downloaded images live under the current user’s LocalGPT data directory in `hyperlight-packages/0.19.1/<rid>-guests/runtimes`. An interruption leaves the previous complete set in place. If a download fails, check access to ghcr.io and retry from Toolchains.

- **Windows x64 and ARM64.** Enable **Windows Hypervisor Platform** in Windows Features or run `LocalGPTInstallerConsole.exe --enable-hyperlight` and approve the Windows prompt. Restart if prompted. Enable CPU virtualization in UEFI if it is disabled.
- **Linux x64 and ARM64.** Enable hardware virtualization and give the account running LocalGPT read and write access to `/dev/kvm`. Sign out and back in after a group membership change, or restart the account's service.
- **macOS on Apple silicon.** The Hyperlight launcher ships with the Apple hypervisor entitlement. Hypervisor.framework must be available to the OS.
- **32-bit Windows and Intel Mac.** The app and its browser C/C++ workbench are available. Hyperlight 0.19.1 has no compatible native launcher.

### AMD64 on Steam Deck

Use `linux-x64` on Steam Deck. The Linux x86-64 launcher and AMD64 guest images come from the same pinned runtime inputs on AMD and Intel. Check for KVM access in the actual launcher environment. The Flatpak recipe requests the [KVM device permission](https://docs.flatpak.org/en/latest/sandbox-permissions.html) and verifies the launcher mode and all eight image hashes before bundling. Host GPU acceleration and guest virtualization are independent. Check the [guest tests](session-hyperlight-sandboxes.md) for all eight languages.

## Release checks

The release script rejects guest CPIO images in published app folders and excludes guest NuGet archives from the release inventory. The signed launcher, receipt, WABT and their license files remain with the app. Each downloaded layer and each extracted guest has a separate pinned SHA-256 in `build/HyperlightRuntimePackages/inputs.json`. Only a single regular `initrd.cpio` is accepted from a layer. The runtime verifies image and launcher integrity again before executing code.

A locally generated guest bundle is for controlled testing. Review component licenses and provide the corresponding sources and build material before any redistribution.
