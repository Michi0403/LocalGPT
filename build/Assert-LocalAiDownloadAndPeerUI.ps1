# Build-blocking contract: owned download handles, immutable archives, UI peer keys and DevExpress search.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$down = Get-Content -LiteralPath (Join-Path $root 'src/LocalGPT/Services/LocalAiAcquisitionService.cs') -Raw
$ui = Get-Content -LiteralPath (Join-Path $root 'src/LocalGPT/Components/Pages/OneWireSecurity.razor') -Raw
$install = Get-Content -LiteralPath (Join-Path $root 'src/LocalGPT/Components/Pages/Install.razor') -Raw
$installCode = Get-Content -LiteralPath (Join-Path $root 'src/LocalGPT/Components/Pages/Install.razor.cs') -Raw
$failures = @()
if ($down -notmatch 'await using \(var output = new FileStream' -or $down -notmatch 'File\.Move\(temporaryPath, archivePath\)' -or $down -notmatch 'sha256-') { $failures += 'LOCALAI001: downloads must publish only closed, content-addressed streams.' }
if ($down.IndexOf('await output.FlushAsync') -gt $down.IndexOf('File.Move(temporaryPath, archivePath)')) { $failures += 'LOCALAI002: archive must not move before flushing/disposal.' }
if ($ui -notmatch 'GroupBy\(item => item.PeerId, StringComparer.OrdinalIgnoreCase\)' -or $ui -notmatch 'GroupBy\(peer => peer.PeerId, StringComparer.OrdinalIgnoreCase\)') { $failures += 'ONEWIRE001: peer lists must deduplicate stable identities before keyed rendering.' }
if ($ui -notmatch '@key="\(peer\.PeerId, true\)"' -or $ui -notmatch '@key="\(peer\.PeerId, false\)"') { $failures += 'ONEWIRE002: live and trusted peer rows must use different sibling render keys even when they have the same PeerId.' }
if ($install -notmatch 'ShowSearchBox="true"' -or $install -notmatch 'ShowFilterRow="true"' -or $install -notmatch 'FieldName="Downloads"' -or $install -notmatch 'FieldName="Likes"') { $failures += 'LOCALAI003: sortable full-text DevExpress model results grid is missing.' }
if ($installCode -notmatch 'ProbeLocalAiRuntimeOnOpen' -or $installCode -notmatch 'RefreshToolchainsOnOpen') { $failures += 'LOCALAI004: opening local AI / toolchain panes must trigger a supervised refresh.' }
$cardCount = [regex]::Matches($install, [regex]::Escape('<article class="toolchain-card" @key="(model.InstallationId, model.InstalledAtUtc)">')).Count
if ($cardCount -ne 1) { $failures += "LOCALAI005: expected one keyed model card, found $cardCount." }
foreach ($name in 'appsettings.json', 'appsettings.Development.json') {
    $settings = Get-Content -LiteralPath (Join-Path $root "src/LocalGPT/$name") -Raw -Encoding UTF8 | ConvertFrom-Json
    $voice = @($settings.PythonCore.PackageProfiles | Where-Object { $_.Key -eq 'vits-linux-x64' })
    if ($voice.Count -ne 1) {
        $failures += "LOCALAI006: expected one Linux VITS profile in $name, found $($voice.Count)."
        continue
    }
    foreach ($dependency in 'phonemizer==3.6.0', 'espeakng-loader==0.2.4', 'safetensors>=0.5', 'transformers>=4.55,<6') {
        $count = @($voice[0].Packages | Where-Object { $_ -eq $dependency }).Count
        if ($count -ne 1) { $failures += "LOCALAI007: expected one $dependency entry in $name, found $count." }
    }
    if ($voice[0].IncludesTorch -or $voice[0].Packages -match '^torch') { $failures += "LOCALAI008: $name must preserve the installed PyTorch backend for speech synthesis." }
}
if ($failures.Count -gt 0) { throw ($failures -join [Environment]::NewLine) }
Write-Host 'LOCALAI: stream ownership, content-addressed downloads, peer keys, model grid and pane refresh verified.'
