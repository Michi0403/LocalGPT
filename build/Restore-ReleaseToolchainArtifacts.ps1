#requires -Version 7.4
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
    & (Join-Path $PSScriptRoot 'Restore-BrowserCompilerReleaseInputs.ps1') -ArchiveDirectory (Join-Path $artifacts 'browser-compiler') -OutputDirectory (Join-Path $stage 'browser-compiler')
    $packageVersion = (Get-Content -LiteralPath (Join-Path $artifacts 'PACKAGE-VERSION.txt') -Raw).Trim()
    & (Join-Path $PSScriptRoot 'Restore-HyperlightRuntimePackages.ps1') -Source $artifacts -PackageVersion $packageVersion -ChecksumManifest (Join-Path $artifacts 'SHA256SUMS.txt') -OutputDirectory (Join-Path $stage 'hyperlight-bundles')
    [IO.Directory]::Move($stage, $output)
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
