# LocalGPT 9.2.0 on Steam Deck

Testing Codex with user permission • 28 December 2026 • Development acceptance remains open.

## Test environment

- Valve Jupiter, AMD Custom APU 0405, SteamOS 3.9.10 build 20261217.1, x86-64. KDE Wayland reported 1280 × 800 at scale 1 on an 800 × 1280 60 Hz panel. Steam, PipeWire, PulseAudio compatibility, WirePlumber, the desktop portal and KDE portal were active. Gamescope was installed. No physical input was synthesized.
- About 14.5 GiB system memory. The amdgpu device reported 1 GiB VRAM and 8 GiB GTT. Budget against shared memory, without summing these numbers. Roughly 770 GiB free after provisioning.
- Existing main checkouts. LocalGPT 9.2.0 `184492abc6f545a73f32899211feeeb58a4d0c1b` and PublisherStudio 5.4.2 `6144b57dbd872461a9afd1b0866f889ff9bc8e3d`. Wire protocol 2.1.1 and release packaging helper 1.1.3. Earlier runs are labeled separately.
- User-installed SDK 10.0.405, .NET and ASP.NET Core 10.0.16, PowerShell 7.6.11. The documentation cache provided DocFX 2.78.5, Node 22.23.2 and Chromium headless shell 145. Both repositories used the existing shared LocalGPT build cache, a single ignored QA directory per checkout and the current developer profile. Do not copy a database, create a substitute profile or expose credentials.
- Desktop Mode tests used the in-app browser with mouse and keyboard commands. A browser viewport override checks layout only. No dock, touch keyboard state, pen, language switch, accessibility scaling or physical input equivalence was established. The counts below are for named scenarios. A complete inventory of all reachable controls, states and input methods is still missing.

## Reproduction and build results

Build LocalGPT first in its existing checkout. Use that checkout for both the dependency cache and PublisherStudio's shared contracts. Open a shell with the SDK, PowerShell and user tools on PATH. Set the cache and browser paths to the configured build storage. The final runs used the platform browser lookup, with no executable override. The standard Chromium binary timed out during initial print trials. The installed headless shell completed the workload.

```powershell
$env:FUTURE2_DOCUMENTATION_BROWSER_PDF_CHUNK_PAGES = '32'
pwsh -NoLogo -NoProfile -File ./Build-LocalDevelopment.ps1
pwsh -NoLogo -NoProfile -File ./build/Test-StorageFolders.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-CrossPlatformBoundaries.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-OneWireArchitecture.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-PowerShellCompatibility.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-Flatpak.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-ControllerWheel.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-CompanionInstall.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-ModelTrainingContract.ps1
pwsh -NoLogo -NoProfile -File ./build/Assert-NutsContribution.ps1 -SelfTest
pwsh -NoLogo -NoProfile -File ./build/Assert-PublicSiteAdvice.ps1
```

The full development build passed in 1,542.53 seconds. Peak process RSS was 2,584,356 KiB. The compiler reported CS0618 for the obsolete DxAIChat.IncludeFunctionCallInfo member. The HTML check counted 2,280 pages including 2,226 API pages. Printing 2,273 source pages in 72 batches and merging with front matter produced a PDF with 5,950 page dictionaries and 173,917,891 bytes, SHA-256 `e81a5d173e12e18b0032be2207325acf8422328aabcc731f6bb1fce8b3cda754`.

The standalone checks above passed. The public advice check covered 225 configurations and 35 roles. The Companion installation check is narrower than Assert-Companion. Test-InstallerReleaseArchives and full Companion checks were excluded where they require temporary installations or copied state. To reproduce the separate Companion preview, build its client project with Debug, DebugType=None, DebugSymbols=false and StaticWebAssetsFingerprintContent=false. Use the published worker and verify the import map against the asset manifest before testing offline.

Compare elapsed times only under similar contention and cache conditions. The tool reports peak process RSS. Total memory across child processes was not measured. Both QA directories were empty after cleanup with 769 GiB available. The builds regenerated the tracked Pages ZIPs. These local generated files were left unstaged. The reports and their links were added after the tested product revisions.

## Permanent profile and setup

The owner approved first use of the default XDG LocalGPT profile and its localgpt-memory.db. Check `runtime/path-layout.json`, any configured database override, and the startup address before connecting. The application automatically wrote one compatibility backup during initial startup. It was preserved and never used as a test database. Both local Git identities were configured. The GitHub CLI was installed with repository-scoped HTTPS credential helpers. Sign-in remains private to the owner.

| Control or scenario | Outcome | State |
| --- | --- | --- |
| First launch, Storage and setup guide | Profile path matched startup configuration. The Linux checklist displayed .NET, PowerShell, GitHub CLI and Flatpak. | Passed |
| Model providers | Existing Ollama 0.40.16 exposed 11 local manifests. Saved four LAN addresses through Install. Three returned lists of 61, 65 and 110 models. The alternate Mac address timed out. | Passed for registration, failed for one live query |
| Existing Ollama listener | Setup disabled process changes where local ownership could not be established. The separate provider panel still displayed a save and restart action. No external service was restarted or reconfigured. | Untested for management |
| Python Toolchains | Linked Python 3.12.16 and its library, created the managed environment, installed core, image, speech and adapter tools, checked package consistency and re-probed Python.NET after restarting. | Passed |
| Training Studio | Opened NUTS, LoRA and GRAFT views. No full NUTS, media adapter or GRAFT training run. | Passed for navigation |
| 1-Wire Security | Created the host identity using the UI. PublisherStudio found its local beacon and an explicitly limited transport request was reviewed. Capability negotiation did not complete without reciprocal trust. | Blocked |
| Companion install | Owner confirmed native installation on Edge. Public client reached pairing. All 165 manifest entries matched their hashes and all 24 shared assets were reachable. | Passed for installation and online startup |
| Development Companion | A debug import map first requested module aliases absent from its cache. Built with stable public-style module names and no PDB references. Verified 279 client and 24 shared assets, the reload notice, install fallback, offline status, repair and narrow layout. Stopped the loopback preview, reloaded and opened the install options offline. | Passed in the in-app browser |
| Edge offline, Firefox desktop shortcut and phone | Native Edge and Firefox interfaces were unavailable to browser automation. Local companion changes have not been deployed to the public site. | Untested |
| Gamepad navigation | The wheel's source contracts passed. The PublisherStudio event harness also passed against the LocalGPT implementation in memory, changing just the source path and extraction boundary. No physical button, remap, touch or multi-controller pass. | Untested on hardware |

The in-app browser tested Setup at a 1280 × 800 override and a narrow view. Companion at 640 × 620 reported 625 CSS pixels of available and scroll width. The named checks cover startup, install and model workflows. Chat composition, team selectors, approvals, calendar, console and path chooser variants still need a full inventory.

### Scope of the browser checks

The ten rows above describe scenarios. A smaller reproducible control set includes Setup guide, Linux and Steam Deck setup, Model providers, Python Toolchains, Local AI runtimes, the NUTS, LoRA and GRAFT views, Companion install options and offline repair. Desktop Mode browser automation exercised 10/10 of those entries by mixed pointer and keyboard. Dedicated touch, physical controller and Gaming Mode runs covered 0/10 each. Independent keyboard-only and pointer-only passes are outstanding. These counts exclude unenumerated controls.

Reopen **Install → Setup guide** after refreshing providers. The reviewed UI showed 82 vision routes and 28 coding routes. Structured output, image generation, audio transcription, speech synthesis and video generation each showed no matching route. `InitialSetupModelRoleGuide.UpdateCoverage` uses provider model references and optional benchmark evidence. Installing files or exercising a Python bridge separately cannot prove a usable provider route. Recheck each missing role from the consuming editor after pairing, including approval and cancellation. The existing external Ollama listener still needs independent install, repair, managed restart and removal tests. Its network binding was unchanged.

## Local model evidence

- Ollama vision inference on a generated text card returned the expected text exactly using gemma3:4b Q4_K_M at context 2048. One run took 17.191 s including 8.395 s load, 7 output tokens at 21.90 tokens/s. Ollama reported GPU placement and 2,904,503,090 allocated bytes. This is inference evidence only.
- Through the installed Python bridge with offline weights, Whisper Base matched 5/5 target terms in synthetic speech in 4.87 s. Tiny matched 3/5 in 5.35 s. This is a limited keyword check.
- SD-Turbo on CPU produced a nonuniform 256 × 256 PNG in 21.17 s including import, with one step, guidance 0 and seed 1234. Peak process RSS was 5,383,704 KiB.
- [Real CPU LoRA measurement](VALIDATION-20261228-STEAMOS-CPU-LORA.md) records the data split, hashes and settings. Held-out loss improved from 5.503 to 5.202 but greedy responses scored 0/4 exact before and after. The operator ran the repository trainer directly and kept the weights local. AMD GPU training, other vendors, distributed training and all-model coverage remain untested.

The release Council template now limits automated work to read-only inventory. Peer participation, approval, hardware dispatch, version edits, quality gates and collection of verified signed builds still require end-to-end implementation and testing. An Ollama endpoint is not a trusted 1-Wire peer.

## PDF measurement

For a repeatable comparison, use the same 32 ordered API inputs starting at zero-based index 100 in the generated site. Call the existing HTML print preparation and browser PDF functions in `build/Build-Documentation.ps1` without front matter. Print consecutive groups of the chosen size with the cached headless shell. Join each run with the existing `pdf-merge` helper. This was one trial per size, before the ordered-list optimization. Input counts differ from the final number of physical PDF pages.

| Source pages per batch | Batches | Prepare and print | Merge | PDF pages | Bytes |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 8 | 4 | 50.20 s | 0.87 s | 86 | 2,814,040 |
| 16 | 2 | 25.12 s | 0.70 s | 85 | 2,636,305 |
| 32 | 1 | 14.06 s | 0.75 s | 85 | 2,545,867 |

**Use 32 input pages per batch on this Deck.** Set `$env:FUTURE2_DOCUMENTATION_BROWSER_PDF_CHUNK_PAGES = '32'` for the build shell. Keep 16 as a fallback and 8 for tighter memory budgets. The machine defaults are unchanged. This trial establishes a working size. The upper limit is unknown. Page breaks varied with batching. Structural and size checks do not prove every printed page is visually correct.

## Distribution status

| Route | State | Evidence |
| --- | --- | --- |
| Developer web app and installer | Built only for installer | Developer app ran on the permanent host profile. No release install. User KDE launcher and process checks passed. Cold start from the menu is untested. |
| Native Flatpak | Passed for metadata, untested for packages | Flatpak 1.18.4 initialized and finished empty x86-64 metadata with Freedesktop Platform 25.08. The SDK and flatpak-builder are absent. Host, shell syntax, desktop file and offline AppStream checks passed. AppStream reports no content rating. arm64 metadata validated statically. |
| TAR.GZ and DEB | Untested | Required by existing Linux release logic. No production artifacts created. |
| RPM | Passed for builder discovery, packages untested | Private rpmbuild 6.0.1 reported x86_64 Linux in both the development shell and SteamOS. Build scripts select x86_64 or aarch64. The RPM spec, dependencies, desktop integration and installation still require testing. |
| AppImage | Passed for builder startup, packages untested | Host FUSE mounted appimagetool build 370. The development shell could not find a working fusermount. Setting `APPIMAGE_EXTRACT_AND_RUN=1` for the process worked there. No container fallback used. |
| Arch, Snap, Nix, APK, Gentoo, XBPS | Untested | No new package, store submission or distribution-level acceptance. |
| Windows, macOS, arm64, other Linux distributions | Untested | Only parser and platform boundary tests ran on this Deck. |

Run `pwsh -NoProfile -File ./build/Assert-Flatpak.ps1` for the package lists and resume key. See the [native Flatpak recipe](../../build/flatpak/README.md) for permissions, install, repair, update, rollback and removal. Requested Flatpak, RPM and AppImage names are checked before accepting a resumed release. Test a real package only after an authorized build on verified main. Confirm the host storage report before allowing the first sandbox launch. Verify browser and portal handoff, exit, update and removal. No signing, push, submission or publishing was performed.

### Builder prerequisites on this Deck

- Add the user bin directory to the build shell PATH. Use `Get-Command pwsh, dotnet, rpmbuild, appimagetool, flatpak` and check tool versions before packaging. The OS base remained unchanged. Local developer launchers prefer Edge and also offer Firefox. Use the existing host profile and stop any other instance before testing an installed package.
- The [upstream appimagetool](https://github.com/AppImage/appimagetool/releases/tag/continuous) x86-64 asset at git revision 11d54c9 had SHA-256 `e8c1169c4af66c3184d7ee110713d4be04befe671fa358e2c1591ee840553b03`. Check the digest for the actual release before running an asset. The continuous release can change. Direct host execution avoids a temporary extraction. The fallback left a 36 MiB directory in QA, which was removed after inspection.
- The user-local rpmbuild wrapper restricts its library and macro paths to that process. The builder, helper scripts and library files came from Arch extra rpm-tools 6.0.1-2, rpm-sequoia 1.10.3-1, nettle3 3.10.2-2 and lua 5.5.1-1, checked against the installed package index SHA-256 values. No package install transaction or global loader adjustment was needed. Check `rpmbuild --showrc` and `rpmbuild --eval '%{_target_cpu} %{_target_os}'` on each builder.
- The SteamOS host has makepkg, Podman and a FUSE device. dpkg-deb was absent. Use the project's .NET packaging helper for DEB creation and inspect on a Debian-family host. Native Fedora, openSUSE, Ubuntu, Mint, Arch and Manjaro installation remain untested.

### Controller check in Edge

SteamOS exposed a virtual Xbox 360 pad with readable joystick and event nodes. Edge and Firefox Flatpaks both reported device access. No input stream was read and permissions were unchanged. In a focused app, choose a Steam Input gamepad layout, release the buttons, then press and release one face button. Check the [controller shortcuts](../../docs/index.md#controller-shortcuts). Tap Menu for context. Hold it for at least 360 ms and point up for mode or down for a button swap. Test Escape, loss of focus and reconnection. In PublisherStudio, open **Controls** to distinguish a gamepad event from a keyboard or pointer event. A detected virtual device alone does not establish that the browser received any buttons.

## Remaining hardware and cross-app checks

1. Use a Steam shortcut, check the loopback address and compare the path report with the established host profile. Check Gaming Mode with Steam Input both on and off, a second controller, a touchscreen and Steam + X. Repeat after suspend, restart and network change. Do not treat a mouse event from the trackpad as gamepad support.
2. Enroll each local identity privately using its own authenticator. Review public tickets in both directions. Check deny, expiry and revoke before granting specific actions. Repeat browser pairing on the phone with verified HTTPS and a fingerprint comparison.
3. Dictate a workbook request on the phone. Inspect approval handling on an occupied page, verify a new sheet with two rows and total 8, then open the returned XLSX on the original phone. Check late delivery and denial to other browsers. Cross-machine trust, remote jobs, collection, signing, uploading and applying updates remain unverified.
