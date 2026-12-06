<#
.SYNOPSIS
Installs an administrator-reviewed offline Wasmer browser SDK and BrowserCC Clang into a LocalGPT build.
.DESCRIPTION
The SDK package must already be extracted from an independently verified @wasmer/sdk npm archive.
The BrowserCC package must already be extracted. Its copied files are checked against the release descriptor.
This command stages verified build inputs and can refresh generated build output.
#>
param(
    [string]$OutputDirectory,
    [Parameter(Mandatory = $true)][string]$SdkPackageDirectory,
    [Parameter(Mandatory = $true)][string]$ClangPackageDirectory,
    [switch]$ValidateOnly,
    [switch]$RefreshBuildOutput
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$descriptorPath = Join-Path $root 'src/LocalGPT/wwwroot/browser-compiler/runtime.json'
$descriptor = Get-Content -LiteralPath $descriptorPath -Raw | ConvertFrom-Json
$sdk = (Resolve-Path -LiteralPath $SdkPackageDirectory).Path
$package = Get-Content -LiteralPath (Join-Path $sdk 'package.json') -Raw | ConvertFrom-Json
if ($package.name -ne '@wasmer/sdk' -or $package.version -ne $descriptor.sdkVersion) {
    throw ('Use the reviewed @wasmer/sdk package version {0}.' -f $descriptor.sdkVersion)
}
$dist = Join-Path $sdk 'dist'
if (-not (Test-Path -LiteralPath (Join-Path $dist 'index.mjs') -PathType Leaf)) { throw 'The reviewed SDK dist/index.mjs is missing.' }
function Assert-UnlinkedDirectory($directory) {
    if (-not $directory.PSIsContainer -or (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)) {
        throw ('Use a regular package directory: {0}' -f $directory.FullName)
    }
}

function Assert-CompilerAsset($file, $digest) {
    if ($file.PSIsContainer -or (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) -or $file.Length -gt $descriptor.maximumToolchainBytes) {
        throw ('Use a regular, bounded compiler asset: {0}' -f $file.Name)
    }
    if ((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne $digest) {
        throw ('Compiler asset SHA-256 differs from the reviewed digest: {0}' -f $file.Name)
    }
}

$clang = Get-Item -LiteralPath $ClangPackageDirectory
Assert-UnlinkedDirectory $clang
$clangDist = Get-Item -LiteralPath (Join-Path $clang.FullName 'dist')
Assert-UnlinkedDirectory $clangDist
foreach ($asset in $descriptor.compilerFiles.PSObject.Properties) {
    $file = Get-Item -LiteralPath (Join-Path $clangDist.FullName $asset.Name)
    Assert-CompilerAsset $file $asset.Value
}
$clangLicense = Get-Item -LiteralPath (Join-Path $clang.FullName 'LICENSE')
if ($clangLicense.PSIsContainer -or (($clangLicense.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)) {
    throw 'Use the unlinked BrowserCC package license.'
}
if ($ValidateOnly) { return }
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) { throw 'OutputDirectory is required when installing the browser toolchain.' }
$output = (Resolve-Path -LiteralPath $OutputDirectory).Path
if (-not (Test-Path -LiteralPath (Join-Path $output 'LocalGPT.dll') -PathType Leaf)) {
    throw 'OutputDirectory must be an existing compiled LocalGPT application directory.'
}

# Reject links before copying any SDK assets. Walk directories individually, without following links.
$pending = New-Object 'System.Collections.Generic.Queue[string]'
$files = New-Object 'System.Collections.Generic.List[System.IO.FileInfo]'
$pending.Enqueue($dist)
while ($pending.Count -gt 0) {
    $directory = Get-Item -LiteralPath ($pending.Dequeue())
    if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Linked SDK directories are not permitted.' }
    foreach ($entry in @(Get-ChildItem -LiteralPath $directory.FullName -Force)) {
        if (($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw ('Linked SDK asset is not permitted: {0}' -f $entry.Name) }
        if ($entry.PSIsContainer) { $pending.Enqueue($entry.FullName) }
        else { $files.Add($entry) }
    }
}
# Keep build assets with the selected application output, never in a global cache.
$parent = Join-Path $output 'wwwroot/browser-compiler'
$target = Join-Path $parent 'toolchain'
if (!$RefreshBuildOutput -and (Test-Path -LiteralPath $target)) { throw 'A browser toolchain is already installed. Retain its receipt; explicitly move the old directory before installing a different reviewed bundle.' }
$null = New-Item -ItemType Directory -Path $parent -Force
$stage = Join-Path $output ('.browser-toolchain-stage-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path (Join-Path $stage 'sdk') -Force
try {
    $hashes = New-Object 'System.Collections.Generic.List[object]'
    foreach ($file in $files) {
        $relative = $file.FullName.Substring($dist.Length).TrimStart([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
        $destination = Join-Path (Join-Path $stage 'sdk') $relative
        $null = New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force
        Copy-Item -LiteralPath $file.FullName -Destination $destination
        $hashes.Add([ordered]@{ path = ($relative -replace '\\', '/'); sha256 = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant() })
    }
    $sdkLicense = Join-Path $sdk 'LICENSE'
    if (Test-Path -LiteralPath $sdkLicense -PathType Leaf) {
        $license = Get-Item -LiteralPath $sdkLicense
        if (($license.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Linked SDK license is not permitted.' }
        Copy-Item -LiteralPath $license.FullName -Destination (Join-Path $stage 'SDK-LICENSE')
    }
    $compiler = Join-Path $stage 'clang'
    $null = New-Item -ItemType Directory -Path $compiler
    foreach ($asset in $descriptor.compilerFiles.PSObject.Properties) {
        $destination = Join-Path $compiler $asset.Name
        Copy-Item -LiteralPath (Join-Path $clangDist.FullName $asset.Name) -Destination $destination
        Assert-CompilerAsset (Get-Item -LiteralPath $destination) $asset.Value
    }
    Copy-Item -LiteralPath $clangLicense.FullName -Destination (Join-Path $stage 'BROWSERCC-LICENSE')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'browsercc-licenses') -Destination (Join-Path $stage 'licenses') -Recurse
    $receipt = [ordered]@{
        sdkVersion = $descriptor.sdkVersion
        compilerPackage = $descriptor.compilerPackage
        compilerSha256 = $descriptor.compilerSha256
        compilerFiles = $descriptor.compilerFiles
        sdkFiles = @($hashes.ToArray())
        installedAtUtc = [DateTime]::UtcNow.ToString('o')
    }
    [IO.File]::WriteAllText((Join-Path $stage 'manifest.json'), ($receipt | ConvertTo-Json -Depth 6))
    $previous = "$stage.previous"
    if (Test-Path -LiteralPath $target) { [IO.Directory]::Move($target, $previous) }
    try { [IO.Directory]::Move($stage, $target) }
    catch {
        if (Test-Path -LiteralPath $previous) { [IO.Directory]::Move($previous, $target) }
        throw
    }
    if (Test-Path -LiteralPath $previous) { Remove-Item -LiteralPath $previous -Recurse -Force }
    Write-Host ('Installed offline browser compiler bundle: {0}' -f $target)
    Write-Host 'The manifest records installed asset hashes. Open the browser workbench to test real compilation and execution.'
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
