<#
.SYNOPSIS
Checks either product's strict Linux bundle, optionally comparing it with a reviewed GitHub release inventory.
.DESCRIPTION
Read-only. Does not run Git, contact a remote, sign, install or publish. Missing assets are review items.
The caller must verify that the tag resolves to the same commit used on all builders.
.PARAMETER VersionDirectory
Version folder containing SHA256SUMS.txt and SOURCE-SHA256.txt.
.PARAMETER Product
LocalGPT or PublisherStudio.
.PARAMETER Runtime
The Linux package set to check, default linux-x64.
.PARAMETER WireProtocolPackageSha256
Optional SHA-256 from the coordinating LocalGPT release, also for PublisherStudio.
.PARAMETER GitHubReleaseJson
Optional JSON from gh release view with tagName, isDraft, isImmutable and assets.
.PARAMETER ExpectedTag
Exact reviewed tag. Required when comparing GitHub data.
#>
[CmdletBinding(DefaultParameterSetName='Local')]
param(
    [Parameter(Mandatory)][string]$VersionDirectory,
    [Parameter(Mandatory)][ValidateSet('LocalGPT','PublisherStudio')][string]$Product,
    [ValidateSet('linux-x64','linux-arm64')][string]$Runtime = 'linux-x64',
    [Parameter(Mandatory, ParameterSetName='Compare')][string]$GitHubReleaseJson,
    [Parameter(Mandatory, ParameterSetName='Compare')][string]$ExpectedTag,
    [ValidatePattern('^[0-9a-fA-F]{64}$')][string]$WireProtocolPackageSha256
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Get-Item -LiteralPath $VersionDirectory -Force
if (-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $root.Name -cnotmatch '^[0-9]+\.[0-9]\.[0-9]$') {
    throw 'Select a regular version directory named Major.Minor.Patch.'
}
$version = $root.Name
$files = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($entry in Get-ChildItem -LiteralPath $root.FullName -Force) {
    if ($entry.PSIsContainer -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $files.ContainsKey($entry.Name)) {
        throw 'Bundle contains a directory, link or ambiguous file name.'
    }
    $files.Add($entry.Name, $entry)
}
if (-not $files.ContainsKey('SHA256SUMS.txt')) { throw 'Missing SHA256SUMS.txt.' }
$hashes = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
foreach ($line in [IO.File]::ReadLines($files['SHA256SUMS.txt'].FullName)) {
    if ($line -cnotmatch '^([0-9a-fA-F]{64})  (.+)$') { throw 'Invalid checksum entry.' }
    $name = $Matches[2]
    $hash = $Matches[1].ToLowerInvariant()
    # Resolve only regular files from the directory listing, never a path from the manifest.
    if (-not $files.ContainsKey($name) -or $files[$name].Name -cne $name -or $name -eq 'SHA256SUMS.txt' -or $hashes.ContainsKey($name)) {
        throw 'Missing, duplicate or unsafe entry in SHA256SUMS.txt.'
    }
    if ((Get-FileHash -LiteralPath $files[$name].FullName -Algorithm SHA256).Hash -ne $hash) { throw "Checksum mismatch for $name." }
    $hashes.Add($name, $hash)
}
if ($hashes.Count -ne ($files.Count - 1) -or -not $hashes.ContainsKey('SOURCE-SHA256.txt') -or
    [IO.File]::ReadAllText($files['SOURCE-SHA256.txt'].FullName).Trim() -notmatch '^[0-9a-f]{64}$') {
    throw 'Unlisted files or missing source fingerprint.'
}
$arch = $Runtime.Substring(6)
$zip = if ($Product -eq 'LocalGPT') { "linux$arch.zip" } else { "lin$arch.zip" }
. (Join-Path $PSScriptRoot 'WireProtocolPackage.Common.ps1')
$wire = @($hashes.Keys | Where-Object { $_ -like 'LocalGPT.WireProtocolVersion.*.nupkg' })
if ($wire.Count -ne 1 -or $wire[0] -cnotmatch '^LocalGPT\.WireProtocolVersion\.([0-9]+\.[0-9]+\.[0-9]+)\.nupkg$') {
    throw "Expected one versioned LocalGPT 1-Wire package, found $($wire.Count)."
}
$wireIdentity = Get-WirePackageIdentity $files[$wire[0]].FullName $Matches[1] $WireProtocolPackageSha256
Assert-WireBundle $wireIdentity $root.FullName @($zip)
$assets = @($wire[0], $zip, "setup$zip") + @('tar.gz', 'deb', 'rpm', 'AppImage', 'flatpak' | ForEach-Object { "$Product-$version-$Runtime-full.$_" })
$pkgArch = if ($Runtime -eq 'linux-x64') { 'x86_64' } else { 'aarch64' }
$archPackage = "$($Product.ToLowerInvariant())-$version-1-$pkgArch.pkg.tar.zst"
if ($hashes.ContainsKey($archPackage)) { $assets += $archPackage }
if ($Product -eq 'LocalGPT') {
    $assets += "LocalGPT-WebServer-$version-$Runtime.zip"
    $hyperlight = @($hashes.Keys | Where-Object { $_ -clike "LocalGPT.Hyperlight.$Runtime.*.nupkg" })
    if ($hyperlight.Count -gt 1) { throw 'Multiple Hyperlight versions for one runtime.' }
    if ($hyperlight.Count -eq 1) {
        if (-not $hashes.ContainsKey('PACKAGE-VERSION.txt') -or -not $hashes.ContainsKey('inputs.json')) { throw 'Missing Hyperlight provenance.' }
        $packageVersion = [IO.File]::ReadAllText($files['PACKAGE-VERSION.txt'].FullName).Trim()
        if ($hyperlight[0] -cne "LocalGPT.Hyperlight.$Runtime.$packageVersion.nupkg") { throw 'Hyperlight package version mismatch.' }
        $assets += $hyperlight[0]
    }
}
foreach ($name in $assets) {
    if (-not $hashes.ContainsKey($name) -or $files[$name].Length -eq 0) { throw "Missing or empty Linux artifact: $name." }
}
$remote = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
$compare = $PSCmdlet.ParameterSetName -eq 'Compare'
if ($compare) {
    if ($GitHubReleaseJson.Length -gt 4194304) { throw 'Release inventory is too large.' }
    try { $inventory = ConvertFrom-Json -InputObject $GitHubReleaseJson -ErrorAction Stop }
    catch { throw 'Invalid GitHub release JSON.' }
    if ($inventory -is [array] -or $inventory.tagName -isnot [string] -or $inventory.tagName -cne $ExpectedTag -or
        $inventory.isImmutable -isnot [bool] -or $inventory.isDraft -isnot [bool] -or $inventory.assets -isnot [array]) {
        throw 'Expected the reviewed tag, draft and immutability flags, and an asset list.'
    }
    foreach ($item in $inventory.assets) {
        if ($item.name -isnot [string] -or [string]::IsNullOrWhiteSpace($item.name) -or $remote.ContainsKey($item.name)) {
            throw 'Invalid or ambiguous GitHub asset names.'
        }
        $remote.Add($item.name, $item)
    }
    Write-Host "Matching tag. Draft = $($inventory.isDraft). Immutable = $($inventory.isImmutable). Check the tag commit separately."
}
$blocked = $false
foreach ($name in $assets) {
    $status = 'LocalVerified'
    if ($compare) {
        if (-not $remote.ContainsKey($name)) {
            if ($inventory.isImmutable) { $status = 'ImmutableMissing'; $blocked = $true }
            else { $status = 'MissingNeedsReview' }
        } else {
            $item = $remote[$name]
            if ($item.name -cne $name) { $status = 'NameConflict'; $blocked = $true }
            elseif (-not $item.PSObject.Properties['digest'] -or $item.digest -isnot [string] -or $item.digest -notmatch '^sha256:[0-9a-f]{64}$') {
                $status = 'DigestUnknown'; $blocked = $true
            } elseif ($item.digest -ne "sha256:$($hashes[$name])") { $status = 'DigestConflict'; $blocked = $true }
            else { $status = 'Matches' }
        }
    }
    [pscustomobject]@{ File = $name; Status = $status; SHA256 = $hashes[$name] }
}
if ($blocked) { throw 'Release needs owner review. Preserve existing assets and reconcile conflicting or unavailable evidence.' }
