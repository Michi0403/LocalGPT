[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ArtifactDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$artifacts = (Resolve-Path -LiteralPath $ArtifactDirectory).Path
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Release toolchain output already exists: $output" }
$parent = Split-Path -Parent $output
$null = [IO.Directory]::CreateDirectory($parent)
$stage = Join-Path $parent ('.release-toolchains-' + [guid]::NewGuid().ToString('N'))

try {
    $browserArchives = Join-Path $artifacts 'browser-compiler'
    if (Test-Path -LiteralPath $browserArchives -PathType Container) {
        & (Join-Path $PSScriptRoot 'Restore-BrowserCompilerReleaseInputs.ps1') -ArchiveDirectory $browserArchives -OutputDirectory (Join-Path $stage 'browser-compiler')
    }
    $packageVersion = (Get-Content -LiteralPath (Join-Path $artifacts 'PACKAGE-VERSION.txt') -Raw).Trim()
    if ($packageVersion -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$') {
        throw 'Invalid Hyperlight package version in PACKAGE-VERSION.txt.'
    }
    $catalog = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'HyperlightRuntimePackages/inputs.json') -Raw | ConvertFrom-Json
    $manifest = Join-Path $artifacts 'SHA256SUMS.txt'
    . (Join-Path $PSScriptRoot 'HyperlightRuntimePackageInventory.Common.ps1')
    $inventory = Read-HyperlightRuntimePackageChecksums -ChecksumManifest $manifest
    $rids = @($catalog.drivers.PSObject.Properties.Name | Where-Object {
        $file = "LocalGPT.Hyperlight.$_.$packageVersion.nupkg"
        $listed = $inventory.ContainsKey($file)
        $present = Test-Path -LiteralPath (Join-Path $artifacts $file) -PathType Leaf
        if ($listed -ne $present) { throw "Package inventory and feed disagree about $file." }
        $listed
    })
    if (!$rids) { throw 'The supplied artifact directory contains no supported Hyperlight runtime packages.' }
    & (Join-Path $PSScriptRoot 'Restore-HyperlightRuntimePackages.ps1') -Source $artifacts -PackageVersion $packageVersion -ChecksumManifest $manifest -OutputDirectory (Join-Path $stage 'hyperlight-bundles') -RuntimeIdentifier $rids
    [IO.Directory]::Move($stage, $output)
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
