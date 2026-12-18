[CmdletBinding(DefaultParameterSetName='Archive')]
param(
    [Parameter(Mandatory, ParameterSetName='Archive')][string]$Archive,
    [Parameter(Mandatory, ParameterSetName='Directory')][string]$PublishDirectory
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$skyAssets = @{
    'wwwroot/css/docfx-stars.css' = 'src/LocalGPT.Public/wwwroot/docfx-stars.css'
    'wwwroot/js/docfx-sky.js' = 'docs/templates/localgpt/public/main.js'
    'wwwroot/js/localgpt-companion.js' = 'src/LocalGPT/wwwroot/js/localgpt-companion.js'
}
function Assert-SkyAsset([string]$Name, [string]$Text) {
    $source = Join-Path (Split-Path -Parent $PSScriptRoot) $skyAssets[$Name]
    $expected = [IO.File]::ReadAllText($source)
    if ($Text.Replace("`r`n","`n") -cne $expected.Replace("`r`n","`n")) {
        throw "Stale packaged sky asset: $Name"
    }
}

function Assert-ComponentStyles([string]$Css) {
    foreach ($selector in '.localgpt-assistant-rail', '.activity-grid', '.localgpt-rounded-action') {
        if ($Css.IndexOf($selector, [StringComparison]::Ordinal) -lt 0) {
            throw "LocalGPT.styles.css is missing required component styles for $selector."
        }
    }
}

# Check what the user will actually run, including resumed packages. A patched WinUI
# package or a patched host does not service an older self-contained ASP.NET Core app.
if ($PSCmdlet.ParameterSetName -eq 'Archive') {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    # Resolve relative paths in the caller's PowerShell location before using .NET I/O.
    $zip = [IO.Compression.ZipFile]::OpenRead((Get-Item -LiteralPath $Archive -Force).FullName)
    try {
        $matchesFound = @($zip.Entries | Where-Object { $_.FullName -cmatch '^(?:[^/]+/)?LocalGPT\.runtimeconfig\.json$' })
        if ($matchesFound.Count -ne 1 -or $matchesFound[0].Length -gt 1MB) { throw 'Expected one LocalGPT runtime configuration in the application archive.' }
        $reader = [IO.StreamReader]::new($matchesFound[0].Open())
        try { $json = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $folder = $matchesFound[0].FullName.Substring(0, $matchesFound[0].FullName.LastIndexOf('/') + 1)
        $styleEntries = @($zip.Entries | Where-Object { $_.FullName -ceq "${folder}wwwroot/LocalGPT.styles.css" })
        if ($styleEntries.Count -ne 1 -or $styleEntries[0].Length -gt 16MB) {
            throw 'Expected one LocalGPT.styles.css beside the packaged application.'
        }
        $reader = [IO.StreamReader]::new($styleEntries[0].Open())
        try { Assert-ComponentStyles $reader.ReadToEnd() } finally { $reader.Dispose() }
        foreach ($asset in $skyAssets.Keys) {
            $entries = @($zip.Entries | Where-Object { $_.FullName -ceq "$folder$asset" })
            if ($entries.Count -ne 1 -or $entries[0].Length -gt 2MB) { throw "Invalid packaged sky asset: $asset" }
            $reader = [IO.StreamReader]::new($entries[0].Open())
            try { Assert-SkyAsset $asset $reader.ReadToEnd() } finally { $reader.Dispose() }
        }
    }
    finally { $zip.Dispose() }
}
else {
    $styles = Get-Item -LiteralPath (Join-Path $PublishDirectory 'wwwroot/LocalGPT.styles.css') -Force
    Assert-ComponentStyles ([IO.File]::ReadAllText($styles.FullName))
    foreach ($asset in $skyAssets.Keys) {
        $path = Get-Item -LiteralPath (Join-Path $PublishDirectory $asset) -Force
        Assert-SkyAsset $asset ([IO.File]::ReadAllText($path.FullName))
    }
    $configPath = Join-Path $PublishDirectory 'LocalGPT.runtimeconfig.json'
    $json = [IO.File]::ReadAllText((Get-Item -LiteralPath $configPath -Force).FullName)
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
