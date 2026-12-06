[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ArchiveDirectory,
    [Parameter(Mandatory)][string]$TemporaryDirectory,
    [string]$PreparedDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$downloaded = $null
if ($PreparedDirectory -and (Test-Path -LiteralPath $PreparedDirectory -PathType Container)) {
    $sdk = Join-Path $PreparedDirectory 'wasmer-sdk'
    $clang = Join-Path $PreparedDirectory 'browsercc'
} elseif ($env:LOCALGPT_BROWSER_COMPILER_SDK -or $env:LOCALGPT_BROWSER_COMPILER_CLANG) {
    if (!$env:LOCALGPT_BROWSER_COMPILER_SDK -or !$env:LOCALGPT_BROWSER_COMPILER_CLANG) {
        throw 'Set both LOCALGPT_BROWSER_COMPILER_SDK and LOCALGPT_BROWSER_COMPILER_CLANG for an offline override.'
    }
    $sdk = (Resolve-Path -LiteralPath $env:LOCALGPT_BROWSER_COMPILER_SDK).Path
    $clang = (Resolve-Path -LiteralPath $env:LOCALGPT_BROWSER_COMPILER_CLANG).Path
} else {
    $downloaded = Join-Path $TemporaryDirectory ('browser-compiler-' + [guid]::NewGuid().ToString('N'))
    & (Join-Path $PSScriptRoot 'Restore-BrowserCompilerReleaseInputs.ps1') -ArchiveDirectory $ArchiveDirectory `
        -OutputDirectory $downloaded -Download
    $sdk = Join-Path $downloaded 'wasmer-sdk'
    $clang = Join-Path $downloaded 'browsercc'
}
& (Join-Path $PSScriptRoot 'Provision-BrowserCompilerToolchain.ps1') -ValidateOnly -SdkPackageDirectory $sdk -ClangPackageDirectory $clang
[pscustomobject]@{ Sdk = $sdk; Clang = $clang; TemporaryDirectory = $downloaded }
