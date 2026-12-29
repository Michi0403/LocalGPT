# SteamOS handoff for Codex · LocalGPT and PublisherStudio

Prepared 27 December 2026. This is one shared handoff for the two repositories. Paths are relative to the named checkout. In the platform table, `Services/` is relative to the corresponding application project.

## Start here

Use SteamOS as the primary Linux development and acceptance platform for **both** applications. Start on the physical handheld. Make the first complete journey work in Desktop Mode and Gaming Mode, then expand the package and feature matrix. Implement and verify fixes in the two existing checkouts. Return a per-platform report that another person can reproduce.

**First demonstration.** Install both apps as the normal user. Launch each from the desktop and a Steam non-Steam shortcut. Find the console, install or select a local model, connect the apps over 1-Wire, dictate a spreadsheet request from the official phone client, approve it and open the resulting XLSX on the phone. Repeat after suspend and resume. Do this on the built-in screen without a dock. The rest of the feature and control inventory still needs coverage.

**Evidence at handoff.** The owner installed both macOS releases successfully. The release files, including Linux DEBs and TAR archives for x64 and arm64, passed hash checks. The DEB launcher targets were inspected. Native Linux installation, SteamOS operation, Deck controls, Linux GPU acceleration and distribution compatibility remain **unverified**. This document contains no Linux pass results.

| Existing checkout | Published baseline | Signed build revision | Main at handoff |
|---|---|---|---|
| LocalGPT | [9.1.9 Bashful Beluga](https://github.com/Michi0403/LocalGPT/releases/tag/v9.1.9) | `e8247e73fdcaca356ac7b4e28396a1632c6337ea` | `961d6ec8f36c774ae23bcd7f262b410b9b9e7e59` |
| BlazorPublisher | [PublisherStudio 5.4.1 Shy Shrew](https://github.com/Michi0403/BlazorPublisher/releases/tag/v541) | `9807bf7401e3b6c628587bf313cd3c5ac60b6d66` | `0f09cf99e4f61ba140d94f6e74e3d086794a61bc` |

These are reference points. Preserve newer work. Both release documents still say “In development” at these revisions. The published tags freeze those versions.

## First SteamOS session

1. Read each checkout's current `AGENTS.md`. Establish root, branch, revision, full status, tags and upstream ancestry before changes. Work in place. Do not copy a checkout, reset changes or create worktrees. Before the first product edit, check project versions, tags, withdrawals and changelogs. If still current, the next candidates are **9.2.0** and **5.4.2**. Follow each version-opening procedure and choose unused animal names. Record PublisherStudio interaction checks and task-ledger status. Keep independent package and website versions separate.
2. Record actual device, OS channel/build, CPU architecture, desktop/session, compositor, screen pixels, scaling, available RAM, GPU/driver, storage mounts and free space. Check for Steam, browser, portals, PipeWire, Flatpak, PowerShell, .NET 10 SDK and ASP.NET runtime, Node, Python, FFmpeg and licensed build inputs. Announce the existing QA, cache and release paths and space estimate. Keep SteamOS's base image read-only. Use existing approved user tools. Identify missing prerequisites before installation.
3. Before testing, verify the owner's active profile and effective developer database on this host. Trace LocalGPT's `LocalGptApplicationDataPaths`, `localgpt-memory.db` and overrides in `src/LocalGPT/Program.ServiceRegistration.cs`. Trace `PublisherApplicationDataPaths` in `src/PublisherStudio.Web/Program.cs`, its configuration and `Configuration/path-layout.json`. Both check `XDG_DATA_HOME`. Check the effective paths again from Steam and inside each sandbox. A sandbox can silently create a second profile. Stop before data access if the target is unconfirmed or different. No substitute profile, database copy, migration, reset or imported Mac profile. Confirm any additional test machines with the owner.
4. Inspect the scripts and fixtures first. Some package builders use system temporary directories. LocalGPT's `tests/Test-InstallerReleaseArchives.ps1` simulates an installation in temp and PublisherStudio's `tests/NativeDelivery/Program.cs` creates an isolated directory. Resolve conflicts with the checkout and profile rules before running those paths. Keep authorized scratch output under the existing ignored `artifacts/qa`, reuse the dependency cache and clean only this session's temporary outputs in a finally block.
5. In each root, run the full development build on the combined revision and let every check finish. Build LocalGPT first. For PublisherStudio use its `-LocalGptRepository` argument if sibling discovery needs an explicit path. Confirm the resolved wire and packaging inputs. These were **2.1.1** and **1.1.3** respectively at handoff. Record the two tested revisions together after each round of fixes.

```sh
# Inspect each owner's checkout separately.
git rev-parse --show-toplevel
git status --short --branch --untracked-files=all
git rev-parse HEAD
git fetch origin main
git rev-list --left-right --count HEAD...origin/main
git tag --sort=-creatordate | head -12

# After the preflight, run in each repo and stop on any failure.
pwsh -NoLogo -NoProfile -File ./Build-LocalDevelopment.ps1
pwsh -NoLogo -NoProfile -File ./build/Test-StorageFolders.ps1
```

Check both `build/Assert-CrossPlatformBoundaries.ps1` and `build/Assert-OneWireArchitecture.ps1` results. LocalGPT also has `build/Assert-Companion.ps1` and `tests/OneWireInteraction`. PublisherStudio has `build/Assert-InstallerWorkflow.ps1`, `build/Assert-InstallerRuntimeOwnership.ps1` and `tests/static/Assert-ReleaseBundleCompleteness.ps1`. Inspect parameters and run relevant standalone checks outside the normal builds. Capture failures before changing code.

## Package and installation work

Use the same application payload and release ownership rules across formats. Both projects target .NET 10. Inspect both `Build-Release.ps1` files, `build/NativeReleasePackaging.ps1`, `build/RepositoryBuildStorage.Common.ps1` and LocalGPT's `src/LocalGPT.ReleasePackaging/Program.cs`. Native Linux already selects `linux-x64` and `linux-arm64` for `-Runtime all`. The WSL helpers serve Windows coordinators. SteamOS should build natively.

Current required Linux artifacts include TAR.GZ and DEB for both apps. LocalGPT also requires its application and setup ZIP pair. The scripts have optional RPM and AppImage paths. Inspect their prerequisites, failure handling and `-RequireOptionalNativePackages`. Check the release file lists, resume logic, notices, source fingerprints, tests and checksums for every new format. A skipped optional step cannot count as a delivered package.

| Priority | Deliver for **each** app | Verify on the named systems |
|---|---|---|
| 1 | Flatpak manifest, AppStream metadata, icon, desktop entry, per-user bundle and update path | Stock SteamOS, KDE Discover and command line. Test runtime acquisition, offline prerequisites, update and removal. Keep system partitions unchanged. |
| 1 | AppImage and portable self-contained TAR.GZ | SteamOS and conventional Linux. Exercise executable permissions, FUSE availability, a supported fallback, menu integration and Steam launch. |
| 2 | DEB with dependency metadata, desktop launcher and CLI | Debian, Ubuntu and Mint via APT. Inspect with dpkg tools, install with dependency resolution. |
| 2 | RPM packages with distribution-appropriate dependencies | Fedora and RHEL-compatible targets via DNF, RHEL where available, openSUSE Leap/Tumbleweed and SLES via Zypper. Test each family separately. |
| 2 | Arch PKGBUILD, metadata and installable `.pkg.tar.zst` | Arch and Manjaro via makepkg and pacman. Keep stock SteamOS on the per-user path. |
| 3 | Snap with declared interfaces, Nix derivation and further native recipes | Ubuntu with snapd, NixOS, Alpine APK, Gentoo Portage and Void XBPS. Check musl and native libraries before claiming Alpine support. Record unsupported targets and the exact missing dependencies. |

Build x86-64 first. Carry arm64 through the matrix wherever toolchains and runtimes support it. Record cross-built and natively exercised results separately. An Arch recipe, Flatpak bundle or Snap artifact does not imply store acceptance. Prepare install, update, repair, rollback and uninstall instructions for every delivered route. Repository or store submission, signing and public release require their own authorization.

For each package, provide a reproducible build recipe and a repeatable, non-installing inspection step. Verify the actual payload, dependencies, desktop entries, permissions, checksums and runtime identifiers before installing. Check installed package ownership afterwards. Use the existing release scripts as the production entry points. Keep developer validation outputs separate from release deliverables. When website promotion is authorized, check the Linux format list in `build/Sync-PublicSiteRelease.ps1`, both public catalogs and the website's installer selector. A version-only catalog refresh will miss new formats.

**Installer acceptance**

- Confirm the main executables are `LocalGPT` and `PublisherStudio.Web`. Existing DEBs should dispatch to `/opt/localgpt/LocalGPT` and `/opt/publisherstudio/PublisherStudio.Web`. The first Debian `--executable` is the app. Retain the regression check that a helper such as `hluk` cannot replace it. Verify architecture, execute bits, shared libraries, icons, quoting, argument forwarding, working directory, exit status and duplicate launches.
- Install from the actual package and open through the real launcher. Exercise upgrades from the released baseline, failed install recovery, low space, a path containing spaces and non-ASCII text, missing permissions and removable storage. Keep owner data, models, documents, trust and other apps intact. Test removal only on approved package installations. Package-manager-owned files must stay under that manager's control.
- For Flatpak, validate browser launch, loopback access, sandbox identities, file and directory portals, clipboard, audio, video, GPU and removable media. Verify a selected file can be reopened after restart with permission. Identify which process owns each path. Avoid blanket home access, unrestricted host commands or automatic elevation. If host-side installation needs a separate approved step, display it, return to the same setup screen and recheck the result.
- Preserve visible startup diagnostics and interactive console behavior. AppImage currently emits `Terminal=true`. Prove startup in Gaming Mode when no desktop terminal is present. Ensure the UI opens on the Deck, receives focus and stays attached to the Steam launch. Check browser handoff, second launch, shutdown, exit from Steam, restart, port conflicts, copied logs and cancellation of child processes.

## Platform and setup work

Extend the existing injected implementations first. Split out Linux behavior where Steam, Wayland, portals, service ownership or package managers require it. Keep shared Unix behavior and both other platforms working. Route decisions through the registered service interfaces. Maintain the architecture guards, logging, cancellation, approvals, localization, DevExpress layouts and documentation with each change.

| Start in | Investigate and prove |
|---|---|
| LocalGPT `src/LocalGPT/Program.ServiceRegistration.cs`, `Services/PlatformRuntimeServices.cs`, `Services/LocalConsolePlatformServices.cs`, `Services/HardwarePlatformProbeServices.cs` | Shared Unix runtime, shells, signals, sysfs/DRM and memory probes. Test actual GPU offload separately from device discovery. |
| LocalGPT `Services/OllamaPlatformServices.cs`, `Services/OllamaProcessService.cs`, `Services/AiProviderBootstrapService.cs`, `Services/LmStudioPlatformServices.cs`, `src/LocalGPTInstallerConsole/Program.cs` | Linux Ollama and LM Studio resolvers already exist. Setup currently tells Linux users to manage Ollama externally. Complete the guided install and management workflow, including an already running host service. |
| LocalGPT `Services/ToolchainDiscoveryService.cs`, `Services/PythonNetRuntimeCoordinator.cs`, `Services/PythonTaskOrchestrationService.cs` | Distinguish the self-contained app from optional SDK/runtime needs. Discover and guide .NET, Python, isolated Python environments, media tools, models and vendor-specific backends. Verify actual interpreter, executable and library compatibility. |
| PublisherStudio `src/PublisherStudio.Web/PublisherStudioServiceCollectionExtensions.cs`, `Services/PublisherPlatformRuntimeServices.cs`, `Services/Streaming` and `src/PublisherStudio.InstallerConsole/FfmpegProvisioner.cs` | V4L2 discovery and multiple FFmpeg package-manager routes exist. Unix global hotkeys and per-process loopback currently report unavailable. Evaluate consent-based desktop shortcuts and PipeWire capture on the actual compositor. Never quietly substitute whole-system audio. Keep Ollama ownership in LocalGPT. |

For each dependency, test missing, already installed, incompatible, download progress, cancel, interrupted transfer, repair, update, restart and removal of app-owned items. Show source, version, destination, disk cost and any privilege requirement before a change. Detect an existing service and its model directory before starting anything. Keep PATH differences between a shell, menu and Steam visible. Support Ollama pull, list, select, run, stop and confirmed removal of a test model. Verify local Whisper transcription, image generation, FFmpeg encoding, playback and export with small approved samples. Include unavailable-device and offline errors with recovery steps.

**Hardware profiles.** Test the stock Deck at its actual shared-memory budget. Treat a Ryzen AI Max+ 395 / Radeon 8060S handheld with 128 GB as a separate target when available. Record usable memory, model size, quantization, context, first response, tokens per second, peak memory and observed backend. Avoid double-counting shared RAM as VRAM. Check CPU fallback, AMD ROCm and Vulkan where supported, NVIDIA CUDA and Intel options on matching hardware. Test conservative model selection with headroom for both apps, the compositor and media buffers. A processor listed by a backend does not establish support for a particular OS and driver.

## Steam Deck screen and input acceptance

Inventory both apps' navigation, routes, ribbon commands, nested menus, overlays, context menus, grids, editors, setup dialogs, approval prompts and error states. Create one evidence row per control or shared control variant, including the state that enables it. Reconcile this list against what is actually reachable. Record the missing command when a flow is blocked.

- Use the **physical 1280 × 800 display** in Desktop and Gaming Mode. Repeat at 1280 × 720, with increased text/scaling, the keyboard open, and dock/undock. Record actual CSS viewport and scale. Exercise light and dark themes, English and German long labels. Check first paint, scroll, resize, modal stacking, clipped actions, focus return and responsive use of the available space.
- Complete each core flow using touch alone, then Steam Input without an external keyboard or mouse. Test trackpads, sticks, D-pad, A/B, bumpers, triggers, scrolling, secondary click, drag, text selection and controller back. Check keyboard navigation and a physical mouse separately. Verify prompts, folder names, save dialogs and MFA fields accept input, stay visible and dismiss correctly. Check **Steam + X** as a fallback. Document any mapping the user must apply.
- Include LocalGPT's model list, chat composer, Council and team selectors, console, approvals, calendar, install screens, Storage and path explorer. Include PublisherStudio's File menu, ribbon, canvas, drag handles, layer order, property panels, spreadsheet cells, formula bar, media timeline, capture, export and modal footers. Confirm zoom, undo/redo and return to the same document. Test standby, wake, Steam overlay, reconnection and browser focus changes.

## Cross-app acceptance runs

Use the owner's approved data and permissions. Keep MFA with the human. Use synthetic content and inspect previews before any consequential test. Use the existing HTTPS and 1-Wire approval flows. Do not weaken certificate checks, change firewall exposure, globally enable services or assume approval for a new machine.

1. **Local and paired.** Launch both Linux applications, connect through 1-Wire, verify identity and trust, reconnect after restart, exercise deny, expiry and revoke. Test the official [My LocalGPTs](https://localgptbymichi0403.legendarymichi.eu/companion/) client with a trusted host name, QR, fingerprint comparison, MFA and scoped grants. Test a network change and multiple saved hosts. Repeat Linux ↔ Windows and Linux ↔ macOS in both host roles when authorized and available.
2. **Voice to workbook.** Send a voice-only request with visible recording progress for a bird count of Robin 3 and Finch 5. Use Auto Council and XLSX. Verify the transcript drives the Spreadsheet Team. With an occupied test page, inspect both approvals, preserve the original page and create the workbook on a new page. Check the rows and a formula totaling 8. Open the downloaded XLSX from the originating phone chat, including late delivery. Recheck with the explicit team. A different browser or revoked grant must not retrieve it. With PublisherStudio offline, expect an actionable error and no phantom success.
3. **Beyond Excel.** Compare all registered cross-app operations and advertised capabilities with the released desktop workflows. Cover solo, Auto Council, explicit teams, permissions, Taco actions, pictures, video, voice, calendar proposals, document editing, media generation, streaming, export and returned files. Verify progress, denial, cancellation, timeout, retry without duplication, offline peers and reconnect. Keep remote write capabilities within their existing grants.
4. **Storage.** Open LocalGPT **Storage** and PublisherStudio **File → Storage**. Compare totals, large file types, subfolder filters, log metadata, previews and configured paths. Create a folder from each supported chooser, cancel, try a duplicate and check case sensitivity, links, read-only media and removal of an SD card. Reopen the result after restart. Preserve the active publication and the selected project path.

## Report and release boundary

Keep a sanitized record in the existing validation area. Use states **Passed**, **Failed**, **Blocked**, **Untested** and **Built only**. Never infer control coverage from compilation, a viewport simulation, a package listing or another distribution. State the number of tested controls over the inventory for each app, mode and input method.

| Revision pair · OS/build · device | Package and architecture | Mode · viewport · input | Control or scenario | Expected and observed result | State · evidence · next fix |
|---|---|---|---|---|---|
| Record per run | Include digest | Include keyboard state | Include prerequisites | Include recovered state | Redact private data |

Return the package inventory, installation instructions, dependency and GPU findings, unresolved gaps, regression checks, handbook updates and the next reproducible step. Keep private captures, prompts, keys, paths, database contents, licenses and weights out of Git. Do not close the Linux milestone while controls or parity cases remain untested. Final packaging follows successful development verification on clean integrated main through each existing `Build-Release.ps1` when explicitly requested. Preserve prior releases. This handoff grants no publication or signing authority.

## Primary references

- Valve's [desktop and Flatpak guidance](https://help.steampowered.com/en/faqs/view/671A-4453-E8D2-323C), [Deck specifications](https://www.steamdeck.com/en/tech) and [input and legibility guidance](https://partner.steamgames.com/doc/steamhardware/compat) inform the device tests. Record actual app results without claiming Valve certification.
- Flatpak's [build guide](https://docs.flatpak.org/en/latest/first-build.html), [sandbox permissions](https://docs.flatpak.org/en/latest/sandbox-permissions.html) and [single-file bundles](https://docs.flatpak.org/en/latest/single-file-bundles.html) cover packaging and access. A single bundle excludes runtime dependencies.
- Check [Debian policy](https://www.debian.org/doc/debian-policy/), [RPM specs](https://rpm.org/docs/latest/manual/spec.html), [Arch PKGBUILD](https://man.archlinux.org/man/PKGBUILD.5.en), [AppImage](https://docs.appimage.org/user-guide/run-appimages.html) and [Snap confinement](https://documentation.ubuntu.com/security/security-features/privilege-restriction/snap-confinement/) per target.
- Recheck [.NET on Linux](https://learn.microsoft.com/en-us/dotnet/core/install/linux), [Ollama on Linux](https://docs.ollama.com/linux), [Ollama hardware support](https://docs.ollama.com/gpu) and [AMD Ryzen AI Max+ 395](https://www.amd.com/en/products/processors/laptop/ryzen/ai-300-series/amd-ryzen-ai-max-plus-395.html) against the installed versions.
