[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

$verify = Join-Path $PSScriptRoot 'Assert-LocalGptReleaseRuntime.ps1'
$root = Join-Path ([IO.Path]::GetTempPath()) ('LocalGPT-runtime-' + [guid]::NewGuid().ToString('N'))
$priorDirectory = [Environment]::CurrentDirectory

function New-RuntimeFixture([string]$Name, [string]$Core, [string]$AspNet) {
    $directory = Join-Path $root $Name
    [void][IO.Directory]::CreateDirectory($directory)
    $config = @{ runtimeOptions = @{ includedFrameworks = @(
        @{ name = 'Microsoft.NETCore.App'; version = $Core }
        @{ name = 'Microsoft.AspNetCore.App'; version = $AspNet }
    ) } } | ConvertTo-Json -Depth 5
    [IO.File]::WriteAllText((Join-Path $directory 'LocalGPT.runtimeconfig.json'), $config)
    $zip = [IO.Compression.ZipFile]::Open((Join-Path $directory 'app.zip'), [IO.Compression.ZipArchiveMode]::Create)
    try {
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('LocalGPT/LocalGPT.runtimeconfig.json').Open())
        try { $writer.Write($config) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }
}

# PowerShell changes location independently of the process working directory.
# Put a valid decoy in the latter so a wrong-file read cannot pass unnoticed.
try {
    New-RuntimeFixture 'good' '10.0.16' '10.0.17'
    New-RuntimeFixture 'old core' '10.0.15' '10.0.16'
    New-RuntimeFixture 'old web' '10.0.16' '10.0.15'
    New-RuntimeFixture 'other line' '10.0.16' '10.1.0'
    [Environment]::CurrentDirectory = Join-Path $root 'good'
    $failures = @()
    foreach ($case in @('good', 'old core', 'old web', 'other line')) {
        Push-Location -LiteralPath (Join-Path $root $case)
        try {
            foreach ($mode in @('PublishDirectory', 'Archive')) {
                $options = @{}
                $options[$mode] = if ($mode -eq 'Archive') { './app.zip' } else { '.' }
                try {
                    & $verify @options
                    if ($case -ne 'good') { $failures += "$mode accepted $case" }
                }
                catch {
                    if ($case -eq 'good' -or $_.Exception.Message -notlike '*outside the reviewed*') { throw }
                }
            }
        }
        finally { Pop-Location }
    }
    if ($failures.Count -gt 0) { throw ($failures -join ', ') }
}
finally {
    [Environment]::CurrentDirectory = $priorDirectory
    foreach ($case in @('good', 'old core', 'old web', 'other line')) {
        $directory = Join-Path $root $case
        if ([IO.Directory]::Exists($directory)) {
            [IO.File]::Delete((Join-Path $directory 'LocalGPT.runtimeconfig.json'))
            [IO.File]::Delete((Join-Path $directory 'app.zip'))
            [IO.Directory]::Delete($directory)
        }
    }
    if ([IO.Directory]::Exists($root)) { [IO.Directory]::Delete($root) }
}
Write-Host 'Release runtime location and servicing checks passed.'
