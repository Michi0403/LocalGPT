[CmdletBinding()]
param([string]$LocalGptBin = (Join-Path $PSScriptRoot '../artifacts/benchmark-checks'))

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../build/ProcessArguments.Common.ps1')
$suite = (Get-Item -LiteralPath (Join-Path $LocalGptBin 'LocalGPT.dll')).FullName

function Test-BenchmarkCommand([string[]]$Options, [int]$ExpectedCode) {
    $start = [Diagnostics.ProcessStartInfo]::new('dotnet')
    $start.UseShellExecute = $false
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    Set-PortableProcessArguments -StartInfo $start -Arguments (@($suite, '--verify-benchmark') + $Options)
    $process = [Diagnostics.Process]::Start($start)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(90000)) { throw 'Benchmark command did not exit.' }
        $output = $stdout.GetAwaiter().GetResult()
        $diagnostic = $stderr.GetAwaiter().GetResult()
        if ($process.ExitCode -ne $ExpectedCode) { throw "Unexpected exit code for $($Options -join ' ')." }
        if ($ExpectedCode -eq 0) {
            if ($output -notmatch 'PASS .*declined local approval') { throw 'The scheduler suite did not run.' }
        }
        elseif (-not $diagnostic.Trim() -or $output -match '(?im)^pass') {
            throw 'Invalid arguments must show an error without running a different suite.'
        }
    }
    finally {
        if (-not $process.HasExited) { $process.Kill() }
        $process.Dispose()
    }
}

# The positive control prevents a regular build rejecting every invocation from satisfying this test.
Test-BenchmarkCommand @('--scheduler') 0
Test-BenchmarkCommand @('--scheduler-typo') 2
Test-BenchmarkCommand @('--scheduler', 'unexpected') 2
Test-BenchmarkCommand @('--public-council-results') 2
Test-BenchmarkCommand @('--verify-import') 2
Test-BenchmarkCommand @('--verify-import', 'db', 'selection', 'document', 'invalid-count', 'tag') 2
Test-BenchmarkCommand @('--replay-direct') 2
Test-BenchmarkCommand @('--check-stock-revision') 2
Test-BenchmarkCommand @('--neural', '--mixed-runtim') 2
Test-BenchmarkCommand @('--neural', '--planner-comparison', '--mixed-runtime') 2
Test-BenchmarkCommand @('--neural', '--strategy-drafts', '--mixed-runtime') 2
Test-BenchmarkCommand @('--workspace', '--portable-scenario') 2
Test-BenchmarkCommand @('--workspace', 'scratch', '--portable-typo') 2
Write-Host 'Passed the scheduler control and 12 invalid benchmark invocation checks.'
