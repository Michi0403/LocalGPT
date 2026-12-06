[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$CacheDirectory,
    [string[]]$RuntimeIdentifier,
    [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string]$PackageVersion
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$packageFiles = Join-Path $PSScriptRoot 'HyperlightRuntimePackages'
$inputs = Get-Content -LiteralPath (Join-Path $packageFiles 'inputs.json') -Raw | ConvertFrom-Json
$available = [string[]]@($inputs.drivers.PSObject.Properties.Name)
if (!$RuntimeIdentifier) {
    $RuntimeIdentifier = $available
    if (-not [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) {
        $RuntimeIdentifier = @($RuntimeIdentifier | Where-Object { $_ -ne 'osx-arm64' })
    }
}
$RuntimeIdentifier = @($RuntimeIdentifier | Select-Object -Unique)
if (!$PackageVersion) { $PackageVersion = $inputs.protocolVersion.TrimStart('v') }

$output = [IO.Path]::GetFullPath($OutputDirectory)
$cache = [IO.Path]::GetFullPath($CacheDirectory)
if (Test-Path -LiteralPath $output) { throw "Package output already exists: $output" }
$outputParent = Split-Path -Parent $output
$null = [IO.Directory]::CreateDirectory($outputParent)
$null = [IO.Directory]::CreateDirectory($cache)
$work = Join-Path $outputParent ('.hyperlight-pack-' + [guid]::NewGuid().ToString('N'))

try {
    $null = [IO.Directory]::CreateDirectory($work)
    $feed = Join-Path $work 'feed'
    $null = [IO.Directory]::CreateDirectory($feed)
    $bundles = Join-Path $work 'bundles'
    & (Join-Path $PSScriptRoot 'New-HyperlightRuntimeBundles.ps1') -OutputDirectory $bundles -CacheDirectory $cache -RuntimeIdentifier $RuntimeIdentifier
    foreach ($rid in $RuntimeIdentifier) {
        $bundle = Join-Path $bundles $rid
        $project = Join-Path $packageFiles 'HyperlightRuntimePackage.csproj'
        & dotnet pack $project -c Release -o $feed "-p:PackageVersion=$PackageVersion" "-p:BundleRid=$rid" "-p:BundleRoot=$bundle" "-p:BaseIntermediateOutputPath=$work/obj/$rid/" "-p:BaseOutputPath=$work/bin/$rid/" '-p:NuGetAudit=false'
        if ($LASTEXITCODE -ne 0) { throw "NuGet pack failed for $rid." }
    }
    Copy-Item -LiteralPath (Join-Path $packageFiles 'inputs.json') -Destination $feed
    Set-Content -LiteralPath (Join-Path $feed 'PACKAGE-VERSION.txt') -Value $PackageVersion -Encoding ascii
    $checksums = foreach ($package in Get-ChildItem -LiteralPath $feed -Filter '*.nupkg' | Sort-Object Name) {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $package.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $package.Name
    }
    $checksums | Set-Content -LiteralPath (Join-Path $feed 'SHA256SUMS.txt') -Encoding ascii
    [IO.Directory]::Move($feed, $output)
    Write-Host "Created verified Hyperlight runtime NuGet packages in $output."
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
