[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$storage = if ($env:FUTURE2_BUILD_STORAGE_ROOT) { $env:FUTURE2_BUILD_STORAGE_ROOT }
    else { Join-Path $PSScriptRoot '../artifacts/.build-storage' }
$inputs = & (Join-Path $PSScriptRoot 'Resolve-BrowserCompilerBuildInputs.ps1') `
    -ArchiveDirectory (Join-Path $storage 'browser-compiler/archives') -TemporaryDirectory (Join-Path $storage 'tmp')
try {
    & (Join-Path $PSScriptRoot 'Provision-BrowserCompilerToolchain.ps1') -OutputDirectory $OutputDirectory `
        -SdkPackageDirectory $inputs.Sdk -ClangPackageDirectory $inputs.Clang -RefreshBuildOutput
} finally {
    if ($inputs.TemporaryDirectory) { Remove-Item -LiteralPath $inputs.TemporaryDirectory -Recurse -Force }
}
