# SteamOS handoff for LocalGPT 9.2.1 and PublisherStudio 5.4.3

Build from the clean existing main checkouts. Fetch and check ancestry before fast-forwarding. Stop on any local changes, conflict, unavailable dependency, or revision mismatch. Do not change branches, reset, clone, edit the release source, or publish from the Deck.

| Repository | Exact build revision |
| --- | --- |
| Michi0403/LocalGPT | `617329eeabe9a018ce032b4ccdca1324a126b843` |
| Michi0403/BlazorPublisher | `f66c9d71170d3836917adfaf3f6a8c280e1c38c7` |

## Read this from the Deck

Fetch each remote without pulling newer documentation commits into the build. In LocalGPT, read this file with `git show origin/main:.github/pages/STEAMOS-9.2.1-5.4.3.md` after `git fetch origin main`. Verify that the exact revision in the table is an ancestor of origin/main. If the clean local main is behind the listed revision, fast-forward with `git merge --ff-only <listed-revision>`. Verify HEAD in each checkout. If already ahead, stop and report before making changes.

## Shared inputs

The Mac coordinator verified these GitHub draft assets on LocalGPT release ID 503866069. Download through an authenticated collaborator account. If the Deck lacks draft access, use the same two Mac files transferred by the owner. Never copy credentials. Verify the SHA-256 values before using either file. Keep these outside the final Linux version folders.

| File | SHA-256 |
| --- | --- |
| LocalGPT.WireProtocolVersion.2.1.1.nupkg | `0fdf9a083316baf0cdfb72eea247a8f8471c6fdd471504be372f001d39390da1` |
| LocalGPT.ReleasePackaging.1.1.3.nupkg | `82d65e3a5fcfde24752a15a1da90b28b116e009351b6d2b4a70955115bc54c20` |

From LocalGPT in PowerShell, use an empty, ignored handoff folder. Skip the download if verified files are already available. If the release tag is unavailable to the CLI, look up the assets on the authenticated release ID above.

```powershell
$lg = (Get-Location).Path
$inputs = Join-Path $lg 'artifacts/release/deck-inputs-9.2.1'
gh release download v9.2.1 --repo Michi0403/LocalGPT --pattern LocalGPT.WireProtocolVersion.2.1.1.nupkg --pattern LocalGPT.ReleasePackaging.1.1.3.nupkg --dir $inputs
if ($LASTEXITCODE) { throw 'Check draft access.' }
$wire = Join-Path $inputs 'LocalGPT.WireProtocolVersion.2.1.1.nupkg'
$pin = '0fdf9a083316baf0cdfb72eea247a8f8471c6fdd471504be372f001d39390da1'
$helper = Join-Path $inputs 'LocalGPT.ReleasePackaging.1.1.3.nupkg'
if ((Get-FileHash $wire -Algorithm SHA256).Hash -ne $pin) { throw 'Wire mismatch' }
if ((Get-FileHash $helper -Algorithm SHA256).Hash -ne '82d65e3a5fcfde24752a15a1da90b28b116e009351b6d2b4a70955115bc54c20') { throw 'Packaging tool mismatch' }
```

Check the profile, available space, configured dependency caches and both project guides. Verify the packaging tool contains the updated notices. Use the verified helper for PublisherStudio's ignored package cache if required. Leave historical bundles untouched. Run each repository's Build-LocalDevelopment.ps1 on the native host before release, review the results and verify the revision again. Keep the two pinned inputs unchanged across development builds.

## Build and test

Run this from each respective checkout on Linux x86_64 in the same PowerShell session, with both Flatpak runtimes and native packaging prerequisites available. Supply the actual sibling LocalGPT root for PublisherStudio. Use a fresh release root for this revision. Do not bypass missing tests.

```powershell
# LocalGPT
./Build-Release.ps1 -Runtime all -IncludeFlatpak -RequireOptionalNativePackages -ArchPackage Require -LinuxPackageTests Require -ReleaseOutputRoot ./artifacts/release/linux -WireProtocolPackagePath $wire -WireProtocolPackageSha256 $pin
# PublisherStudio
./Build-Release.ps1 -Runtime all -IncludeFlatpak -RequireOptionalNativePackages -ArchPackage Require -LinuxPackageTests Require -ReleaseOutputRoot ./artifacts/release/linux -WireProtocolPackagePath $wire -WireProtocolPackageSha256 $pin -LocalGptRepository $lg
```

For each product run LocalGPT's build/Compare-LinuxRelease.ps1 against the version folder twice, with -Product LocalGPT or PublisherStudio, -Runtime linux-x64 and linux-arm64, and -WireProtocolPackageSha256 $pin. Check every manifest, architecture and actual container test. Distinguish ARM64 packaging checks from native execution. Report any Flatpak runtime or discovery problems separately.

- Test SteamOS x64 startup, handheld layout, controller navigation, 1-Wire pairing and Setup --licenses. Use owner-approved profiles only.
- Check every LocalGPT package for the updated notices and absence of bundled Hyperlight guest CPIOs and guest NuGets. Check optional download and offline reuse on supported hardware with permission. Report missing KVM or unsupported hosts.
- Verify PublisherStudio includes its notices and keeps FFmpeg optional on install and update. Confirm no hard FFmpeg dependency in package manifests.

## Return to the Mac

Use a new Linux-Mac-handoff-LocalGPT-9.2.1-PublisherStudio-5.4.3 folder on the agreed share. Preserve both original manifests. Include product/version folders, separate architecture checksums, inventory with exact commits, test results and outstanding gaps. Keep duplicate support packages separate from Linux assets. Do not overwrite any Mac asset. Re-read all files on the share, verify SHA256SUMS-DECK.txt and send its own SHA-256 in the handoff message. The Mac coordinator reconciles drafts and handles publication.
