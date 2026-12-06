#requires -Version 7.4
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

function Expand-CompilerInput([string]$Archive, [string]$Destination) {
    $stream = [IO.File]::OpenRead($Archive)
    $gzip = [IO.Compression.GZipStream]::new($stream, [IO.Compression.CompressionMode]::Decompress)
    $reader = [System.Formats.Tar.TarReader]::new($gzip)
    $files = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    try {
        while ($null -ne ($entry = $reader.GetNextEntry())) {
            $name = $entry.Name -replace '^\./', ''
            if ($name.StartsWith('/') -or $name -match '[\\:]|(?:^|/)\.\.(?:/|$)') { throw "Unsafe browser toolchain archive member: $name" }
            if ($entry.EntryType -eq [System.Formats.Tar.TarEntryType]::Directory) { continue }
            if ($entry.EntryType -notin @([System.Formats.Tar.TarEntryType]::RegularFile, [System.Formats.Tar.TarEntryType]::V7RegularFile)) {
                throw "Unexpected browser toolchain archive member type: $name"
            }
            if ($name -notmatch '^package/(?:LICENSE$|package\.json$|dist/.+)') { continue }
            if (!$files.Add($name)) { throw "Duplicate browser toolchain archive member: $name" }
            $destinationFile = Join-Path $Destination $name.Substring(8)
            $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $destinationFile))
            $file = [IO.File]::Open($destinationFile, [IO.FileMode]::CreateNew)
            try {
                if ($entry.Length -gt 0) { $entry.DataStream.CopyTo($file) }
            } finally { $file.Dispose() }
        }
    } finally { $reader.Dispose() }
}

$parent = Split-Path -Parent $output
$null = [IO.Directory]::CreateDirectory($parent)
$stage = Join-Path $parent ('.browser-compiler-inputs-' + [guid]::NewGuid().ToString('N'))
try {
    foreach ($package in $packages) {
        $archive = Join-Path $archives "$($package.Name)-$($package.Version).tgz"
        if ($Download -and !(Test-Path -LiteralPath $archive -PathType Leaf)) {
            $temporary = "$archive.$([guid]::NewGuid().ToString('N')).partial"
            try {
                Invoke-WebRequest -Uri $package.Url -OutFile $temporary -TimeoutSec 180
                if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $package.Hash) {
                    throw "Download integrity verification failed for $($package.Name)."
                }
                [IO.File]::Move($temporary, $archive)
            } finally {
                if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
            }
        }
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $package.Hash) {
            throw "Browser compiler archive integrity verification failed for $($package.Name)."
        }
        $destination = Join-Path $stage $package.Name
        Expand-CompilerInput $archive $destination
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
