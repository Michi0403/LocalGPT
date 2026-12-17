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
    [void][IO.Directory]::CreateDirectory((Join-Path $directory 'wwwroot'))
    $css = if ($Name -eq 'empty styles') { '' } else { '.localgpt-assistant-rail{} .activity-grid{} .localgpt-rounded-action{}' }
    [IO.File]::WriteAllText((Join-Path $directory 'wwwroot/LocalGPT.styles.css'), $css)
    $config = @{ runtimeOptions = @{ includedFrameworks = @(
        @{ name = 'Microsoft.NETCore.App'; version = $Core }
        @{ name = 'Microsoft.AspNetCore.App'; version = $AspNet }
    ) } } | ConvertTo-Json -Depth 5
    [IO.File]::WriteAllText((Join-Path $directory 'LocalGPT.runtimeconfig.json'), $config)
    $zip = [IO.Compression.ZipFile]::Open((Join-Path $directory 'app.zip'), [IO.Compression.ZipArchiveMode]::Create)
    try {
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('LocalGPT/LocalGPT.runtimeconfig.json').Open())
        try { $writer.Write($config) } finally { $writer.Dispose() }
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('LocalGPT/wwwroot/LocalGPT.styles.css').Open())
        try { $writer.Write($css) } finally { $writer.Dispose() }
    }
    finally { $zip.Dispose() }
}

function Test-PreviewIsolation {
    . (Join-Path $PSScriptRoot 'RepositoryBuildCleanup.Common.ps1')
    $project = Join-Path $root 'preview'
    $stylesheet = 'wwwroot/LocalGPT.styles.css'
    try {
        foreach ($kind in 'bin', 'obj') {
            foreach ($build in 'Debug', 'Release') {
                $folder = Join-Path (Join-Path (Join-Path $project $kind) $build) 'wwwroot'
                [void][IO.Directory]::CreateDirectory($folder)
                [IO.File]::WriteAllText((Join-Path $folder 'LocalGPT.styles.css'), $build)
            }
        }
        [IO.File]::WriteAllText((Join-Path $project 'Preview.csproj'), '<Project />')
        foreach ($pass in 1, 2) {
            $count = Clear-LocalGptProjectBuildState -SourceRoot $root -Configuration Release -IncludeBin
            if ($count -ne $(if ($pass -eq 1) { 2 } else { 0 })) { throw 'Unexpected release cleanup count.' }
            foreach ($kind in 'bin', 'obj') {
                $folder = Join-Path $project $kind
                if ((Test-Path -LiteralPath (Join-Path $folder 'Release')) -or
                    [IO.File]::ReadAllText((Join-Path (Join-Path $folder 'Debug') $stylesheet)) -cne 'Debug') {
                    throw 'Release cleanup changed the running Debug preview.'
                }
            }
        }
    }
    finally {
        if ([IO.Directory]::Exists($project)) { [IO.Directory]::Delete($project, $true) }
    }
}

# PowerShell changes location independently of the process working directory.
# Put a valid decoy in the latter so a wrong-file read cannot pass unnoticed.
try {
    Test-PreviewIsolation
    New-RuntimeFixture 'good' '10.0.16' '10.0.17'
    New-RuntimeFixture 'empty styles' '10.0.16' '10.0.16'
    New-RuntimeFixture 'old core' '10.0.15' '10.0.16'
    New-RuntimeFixture 'old web' '10.0.16' '10.0.15'
    New-RuntimeFixture 'other line' '10.0.16' '10.1.0'
    [Environment]::CurrentDirectory = Join-Path $root 'good'
    $failures = @()
    foreach ($case in @('good', 'old core', 'old web', 'other line', 'empty styles')) {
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
                    $expected = if ($case -eq 'empty styles') { '*missing required component styles*' } else { '*outside the reviewed*' }
                    if ($case -eq 'good' -or $_.Exception.Message -notlike $expected) { throw }
                }
            }
        }
        finally { Pop-Location }
    }
    if ($failures.Count -gt 0) { throw ($failures -join ', ') }
}
finally {
    [Environment]::CurrentDirectory = $priorDirectory
    foreach ($case in @('good', 'old core', 'old web', 'other line', 'empty styles')) {
        $directory = Join-Path $root $case
        if ([IO.Directory]::Exists($directory)) {
            [IO.File]::Delete((Join-Path $directory 'LocalGPT.runtimeconfig.json'))
            [IO.File]::Delete((Join-Path $directory 'app.zip'))
            [IO.File]::Delete((Join-Path $directory 'wwwroot/LocalGPT.styles.css'))
            [IO.Directory]::Delete((Join-Path $directory 'wwwroot'))
            [IO.Directory]::Delete($directory)
        }
    }
    if ([IO.Directory]::Exists($root)) { [IO.Directory]::Delete($root) }
}
Write-Host 'Release runtime location and servicing checks passed.'
