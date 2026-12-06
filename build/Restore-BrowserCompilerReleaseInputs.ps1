[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ArchiveDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [switch]$Download
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$descriptor = Get-Content -LiteralPath (Join-Path $PSScriptRoot '../src/LocalGPT/wwwroot/browser-compiler/runtime.json') -Raw | ConvertFrom-Json
$archives = [IO.Path]::GetFullPath($ArchiveDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Browser compiler input output already exists: $output" }
if ($Download) { $null = [IO.Directory]::CreateDirectory($archives) }
$compilerVersion = $descriptor.compilerPackage.Split('@')[1]
$packages = @(
    @{ Name = 'wasmer-sdk'; Version = $descriptor.sdkVersion; Url = "https://registry.npmjs.org/@wasmer/sdk/-/sdk-$($descriptor.sdkVersion).tgz"; Hash = $descriptor.sdkSha256 }
    @{ Name = 'browsercc'; Version = $compilerVersion; Url = "https://registry.npmjs.org/browsercc/-/browsercc-$compilerVersion.tgz"; Hash = $descriptor.compilerSha256 }
)

. (Join-Path $PSScriptRoot 'PinnedBuildArchives.Common.ps1')

$parent = Split-Path -Parent $output
$null = [IO.Directory]::CreateDirectory($parent)
$stage = Join-Path $parent ('.browser-compiler-inputs-' + [guid]::NewGuid().ToString('N'))
try {
    foreach ($package in $packages) {
        $archive = Join-Path $archives "$($package.Name)-$($package.Version).tgz"
        if ($Download) {
            $archive = Get-PinnedBuildDownload $package.Url $archive $package.Hash
        }
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $package.Hash) {
            throw "Browser compiler archive integrity verification failed for $($package.Name)."
        }
        $destination = Join-Path $stage $package.Name
        $extract = Join-Path $stage "extract-$($package.Name)"
        Expand-PinnedBuildTar $archive $extract
        $null = [IO.Directory]::CreateDirectory($destination)
        $packageRoot = Join-Path $extract 'package'
        foreach ($member in @('dist', 'LICENSE', 'package.json')) {
            Move-Item -LiteralPath (Join-Path $packageRoot $member) -Destination $destination
        }
        Remove-Item -LiteralPath $extract -Recurse -Force
        if (!(Test-Path -LiteralPath (Join-Path $destination 'LICENSE') -PathType Leaf)) {
            throw "Browser compiler archive is missing the $($package.Name) license."
        }
    }
    & (Join-Path $PSScriptRoot 'Provision-BrowserCompilerToolchain.ps1') -ValidateOnly -SdkPackageDirectory (Join-Path $stage 'wasmer-sdk') -ClangPackageDirectory (Join-Path $stage 'browsercc')
    [IO.Directory]::Move($stage, $output)
    Write-Host "Restored verified browser C/C++ inputs to $output."
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
