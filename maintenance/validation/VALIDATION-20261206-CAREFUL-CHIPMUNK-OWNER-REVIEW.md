# Careful Chipmunk owner review · 6 December 2026

Review LocalGPT 8.3.8 with Setup 5.0.3 and PublisherStudio 5.2.9 as an intermediate release. The Substandard Squirrel gate requires verified transfer through an ordinary Council after restart, together with the other release requirements in the [qualification ledger](VALIDATION-20261206-NUTS-QUALIFICATION.md).

## Source inputs

| Product | Windows build checkout | Upstream `main` included in the checkout | Source fingerprint |
| --- | --- | --- | --- |
| LocalGPT | `91af60e6c8d6a9c188d42c1ce9da5ac9e352320c` | `fa0552eb5716fcb306ec754e6f8b14529e4f7ddb` | `ba842b1555ecacf57cc349c5e632a53e34ee373c9075144cd6eaf2f52fa86727` |
| PublisherStudio | `23065ce96400aa0f121fe8ddf0f1b245f6f42838` | `4712bc52e20c4f6f4165a6cc03ff08baddc1b0d9` | `a7b1fe7d21241bfe744c2e62a2c054851420e420311ad99f4d740f03f94f821c` |

The LocalGPT seal used the reviewed Hyperlight `0.19.1` packages and pinned browser compiler archives. [Toolchain input run 47638855483](https://github.com/Michi0403/LocalGPT/actions/runs/47638855483)

The workflow at `fa0552eb` completed successfully at 17:48 UTC with package publishing disabled. Its bundle job passed, as did native toolchain provisioning on Windows x64, Windows ARM64, Linux x64 and Linux ARM64. Codex downloaded the new artifact and checked both inventories. Both pinned compiler archives and their inputs matched byte for byte. Across the five toolchain packages, 85 unpacked members matched byte for byte and one package manifest changed only its source commit. The `91af60e6` build retained the earlier reviewed input. [Latest-main run 47680669792](https://github.com/Michi0403/LocalGPT/actions/runs/47680669792) · [Input comparison](toolchain-comparison-20261206.json)

## Reproduce the Windows builds

Run the release commands from clean checkouts of the recorded commits. Use the repository SDK, access to the project dependencies and a configured DevExpress build licence. Choose new output directories. With `gh` authenticated, download the reviewed LocalGPT input to a new directory, then run the LocalGPT release entry point.

```powershell
$preparedTools = Join-Path (Get-Location) 'artifacts/reviewed-toolchains-47638855483'
./build/Get-GitHubReleaseToolchains.ps1 -RunId 47638855483 -OutputDirectory $preparedTools
./Build-Release.ps1 -Runtime all -WslLinux Off -ToolchainArtifactsDirectory $preparedTools `
  -ReleaseOutputRoot (Join-Path (Get-Location) 'artifacts/careful-chipmunk-review-localgpt')
```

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

PublisherStudio's Windows manifest has SHA-256 `37fafc0af8e4149cc1016f161e2a8a3dc95d0ef8048ae65ba00c002a6776d9b3`. All 15 artifacts matched. The released packaging helper also reproduced all 15 digests independently. The x64 and x86 applications started and served the home page, DocFX help and PDF in separate disposable profiles. The released x64 Setup passed an offline fresh install and same-version update. See `maintenance/validation/20261206-careful-chipmunk-installer-followup/README.md` in the companion checkout.

## Behavior and release text

- LocalGPT's Chat guide describes the candidate, reminder, native assessment and export controls. The architecture guide records the evidence, policy and comparison boundaries. [Chat and Council](../../docs/guide/chat-and-council.md) · [Council runtime](../../docs/architecture/council-runtime.md)
- The signed PublisherStudio trial covered native document readback, duplicate-free Word replay after receiver restart and six distinct receiver failure outcomes. The paired receiver validation used an earlier 5.2.9 build. See `maintenance/validation/20261206-careful-chipmunk-receiver-restart/README.md` at `5ddb6a3b` in the companion checkout.
- Packaged LocalGPT browser downloads included legacy, calibrated and cancelled assessments. Two independent qualified reviewers rejected the same incorrect answer and the cancellation retained a planned case with no provider dispatch. [Packaged report and browser receipts](VALIDATION-20261206-NUTS-PACKAGED-REPORT.md)
- The GitHub release text for LocalGPT is maintained in the [8.3.8 changelog](../changelogs/CHANGELOG-v8.3.8.md). PublisherStudio maintains its draft in `maintenance/changelogs/CHANGELOG-v5.2.9.md` in the companion checkout.

## Acceptance decision

Careful Chipmunk is prepared for owner review. In the 318-slot contextual comparison both held-out arms scored 0/150. The neural and LoRA comparisons also failed their respective qualification gates. The candidate policies remain inactive. Native acceptance on the four remaining declared hosts and the transfer-through-restart lifecycle are still open. [Five-system reachability](VALIDATION-20261206-NUTS-INSTALLED.md) · [Contextual trial](VALIDATION-20261206-NUTS-CONTEXTUAL-TRIAL.md) · [Transfer comparisons](VALIDATION-20261206-NUTS-TRANSFER.md)
