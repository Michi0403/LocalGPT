[CmdletBinding()]
param([ValidateSet("Debug", "Release")][string]$Configuration = "Debug")

# Read-only component checks. No application startup, network calls, database, keys or settings files.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$assemblyPath = Join-Path $root "src/LocalGPT/bin/$Configuration/net10.0/LocalGPT.dll"
$runtime = @(dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft.AspNetCore.App 10\.' } | Select-Object -Last 1)
if ($runtime.Count -ne 1 -or $runtime[0] -notmatch '^Microsoft.AspNetCore.App (\S+) \[(.+)\]') {
    throw 'Install ASP.NET Core 10 and use PowerShell on .NET 10 to run the compiled LAN checks.'
}
$asp = Join-Path $Matches[2] $Matches[1]
[void][Reflection.Assembly]::LoadFrom((Join-Path $asp 'Microsoft.Extensions.Logging.Abstractions.dll'))
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $assemblyPath).Path)
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
$logger = [Microsoft.Extensions.Logging.Abstractions.NullLogger[LocalGPT.Services.NetworkCertificateService]]::Instance
$protection = if ([Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT) {
    [LocalGPT.Services.WindowsRuntimeSecretFileProtectionService]::new(
        [Microsoft.Extensions.Logging.Abstractions.NullLogger[LocalGPT.Services.WindowsRuntimeSecretFileProtectionService]]::Instance)
} else {
    [LocalGPT.Services.UnixRuntimeSecretFileProtectionService]::new(
        [Microsoft.Extensions.Logging.Abstractions.NullLogger[LocalGPT.Services.UnixRuntimeSecretFileProtectionService]]::Instance)
}
$service = [LocalGPT.Services.NetworkCertificateService]::new($logger, $protection)
$selectAddress = $service.GetType().GetMethod('SelectLanAddress', $flags)
if ($null -eq $selectAddress) { throw 'Missing compiled LAN lease selector.' }
$cases = @(
    @('fixed', '192.168.1.8', 24, '192.168.1.8', '192.168.1.8', '192.168.1.8'),
    @('renewed', '192.168.1.8', 24, '192.168.1.9', '192.168.1.9', '192.168.1.9'),
    @('Bonjour alias', '192.168.1.8', 24, '127.0.0.1,192.168.1.9', '192.168.1.9', '192.168.1.9'),
    @('only loopback', '192.168.1.8', 24, '127.0.0.1', '192.168.1.8', ''),
    @('stale DNS', '192.168.1.8', 24, '192.168.1.8', '192.168.1.9', ''),
    @('offline', '192.168.1.8', 24, '192.168.1.8', '', ''),
    @('no DNS', '192.168.1.8', 24, '', '192.168.1.8', ''),
    @('ambiguous', '192.168.1.8', 24, '192.168.1.8,192.168.1.9', '192.168.1.9', ''),
    @('other subnet', '192.168.1.8', 24, '192.168.2.9', '192.168.2.9', ''),
    @('private IPv6', 'fd12::1', 64, 'fd12::2', 'fd12::2', 'fd12::2'),
    @('other family', 'fd12::1', 64, '10.0.0.1', '10.0.0.1', ''),
    @('VPN', '100.64.1.1', 20, '100.64.2.2', '100.64.2.2', '100.64.2.2'),
    @('public', '10.0.0.1', 1, '8.8.8.8', '8.8.8.8', ''),
    @('wildcard', '10.0.0.1', 0, '10.1.1.1', '10.1.1.1', '')
)
foreach ($case in $cases) {
    $answers = [Net.IPAddress[]]@($case[3].Split(',') | Where-Object { $_ })
    $addresses = [Net.IPAddress[]]@($case[4].Split(',') | Where-Object { $_ })
    $actual = $selectAddress.Invoke($service, [object[]]@([Net.IPAddress]::Parse($case[1]), $case[2], $answers, $addresses))
    if ([string]$actual -ne $case[5]) { throw "Unexpected LAN lease decision for $($case[0])." }
}
Write-Host "Verified $($cases.Count) compiled private address decisions."
