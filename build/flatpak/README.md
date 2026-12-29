# LocalGPT on Flatpak

**Development recipe.** The manifest in this directory is input to PowerShell and the native Flatpak CLI. It describes a self-contained Linux payload. It is not a Flathub submission. Neither the full bundle nor an installed update has passed acceptance.

## Verify the builder

Use PowerShell 7 on Linux. The build reuses the installed Freedesktop Platform 25.08 for both the build base and runtime because the payload is already compiled. The normal .NET, documentation, package and licensing prerequisites still apply.

```powershell
pwsh -NoProfile -File ./build/Assert-Flatpak.ps1
pwsh -NoProfile -File ./build/flatpak/Build-Flatpak.ps1 -Rid linux-x64 -CheckHost
```

For an approved final build from verified main, add `-Runtime linux-x64 -IncludeFlatpak` to `Build-Release.ps1`. Use `-Runtime all` on x86_64 Linux to include both architectures in one version folder. A native builder can package its own architecture. An x86_64 Linux host can also package `linux-arm64` without executing ARM code. The preflight requires the exact target runtime. RPM and AppImage have separate tool requirements. Request both with `-RequireOptionalNativePackages`. Flatpak remains opt-in. The [release notes](../../RELEASE.md) cover Arch and distribution install tests.

For ARM64, install the matching runtime and check the builder first.

```sh
flatpak install --arch=aarch64 --no-related flathub org.freedesktop.Platform//25.08
pwsh -NoProfile -File ./build/flatpak/Build-Flatpak.ps1 -Rid linux-arm64 -CheckHost
```

On SteamOS use a development Distrobox with the repository and output visible at the same absolute paths on both sides. Use the box's RPM, AppImage and AppStream tools. Expose host Flatpak as a command named `flatpak` via `distrobox-host-exec` and check its runtime list first. This shares the host installation and does not emulate another CPU. Test installation and launch on hardware matching the target.

The native packager finishes Flatpak last, consuming its existing temporary payload. It checks the ELF architecture and executable bit, adds the launcher, desktop file, AppStream metadata, icon, license and notices, and exports branch `stable`. It refuses to overwrite a loose Flatpak. Release checksums and runtime resumption include the selected package. Keep the prior verified artifacts.

## Acceptance procedure

Verify the release provenance, then run `sha256sum --check SHA256SUMS.txt` from the complete version directory. Confirm the application ID, architecture, expected version, runtime and permission list before installation. Use a user-accessible copy of the matching platform in advance for offline installs. A [single-file bundle](https://docs.flatpak.org/en/latest/single-file-bundles.html) does not include that runtime.

Stop the existing instance before switching launchers. Confirm that the intended host data folder is `~/.local/share/LocalGPT`. The launcher requires a writable, user-owned mount at that exact location and rejects custom host data roots. It leaves the host profile in place. The only requested privileges are network, DRI, KVM and that specific folder. The browser remains a separate application. Do not grant the whole home directory, unrestricted host commands or a host installation service.

- Install the reviewed bundle with `flatpak install --user --bundle ./LocalGPT-VERSION-linux-x64-full.flatpak`. Replace VERSION with the verified product version.
- Inspect `flatpak info --user --show-permissions io.github.Michi0403.LocalGPT`. Run `flatpak run io.github.Michi0403.LocalGPT` from a terminal. Confirm the actual storage layout and loopback address, then test KDE, Steam, browser handoff and second launch.
- There is no update remote in this recipe. For a reviewed replacement or repair, stop the app and use `flatpak install --user --reinstall --bundle` with the verified local bundle. Check compatibility of existing data before any rollback to an older bundle. Never roll back a database by replacing it.
- Uninstall only the approved package with `flatpak uninstall --user io.github.Michi0403.LocalGPT`. Keep application data and verify the host profile remains intact.

For Hyperlight, confirm the platform exposes /dev/kvm to your account. The manifest requests only the KVM device class for virtualization. Use **Install → Hyperlight micro-VM → Test Hyperlight**. The Linux x64 package carries the AMD64 guests for both AMD and Intel x86-64 hosts. CPU virtualization does not add GPU access inside a guest. To run without KVM, use `flatpak run --nodevice=kvm io.github.Michi0403.LocalGPT`. The app should show the missing capability and keep ordinary chat available.

Test portal file access, removable media, audio, video, device acceleration and developer tools inside the actual sandbox before release. See the [Flatpak command reference](https://docs.flatpak.org/en/latest/flatpak-command-reference.html) and [sandbox permissions](https://docs.flatpak.org/en/latest/sandbox-permissions.html).
