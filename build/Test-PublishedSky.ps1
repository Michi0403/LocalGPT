[CmdletBinding()]
param([Parameter(Mandatory)][string]$Site)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Site).Path
if (Test-Path -LiteralPath (Join-Path $root 'site-settings.json')) {
    throw 'Use an isolated site publish without operator settings.'
}
$start = [Diagnostics.ProcessStartInfo]::new('dotnet')
$start.WorkingDirectory = $root
$start.UseShellExecute = $false
$start.RedirectStandardOutput = $true
. (Join-Path $PSScriptRoot 'ProcessArguments.Common.ps1')
Set-PortableProcessArguments -StartInfo $start -Arguments @('LocalGPT.Public.dll', '--urls', 'http://127.0.0.1:0')
$start.EnvironmentVariables['Logging__LogLevel__Default'] = 'Warning'
$start.EnvironmentVariables['Logging__LogLevel__Microsoft.Hosting.Lifetime'] = 'Information'
$server = [Diagnostics.Process]::Start($start)
try {
    $port = $null
    $until = [DateTime]::UtcNow.AddSeconds(50)
    while (!$server.HasExited -and [DateTime]::UtcNow -lt $until) {
        $read = $server.StandardOutput.ReadLineAsync()
        if (!$read.Wait(50000)) { break }
        $line = $read.GetAwaiter().GetResult()
        if ($null -eq $line) { break }
        if ($line -match 'Now listening on: http://127\.0\.0\.1:(\d+)') { $port = $Matches[1]; break }
    }
    if (!$port) { throw 'The local published site did not start.' }
    $drain = $server.StandardOutput.ReadToEndAsync()
    foreach ($surface in @('site','docs')) {
        & node (Join-Path $PSScriptRoot 'Assert-DocfxSky.cjs') $surface $port
        if ($LASTEXITCODE) { throw "Edge sky validation failed for $surface." }
    }
}
finally {
    if (!$server.HasExited) { $server.Kill(); $server.WaitForExit() }
    $server.Dispose()
}
