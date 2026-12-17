[CmdletBinding(DefaultParameterSetName='Archive')]
param(
    [Parameter(Mandatory, ParameterSetName='Archive')][string]$Archive,
    [Parameter(Mandatory, ParameterSetName='Directory')][string]$PublishDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Check what the user will actually run, including resumed packages. A patched WinUI
# package or a patched host does not service an older self-contained ASP.NET Core app.
if ($PSCmdlet.ParameterSetName -eq 'Archive') {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $matchesFound = @($zip.Entries | Where-Object { $_.FullName -cmatch '^(?:[^/]+/)?LocalGPT\.runtimeconfig\.json$' })
        if ($matchesFound.Count -ne 1 -or $matchesFound[0].Length -gt 1MB) { throw 'Expected one LocalGPT runtime configuration in the application archive.' }
        $reader = [IO.StreamReader]::new($matchesFound[0].Open())
        try { $json = $reader.ReadToEnd() } finally { $reader.Dispose() }
    }
    finally { $zip.Dispose() }
}
else {
    $json = [IO.File]::ReadAllText((Join-Path $PublishDirectory 'LocalGPT.runtimeconfig.json'))
}
$config = ConvertFrom-Json -InputObject $json
foreach ($component in @('Microsoft.NETCore.App', 'Microsoft.AspNetCore.App')) {
    $runtime = @($config.runtimeOptions.includedFrameworks | Where-Object { $_.name -ceq $component })
    if ($runtime.Count -ne 1) { throw "Cannot verify the bundled $component runtime." }
    $version = [version]$runtime[0].version
    if ($version.Major -ne 10 -or $version.Minor -ne 0 -or $version -lt [version]'10.0.16') {
        throw "$component $version is outside the reviewed .NET 10 servicing range. Rebuild with .NET 10.0.16 or later in the 10.0 line (GHSA-rqwp-67g9-2w53)."
    }
    Write-Host "Verified bundled $component $version." -ForegroundColor DarkGreen
}
