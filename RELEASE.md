# LocalGPT 9.2.2 · Bashful Bilby

**In development.** [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.2.2.md)

Guide model selection inside each provider tab and carry supported reasoning settings into Chat, benchmarks and Council presets.

**From the release lab**

> We tried to end the world. We put Codex at the controls of LocalGPT, with ChatGPT inside, a whole Council, the internet and Hugging Face within reach. Surprisingly, nobody ended up in the Matrix. Or the transition was so gentle I didn’t notice.

Council membership alone grants no extra tool permissions.

## LocalGPT 9.2.1 · Timorous Tamarin

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.2.1) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.2.1.md)

Separate optional Hyperlight toolchains from the app and make third-party terms visible during setup.

## LocalGPT 9.2.0 · Diffident Dunnart

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.2.0) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.2.0.md)

Prepare per-user installation and guided Linux setup on SteamOS. See the [native Linux Flatpak recipe](build/flatpak/README.md) for the opt-in packaging checks.

### Shared 1-Wire release package

Build LocalGPT first. A successful release writes the checked `LocalGPT.WireProtocolVersion.2.1.1.nupkg` to the version folder and to `packages/release` in the LocalGPT checkout. This handoff survives development builds. PublisherStudio finds it through `-LocalGptRepository`, `LOCALGPT_REPOSITORY` or the sibling LocalGPT checkout.

For coordinated Windows, macOS and Linux builds, transfer that file once and read its SHA-256 from the trusted LocalGPT `SHA256SUMS.txt`. Add both arguments to each host's release command. PowerShell example for a fresh output root on a receiving host

```powershell
$wire = Read-Host 'Path to the LocalGPT 1-Wire NuGet package'
$pin = Read-Host 'SHA-256 from the LocalGPT release manifest'
./Build-Release.ps1 -Runtime all -ReleaseOutputRoot ./artifacts/release/coordinated -WireProtocolPackagePath $wire -WireProtocolPackageSha256 $pin
```

WSL receives the parent package and digest automatically. Each release verifies NuGet's restored archive and the published DLL, checks the portable app and setup ZIPs where produced, and binds build resumption to those bytes. Choose a new release root for a different package. Run `pwsh -NoProfile -File ./build/Assert-WireProtocolPackage.ps1` for offline regression checks.

The default LocalGPT release packs the protocol once and uses the same NuGet for every runtime. The GitHub verification workflow passes the Linux package and digest to the Windows and macOS jobs.

### Linux x64 and ARM64 builds and Mac handoff

The default Mac build includes macOS, Windows and Linux. When a native Linux builder is responsible for both Linux architectures, run `./Build-Release.ps1 -Runtime all -SkipLinux` on the Mac. This produces the two Mac and three Windows targets, including their webserver packages. On Windows the same switch leaves the Windows targets and skips WSL. Use separate output roots for different target sets. The switch rejects explicit runtime selections and required Linux steps.

Transfer the Mac bundle's 1-Wire package and its verified SHA-256 to the Deck. Supply both `-WireProtocolPackagePath` and `-WireProtocolPackageSha256` to the Linux command below. Verify both inventories before merging downloads. Keep each builder's checksum manifest separate until reconciling the final file list.

Run on the Deck from the same reviewed main commit as the Mac, after the local development build. Keep the existing Mac signing and notarization workflow on macOS. Use an empty release root for a new revision.

```powershell
pwsh -NoProfile -File ./Build-Release.ps1 -Runtime linux-x64 -IncludeFlatpak -RequireOptionalNativePackages -ReleaseOutputRoot ./artifacts/release
```

Every new DEB needs native `dpkg-deb` to repack the validated payload. Install `dpkg` in the Linux builder or use Homebrew `dpkg` on macOS. On Windows prefer the WSL Linux builder. The shared 1.1.3 tool supplies the metadata and launcher checks. Its intermediate PAX archive is unsuitable for installation.

For both architectures in one version folder, install the two Freedesktop runtimes as described in the [Flatpak recipe](build/flatpak/README.md). Run this command on x86_64 Linux with a fresh output root.

```powershell
pwsh -NoProfile -File ./Build-Release.ps1 -Runtime all -IncludeFlatpak -RequireOptionalNativePackages -ArchPackage Require -LinuxPackageTests Require -ReleaseOutputRoot ./artifacts/release/linux
```

Use `-Runtime linux-arm64` to build only that target. Use separate output roots for separate invocations. Verify the manifest in `artifacts/release/linux/9.2.0` for the combined run. Inspect each architecture separately before handoff.

On Linux, `-ArchPackage Auto` adds pacman archives on a non-root builder with makepkg, fakeroot, bsdtar, pacman and zstd. Install Arch's base-devel group in the development distribution. Runtime dependencies are resolved on the target. Review makepkg's standard `.BUILDINFO` for builder paths and package inventory before publication. Keep the SteamOS base unchanged.

For repeatable install checks cache the official images using rootless Podman on the host. Refresh deliberately before releases. The script uses `distrobox-host-exec` for host Podman when available. Ensure release paths are shared at the same absolute location.

```sh
podman pull docker.io/library/debian:trixie-slim
podman pull docker.io/library/ubuntu:24.04
podman pull registry.fedoraproject.org/fedora:44
podman pull docker.io/library/archlinux:latest
```

On fresh and resumed Linux bundles, `-LinuxPackageTests Auto` checks available formats and reports missing prerequisites. Use `Require` for all four distributions. Use `Off` on either setting to opt out. Each disposable container receives one read-only package. Native checks download dependencies from the distribution, install, compare the launcher binary with the ZIP, check runtime linkage and uninstall. Cross-target checks run offline and verify package metadata and the ZIP's ELF header. Test native installation and application startup separately on a matching CPU. The checks never launch the apps or mount a profile. Rerun a single target with `pwsh -NoProfile -File ./build/Test-LinuxPackages.ps1 -VersionDirectory ./artifacts/release/linux/9.2.0 -Runtime linux-x64`.

The strict build requires the application ZIP, setup ZIP, tar.gz, DEB, RPM, AppImage and Flatpak. Check `sha256sum --check SHA256SUMS.txt` inside `artifacts/release/9.2.0`. Record the commit, runtime and version alongside the checksums. Compare the release tag with that commit and review the existing GitHub asset names and digests before proposing missing Linux files. Preserve Mac signatures and shared files. Reconcile checksums with the release owner. A build does not authorize an upload or replacement.

From this repository, check either product's strict version folder before handoff. Select the corresponding repository and tag explicitly. Substitute the actual directory, repository and reviewed tag. Do the remote step only for a project that has opted in and after user approval.

```powershell
$bundle = './artifacts/release/9.2.0'
./build/Compare-LinuxRelease.ps1 -Product LocalGPT -VersionDirectory $bundle

# Optional read-only comparison after the Mac release exists
$inventory = gh release view TAG -R OWNER/REPO --json tagName,isDraft,isImmutable,assets
if ($LASTEXITCODE -ne 0) { throw 'Cannot read the selected release.' }
./build/Compare-LinuxRelease.ps1 -Product LocalGPT -VersionDirectory $bundle -ExpectedTag TAG -GitHubReleaseJson ($inventory -join [Environment]::NewLine)
```

For PublisherStudio use `-Product PublisherStudio` and its version folder. Pass `-Runtime linux-arm64` for the second architecture. The check verifies the entire local manifest, then reports Linux assets and the shared 1-Wire package. Pass `-WireProtocolPackageSha256 $pin` to check both products against the coordinator’s package before comparing remote assets. Missing files need review. A conflict, missing digest or missing file on an immutable release blocks the comparison. Verify the tag commit separately. Do not send signed or shared assets twice.

## LocalGPT 9.1.9 · Bashful Beluga

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.1.9) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.9.md)

Show local storage and generated files in the application and create a folder from the existing local path explorer.

## LocalGPT 9.1.8 · Timid Tern

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.1.8) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.8.md)

Route mobile workbook requests through Auto Council and verify file delivery to the paired browser.

## LocalGPT 9.1.7 · Tentative Tapir

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.1.7) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.7.md)

Keep the same HTTPS name for a paired computer when its private IP address changes.

## LocalGPT 9.1.6 · Wary Walrus

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.1.6) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.6.md)

Use a paired browser for voice prompts, Council work and file delivery with permissions chosen on the host.

## LocalGPT 9.1.5 · Hesitant Hedgehog

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.1.5) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.5.md)

Review a browser pairing request after switching apps or coming back the next day. Enter MFA on the host when you are ready.

## LocalGPT 9.1.4 · Reluctant Redshank

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.1.4) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.4.md)

Transfer a verified public LAN certificate from the LocalGPT host to a phone, tablet or second computer before pairing.

## LocalGPT 9.1.3 · Irrelevant Zebra

[Published release](https://github.com/Michi0403/LocalGPT/releases/tag/v9.1.3) · [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.3.md)

LocalGPT 9.1.3 moves browser pairing into the 1-Wire Security menu and adds private LAN certificate setup. Both Debian packages now launch LocalGPT.

## LocalGPT 9.1.2 · Clueless Coati

[Local build notes](maintenance/changelogs/CHANGELOG-v9.1.2.md). Withhold both 9.1.2 Debian packages. Their launcher selects the Hyperlight helper and LocalGPT lacks execute permission. Use the matching Linux TAR archive.

### Public site handoff

LocalGPT.Public 1.7.2 accompanies LocalGPT 9.1.2. Check the shared setup guide in both Peanut and Taco before deployment.

Starting with 9.1.2 the final bundle also includes one optional `LocalGPT-WebServer-<version>-<rid>.zip` per selected runtime. Upload these alongside the app packages and checksums. They require the ASP.NET Core 10 runtime. They include the compiled browser client and the public catalog available at build time. They exclude the operator configuration, credentials and download cache. Desktop installers remain independent. Run `pwsh -File build/Publish-CommunityWebServer.ps1 -Runtime osx-arm64` to validate a Mac webserver publish without creating release archives.

During every GitHub upload, run `pwsh -File build/Sync-PublicSiteRelease.ps1`. Confirm that the public catalogs still match both stable releases while new assets are in draft. Do not copy draft links into the public site.

After publication run the same command with `-Product LocalGPT -Update -Codename "..." -Announcement "..." -Change "..."` using the reviewed release copy. Use `-Product PublisherStudio` for the partner application. Review and commit the catalog changes. Build and verify the shared site with its existing project and package tool. Deploy it to the active LocalGPT subdomain with the operator settings, download mirrors and existing gallery preserved. Run `pwsh -File build/Sync-PublicSiteRelease.ps1 -VerifyLive` and verify Peanut setup before marking the release complete.

## LocalGPT 9.1.1 · Bumbling Bilby

**Released.** [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.1.md)

## LocalGPT 9.1.0 · Baffled Bandicoot

**Release candidate.** [Maintenance changes](maintenance/changelogs/CHANGELOG-v9.1.0.md)

## LocalGPT 9.0.9 · Dizzy Dormouse

**Release candidate** · [Latest published version](https://github.com/Michi0403/LocalGPT/releases/latest) · [9.0.9 changelog](maintenance/changelogs/CHANGELOG-v9.0.9.md)

Check the progress checklist for verified downloads, review a reply as a document, or save a local PDF. PublisherStudio delivery uses both applications’ approvals. Keep the target editor open while it renders and check the returned file in Chat.

This version also brings team recommendations, creature sprites, specialist reviews and a way to postpone unfinished Council meetings. Taco handles setup in the app. Peanut offers scratch help on the project website.

## LocalGPT 9.0.8 · Muddled Mink

Skipped after installed testing. No public installers were released.

[Latest published version](https://github.com/Michi0403/LocalGPT/releases/latest) · [9.0.8 changelog](maintenance/changelogs/CHANGELOG-v9.0.8.md)

Open **Install → AI providers → Ask Peanut** to plan a small set of Ollama models. Choose a reference machine, a parameter limit and the tasks you care about. Inspect the results, save the plan or copy the commands. The browser guide works without downloading a language model.

Use **Council fusion** to train a tool selector, compare measured combinations and create a signed text report. In **Council Teams**, let each member propose a creature or choose another local designer. You stay in control of which proposals to save and which tool requests to submit.

Try **Art School** for a poem, illustration, reading, short film or gallery website. Ask for the formats you want. The team keeps one shared draft, reviews it once and tracks each requested output.

## LocalGPT 9.0.7 · Stumbling Stoat

[Download the published version](https://github.com/Michi0403/LocalGPT/releases/latest) or [read the 9.0.7 changelog](maintenance/changelogs/CHANGELOG-v9.0.7.md).

Choose **Review with Taco** beside a chat message or open **Taco tools** to share an edited excerpt. The Armory follows your theme and glass setting. On Mac the installed app tries to keep the same local address so your browser can find its downloads again.

## First steps

Choose **Find teams for my models** in Install or Taco’s setup guide to review a suggested Council. Check the reference hardware and role results, then save only if the assignments suit your setup.

Choose **Reuse a creature** in Council fusion or Game Studio to preview an avatar, add it to an open draft or download its animation for another engine.

## 9.0.6 · Puzzled Platypus

[Download the published version](https://github.com/Michi0403/LocalGPT/releases/latest) or [read the 9.0.6 changelog](maintenance/changelogs/CHANGELOG-v9.0.6.md).

## Build a tiny Council

Open **Install → Build a tiny llama.cpp Council**. Drag saved browser models onto a role or select them and choose **Add selected**. Design a team avatar, review its Armory prop and take two saved teams into the Kernel Creature Tournament. You review the moves before the game engine resolves each turn.

## Invite browser advisers to a live Council

Open **Install → Council fusion → Find live Councils**, match the source, team and run ID, then choose **Join this Council**. Leave the tab open. Advisers see only your separate note and, if you opt in, the previous suggestion. The next available member can review their replies. Human participation can stay off. Approval and MFA requirements still apply.

Scheduled results record whether advisers joined and how many suggestions reached a member. Browser suggestions never count as completed work. If the run finishes first, the host skips the suggestions.

## Compare expert handoffs

The Council results grid starts with bundled data. Choose **Check website for newer results** to refresh it. The ZERG replay compares saved answers and counts the extra checks needed for a second opinion. [See the benchmark method and limits](maintenance/validation/VALIDATION-20261218-SMALL-EXPERTS.md).

## Customize Taco’s Armory

Pull Taco’s prop and release over an icon to equip it. Open **Armory → Customize the pull wheel** to choose which icons appear in this browser.

## Previously released · 9.0.5 · Dazed Duckling

## .NET 10.0.16 and DevExpress 26.2.3

LocalGPT and its public website use DevExpress Blazor 26.2.3. The app, WebView wrapper and Windows setup use the updated .NET dependencies. The release uses .NET SDK 10.0.405. Version 9.0.4 was skipped.

## macOS installer correction

The Mac downloads from 9.0.3 should be avoided because the Mac installer could leave the application readable only by the system administrator. Installation could finish successfully even though the app would not open from Applications. Codex used a restrictive file creation mask during packaging and missed this in verification. This replacement uses the normal release environment and the same release scripts.

If you installed 9.0.3, quit LocalGPT and use the 9.0.5 installer for your Mac. Open LocalGPT from Applications. Keep your existing application data.

*The Undersuperiority Series*

## Browser helpers in 9.0.5

Choose a context window and reply length per model. Continue a cut-off reply, then inspect the token counts and the reason it stopped. In **Install → Training studio → Small councils**, assign saved GGUFs to tasks and review suggestions in Chat. Native model coverage estimates show where a specialist passed. They do not predict whether a router will choose the right specialist.

## Also included from 9.0.3

- **Taco Gent** keeps chat settings when you reopen the panel. Copy the visible conversation or save a TacoLogs snapshot in the current tab. In a running Council with human participation, select turns to draft a message, review it and decide whether to send it.
- **Meeting notifications** take you to the matching result. Follow the links to the saved chat, Council history or available files.
- **Taco’s Armory** opens from the companion or after a tug on the pool noodle. Try seven new props. Equipping one never grants tool permissions.
- **Projectors** walk through a saved architecture revision or an exported firmware wiring plan. Taco highlights the drawing as it explains the links. Missing evidence stays visible. Neither view runs code or writes to a board.
- **Conversation practice** adds 24 offline scenarios in Training studio. Compare responses to frustration and see why a different choice can help.
- **NUTS** retains answer evidence across restarts and checks that a LearnBase comparison still uses the approved revision.

## Ask Taco Gent for help

Load a browser model, then choose **Taco chat**. Taco speaks the reply in the bubble. Select **Include last turn** for a follow-up or invite the model as a Council adviser. **Taco tools** shows available tools and lets you review arguments before submitting a request. Sensitive calls still need approval.

Select a saved file to inspect it. Choose **Use in Taco** to switch browser models. Check the name above the question box before you start. Switching starts a fresh conversation and keeps your downloaded files. Larger files marked for native apps need a compatible runtime.

## Read Chat and the calendar against the night sky

The sky adds a subtle glow to text that follows the theme. Chat suggestions have a stronger background. The calendar leaves room for the side controls on a desktop and stacks its panels on narrow screens. Release builds now check that the styles for buttons, side controls and the calendar are present in each package.

## Check the model on your hardware

In **Install → Local AI runtimes**, probe the device before starting. If the embedded runtime cannot see the managed environment, choose **Run each media job in a separate process**, save and probe again. Open the installed model’s benchmark panel to try your own sample. In **Training studio**, compare recent measured results with opt-in hardware estimates and check imported knowledge separately.

## Make an editable gallery

Choose **Media runs → Ask the Council to build a gallery**. Pick local chat and image models. Review the proposed images, style and rendering settings. One approved batch saves each image as it finishes and builds a PublisherStudio publication. Preview the pages and menu locally before sharing.

## Plan a Council session

Open **Council calendar** and choose **New activity**. Use **Edit details** to select a team or a single model, set MCP access and choose the hardware settings you use in Chat. Each appointment starts fresh unless you choose a saved chat or the last successful run of the series. Add follow-ups for verified results such as an Excel benchmark report.

A yellow warning flags possible refusals and pending reviews. A red exclamation mark identifies missed starts, failures and uncertain outcomes. LocalGPT verifies a database write before dispatch and leaves missed or uncertain work for you to review.

Select an appointment and choose **Open saved conversation** to read its messages. The chat stays open while LocalGPT discovers providers and when you toggle the sidebar. If a Council action fails after a review, the appointment shows the failure. Opening the result never reruns the action.

## Build on Linux and macOS

Both PowerShell builds now explain how to register a missing DevExpress key without prompting. Run `pwsh ./Setup-DevExpressLicense.ps1` for guided user or protected build-host setup.

## Try Training studio in a fresh installation

Open **Install → Training studio → NUTS role assessment → Guided practice**. Run the EF Core example and see which rows remain visible when one filter is disabled. Next, enter **10** in the ACORN workbook. The checked copy shows **11** and your original still shows **10**. Both exercises work offline without downloading a model.

For a real model comparison, open the EF Core draft, review the questions and choose a model and hardware profile. Compare its answer before and after supplying the passage. Check tool calls separately. A correct answer alone doesn't prove the model can create and build a project.

## Give the Weaponized Taco a local model

Turn on the paw beside the theme brush and scratch a control for contextual help. You can now download a verified GGUF for the browser, manage files on the host and invite a local model to advise the Council. Advisers have no tool authority. Sending files to Hugging Face requires a separate review.

Open **Install → Model catalogs → Browser helper**. The catalog offers 15 browser candidates and 11 files marked **Desktop**. For a desktop file, choose **Download to this browser**, then **Save GGUF to disk** and open the file in a compatible desktop runtime. Taco's browser runtime accepts files up to 384 MiB. Check the [model downloads](https://localgptbymichi0403.legendarymichi.eu/training#taco-models) for sizes and checksums.

## Choose the sky behind your chat

Open **Themes → Starry sky** to change the tint or switch off the sky. Stars now drift independently, and a satellite passes above the chat controls. A normal reload picks up the new theme stylesheet even if your browser cached the old repeating pattern. The sky respects reduced motion and works with the scratch paw turned off.

## Read media and training results

Open [Image, video & audio](https://localgptbymichi0403.legendarymichi.eu/?coverage=media#models) and select a score to see the evidence for that model and system. A video can play correctly and still miss the requested motion. The [training results](https://localgptbymichi0403.legendarymichi.eu/training#training-results) show how the adapters performed on those tasks. These scores stay separate from the NUTS results.

## Pick up a review after an interruption

NUTS keeps the original scores and checks for prior dispatches before repeating work. The benchmark view shows the question beside the answer. Setup also reports Windows processor, RAM and dedicated GPU memory, and the Council team editors adapt to narrower screens.

## Keep multiline edits when you save

Data Management opens JSON fields in a multiline editor. Saving an untouched record reports that nothing changed. Reopen an edited record to check the complete value. Protected fields require another review whenever you change them.

[Calendar verification](maintenance/validation/VALIDATION-20261217-MAC-CALENDAR.md) · [Project website](https://localgptbymichi0403.legendarymichi.eu/) · [Changelog](maintenance/changelogs/CHANGELOG-v9.0.5.md) · [Guided checks](maintenance/validation/VALIDATION-20261217-TRAINING-STUDIO.md) · [Browser model checks](maintenance/validation/VALIDATION-20261217-MAC-MEOWREAL.md)

Michi0403 pioneered LocalGPT and its integration with PublisherStudio. This release text was written and contributed by Codex.

## Linux content rating review for 9.2.0

The included ASCII campaigns show stylized combat and attacks on fictional characters. This accounts for moderate fantasy violence. Shared project work and paired devices support interaction without a public chat room. Conversations with a model are separate from human messaging. This accounts for mild social chat. Optional online providers can receive identifiable account information and user submissions. The intense information-sharing value covers that possibility even when local inference is the default.

Use the [OARS questions](https://hughsie.github.io/oars/generate.html) for the capabilities and examples that ship. Revisit the MetaInfo file in `build/flatpak` when sample content, communications, payments, data sharing or provider defaults change. Check the Flatpak and AppImage metadata with AppStream. Regional labels vary. These attributes cannot predict imported content or live model responses. For Steam, complete the [separate content survey](https://partner.steamgames.com/doc/gettingstarted/contentsurvey) including AI features and safeguards before submission.
