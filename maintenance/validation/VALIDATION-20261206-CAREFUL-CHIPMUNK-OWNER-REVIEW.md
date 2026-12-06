# Careful Chipmunk owner review · 6 December 2026

Review LocalGPT 8.3.8 with Setup 5.0.3 and PublisherStudio 5.2.9 as an intermediate release. The Substandard Squirrel gate requires verified transfer through an ordinary Council after restart, together with the other release requirements in the [qualification ledger](VALIDATION-20261206-NUTS-QUALIFICATION.md).

## Source inputs

| Product | Windows build checkout | Upstream `main` included in the checkout | Source fingerprint |
| --- | --- | --- | --- |
| LocalGPT | `1ffce0b3ac940ee2e8e6f6eb88ae9901882a9a17` | `fa0552eb5716fcb306ec754e6f8b14529e4f7ddb` | `99e19f04e4af2c360008041cf70fd944ef6bf60c1e90295f57c903efe87d636d` |
| PublisherStudio | `23065ce96400aa0f121fe8ddf0f1b245f6f42838` | `4712bc52e20c4f6f4165a6cc03ff08baddc1b0d9` | `a7b1fe7d21241bfe744c2e62a2c054851420e420311ad99f4d740f03f94f821c` |

LocalGPT's `1ffce0b3` build used the Hyperlight `0.19.1` packages and pinned browser compiler archives from the workflow at `fa0552eb`. That run completed successfully at 17:48 UTC with package publishing disabled. The bundle job and native provisioning passed on Windows x64, Windows ARM64, Linux x64 and Linux ARM64. Codex checked its inventory against the earlier reviewed run. Both pinned compiler archives and their inputs matched byte for byte. Across the five toolchain packages, 85 unpacked members matched byte for byte and one package manifest changed only its source commit. [Latest-main run 47680669792](https://github.com/Michi0403/LocalGPT/actions/runs/47680669792) · [Earlier run 47638855483](https://github.com/Michi0403/LocalGPT/actions/runs/47638855483) · [Input comparison](toolchain-comparison-20261206.json)

## Reproduce the Windows builds

Run the release commands from clean checkouts of the recorded commits. Use the repository SDK, access to the project dependencies and a configured DevExpress build licence. Choose new output directories. With `gh` authenticated, download the reviewed LocalGPT input to a new directory, then run the LocalGPT release entry point.

```powershell
$preparedTools = Join-Path (Get-Location) 'artifacts/reviewed-toolchains-47680669792'
./build/Get-GitHubReleaseToolchains.ps1 -RunId 47680669792 -OutputDirectory $preparedTools
./Build-Release.ps1 -Runtime all -WslLinux Off -ToolchainArtifactsDirectory $preparedTools `
  -ReleaseOutputRoot (Join-Path (Get-Location) 'artifacts/careful-chipmunk-review-localgpt')
```

The recorded build passed `-PreparedDocumentationRoot` with the full DocFX output from the preceding merge, `91af60e6`. The corrected publish matched its 9,526,842-byte compiler XML byte for byte. Reapplying the documentation build's prose edits reproduced the shipped API XML. The 5,287-page PDF had SHA-256 `687a0a7e7a688ac1cdbd7f5c8973cc80cdf10521dc2c4efcfd1aec4e88131af4`. Codex rendered and inspected pages 1, 25, 100, 3700 and 5287. The Pages preflight checked 2,037 HTML files, including 1,989 API pages.

When reusing the prepared handbook, also retain the recorded Windows working bytes of `docs/docfx.json`, `docs/index.md`, `docs/pdf-cover.html` and `docs/pdf/toc.yml` before hashing the source. The build checked those four files against the frozen Git blobs. In each, the Windows documentation writer changed the last newline from LF to CRLF. That added one byte per file and affected the source fingerprint.

For PublisherStudio, use the matching prepared handbook and the populated repository build cache. The evaluated build used an offline NuGet source containing the restored dependencies.

```powershell
$preparedHelp = (Resolve-Path 'src/PublisherStudio.Web/wwwroot/help-docs').Path
$env:RestoreSources = (Join-Path (Get-Location) 'packages')
$env:NuGetAudit = 'false'
$env:NUGET_CERT_REVOCATION_MODE = 'offline'
$env:npm_config_offline = 'true'
$env:DOTNET_PROCESSOR_COUNT = '2'
./Build-Release.ps1 -Runtime all -WslLinux Off -UseBundledWireProtocolPackage `
  -DisableDocumentationToolProvisioning -PreparedDocumentationRoot $preparedHelp `
  -ReleaseOutputRoot (Join-Path (Get-Location) 'artifacts/careful-chipmunk-review-publisher')
```

Compare every file in each `SHA256SUMS.txt` with the computed SHA-256 and confirm the manifest includes every sibling file. Check the `SOURCE-SHA256.txt` stamp at the bundle root and in each app and setup ZIP. Run LocalGPT's `tests/Test-InstallerReleaseArchives.ps1` for the relevant app and setup pair. Install and start the executable under a disposable profile on the appropriate native host. When resuming a release, keep previous output and receipts tied to their own source revision.

The preceding LocalGPT build at `91af60e6` sealed all 22 Windows artifacts. Independent SHA-256 verification matched the complete inventory and the standalone PDF from the documentation build. Its manifest SHA-256 is `d8f215b486d145037fa15852fe5a45d16493c73ec5ad69cc0c3162f0213c601b`. The release candidate includes the startup-only toolchain service shutdown fix at `1ffce0b3`.

The corrected LocalGPT Windows manifest has SHA-256 `6d35a15520dfe648405d8d94b66ed29adc8e28a1809425865a56c1ef382b6171`. All 22 artifacts, totaling 3,021,907,828 bytes, matched the complete manifest inventory, including the x64 archives used for installation and the standalone installer. The bundled PDF matched the independently verified documentation output. All six Windows app and Setup archives passed full member CRC, safe canonical paths, version and source marker checks. Each launcher had the expected x64, x86 or ARM64 PE machine identifier. [Windows seal and archive receipt](VALIDATION-20261206-CAREFUL-CHIPMUNK-WINDOWS.json)

The LocalGPT x86 and ARM64 archive overlay tests preserved the unrelated data sentinel. The x86 Setup help command returned 0. The x86 application started twice under WOW64, served the home, status and help endpoints, retained its profile marker and exited 0 after both Ctrl+C events. Windows ARM64 qualification covers the archive overlay and payload checks. Native ARM64 execution remains open for both products.

PublisherStudio's Windows manifest has SHA-256 `37fafc0af8e4149cc1016f161e2a8a3dc95d0ef8048ae65ba00c002a6776d9b3`. All 15 artifacts matched. The released packaging helper reproduced all 15 digests independently. The x64 and x86 applications started and served the home page, DocFX help and PDF in separate disposable profiles. The released x64 Setup passed an offline fresh install, a same-version update and an upgrade from the published 5.2.7 package. See `maintenance/validation/20261206-careful-chipmunk-installer-followup/README.md` at `2611284b` in the companion checkout.

## Behavior and release text

- LocalGPT's Chat guide describes the candidate, reminder, native assessment and export controls. The architecture guide records the evidence, policy and comparison boundaries. [Chat and Council](../../docs/guide/chat-and-council.md) · [Council runtime](../../docs/architecture/council-runtime.md)
- The signed PublisherStudio trial covered native document readback, duplicate-free Word replay after receiver restart and six distinct receiver failure outcomes. The paired receiver validation used an earlier 5.2.9 build. See `maintenance/validation/20261206-careful-chipmunk-receiver-restart/README.md` at `5ddb6a3b` in the companion checkout.
- Packaged LocalGPT browser downloads included legacy, calibrated and cancelled assessments. Two independent qualified reviewers rejected the same incorrect answer and the cancellation retained a planned case with no provider dispatch. The corrected x64 package reopened both synthetic reports and produced byte-identical downloads. Three Windows Ctrl+C events returned 0 across first boot, restart and the browser exercise. The browser host logged a caught database logger final-flush warning at shutdown. The x64 Setup also installed at a 324-character path. [Packaged report and browser receipts](VALIDATION-20261206-NUTS-PACKAGED-REPORT.md)
- All nine maintained NUTS and integration regression suites exited 0 after the latest-main integration and shutdown fix. [Post-merge regression receipt](VALIDATION-20261206-NUTS-POSTMERGE-REGRESSIONS.json)
- The GitHub release text for LocalGPT is maintained in the [8.3.8 changelog](../changelogs/CHANGELOG-v8.3.8.md). PublisherStudio maintains its draft in `maintenance/changelogs/CHANGELOG-v5.2.9.md` in the companion checkout.

## Acceptance decision

Careful Chipmunk is prepared for owner review. In the 318-slot contextual comparison both held-out arms scored 0/150. The neural and LoRA comparisons also failed their respective qualification gates. The candidate policies remain inactive. Native acceptance on the four remaining declared hosts and the transfer-through-restart lifecycle are still open. [Five-system reachability](VALIDATION-20261206-NUTS-INSTALLED.md) · [Contextual trial](VALIDATION-20261206-NUTS-CONTEXTUAL-TRIAL.md) · [Transfer comparisons](VALIDATION-20261206-NUTS-TRANSFER.md)
