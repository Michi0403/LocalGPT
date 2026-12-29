# LocalGPT 9.2.0 · Diffident Dunnart

**In development.**

- Added an optional `-SkipLinux` switch for coordinated releases with a separate native Linux builder. The default target set is unchanged.
- Publish portable DocFX metadata in bundled help and on GitHub Pages. Omit external cache locations from the published paths.
- Publish all release targets with the same 1-Wire NuGet, verify the DLL and installer archives, and share the checked package with PublisherStudio and other build hosts.
- Build Linux x64 and ARM64 packages together on x64, including optional Flatpaks and native Arch pacman packages. Check Debian, Ubuntu, Fedora and Arch installs with rootless Podman on matching hardware.
- Repack DEBs with native dpkg-deb to avoid unsupported PAX headers while retaining LocalGPT.ReleasePackaging 1.1.3.
- Declare runtime dependencies for clean installs. Preserve .NET binaries during RPM packaging and keep legacy tracing optional.
- Included reviewed OARS 1.1 content attributes in Linux AppStream metadata for Flatpak and AppImage.
- Fixed Flatpak validation of hidden Linux staging folders. Include application metadata and consistent access permissions in AppImages.
- Added separate project choices for remote Git synchronization and GitHub release planning. Both default off. The revision checklist, Tacogent and the Configuration Steward share guidance for approved work on compatible machines. Project choices do not execute commands.
- Preserve executable permissions for the Debian dependency check and use RPM v4 for older readers. Added a local Linux checksum and GitHub release comparison script for both apps.
- Documented strict Linux package builds, the Mac handoff and AppImage generation on Linux builders without FUSE.
- Distinguished sound effects from spoken text. Added an explicit local Linux reader and host labels to the calendar model picker.
- Added Y mode switching, Menu context actions, Linux D-pad axes, keyboard navigation and configurable stick shortcuts. Hold RT and move in cursor mode to scratch for help.
- Companion accepts F9, desktop arrow keys and raw Linux D-pad directions for focus. Unmapped buttons cannot activate requests.
- Added movable, collapsible approval and terminal shortcuts. Layout Studio stores the corner and startup mode in the profile database.
- Wrapped long preview paths, counted existing passages and added separate, revocable Council decisions for reviewed GitHub selections. Calendar activities now accept individual raw GitHub articles and offer text-only single-model planning.
- Verified all eight linux-x64 Hyperlight guests, the WASI starter and network denial on AMD KVM. Added the dedicated KVM permission to the Linux Flatpak manifest.
- Added GitHub CLI package verification, PATH review and a same-user Linux Ollama download check. Process controls still require verified ownership.
- Added user-enabled ChatGPT Plan and Claude text routes for Chat and Councils. Live account tests remain open.
- Added PowerShell and Microsoft Learn source presets, a tutorial follow-up and editable PowerShell drafts from reviewed command cards. Saved browser models can help select a card.
- Added keyboard, touch and standard controller actions in Companion and project and regex review steps for the build Council.

- **Partial** — Prepare per-user installation and guided Linux setup on SteamOS. Native acceptance is pending.

- Shared the Linux user folder resolver between setup and the application. New profile directories are private.
- Added a Linux x64 VITS speech profile, an offline pronunciation check for phoneme-based VITS models and the Whisper dependency for the reviewed PyTorch 2.11 CPU wheel. Installed model cards retain their accessible identity when a new model arrives.
- In cursor mode the D-pad jumps between controls and the left stick points freely. A brief paw shows pointer presses and mapped controller buttons, with a still version for reduced motion.
- Added contextual controller actions, directional focus, mapped button prompts, a touch and keyboard wheel and six localized label sets. The controller PowerShell guard checks the shell and routing contract.
- Include installed local media models alongside provider coverage, list Linux package tools and check listener ownership before saving Ollama restart settings.
- Added a Menu wheel for focus, mode changes and per-controller button swaps. Run `pwsh -File build/Assert-ControllerWheel.ps1` for source checks. Physical input tests remain open.
- Inspect Linux developer tools from Setup, including commands outside the launcher PATH. Check the user Ollama model directory and discover service stores separately. An unknown listener without same-user evidence provides inventory status only.
- Reuse ordered handbook pages for print batches and validate repeated Linux link targets once per pass.
- Added a Linux x64 CPU profile with an isolated PyTorch tensor probe, plus Python 3.12 setup instructions.
- Made the Linux checklist available in the Setup guide and added GitHub CLI and Flatpak checks. Disable process controls for external Linux Ollama listeners.
- Restricted the release Council template's automatic steps to read-only inventory. Build and delivery still require review.
- Recorded the [Steam Deck CPU adapter measurement](../validation/VALIDATION-20261228-STEAMOS-CPU-LORA.md) with its held-out answer checks and added Firefox guidance to Companion.
- Add an optional native Flatpak bundle and verify requested Linux package names on resume. Package installation and updates remain untested.
- Show Companion installation options, check the offline workspace and repair missing static files without caching host traffic.
- Recorded [SteamOS build, setup and model checks](../validation/VALIDATION-20261228-STEAMOS.md). The development build passed at 32 source pages per PDF batch. Provider coverage, pairing, hands-on input and package installation remain open.
