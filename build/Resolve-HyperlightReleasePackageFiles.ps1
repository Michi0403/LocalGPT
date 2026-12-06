[CmdletBinding()]
param(
    [Parameter(Mandatory)][string[]]$RuntimeIdentifier,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string]$PackageVersion,
    [Parameter(Mandatory)][string]$ResumeDirectory,
    [Parameter(Mandatory)][string]$DownloadCache,
    [string]$ArtifactDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'HyperlightRuntimePackageInventory.Common.ps1')
$catalog = Join-Path $PSScriptRoot 'HyperlightRuntimePackages/inputs.json'
$inputs = Get-Content -LiteralPath $catalog -Raw | ConvertFrom-Json
$supported = @($inputs.drivers.PSObject.Properties.Name)
$sourceChecksums = if ($ArtifactDirectory) {
    Read-HyperlightRuntimePackageChecksums -ChecksumManifest (Join-Path $ArtifactDirectory 'SHA256SUMS.txt')
} else { @{} }

# The release checkout lock protects this cache. Preserve its bytes if assembly is retried.
$packageRoot = Join-Path $ResumeDirectory "hyperlight-nuget/$PackageVersion"
$null = [IO.Directory]::CreateDirectory($packageRoot)
foreach ($rid in $RuntimeIdentifier | Select-Object -Unique) {
    if ($rid -cnotin $supported) { throw "Unsupported Hyperlight release package target: $rid" }
    $name = "LocalGPT.Hyperlight.$rid.$PackageVersion.nupkg"
    if ($sourceChecksums.ContainsKey($name)) {
        $package = Join-Path $ArtifactDirectory $name
        if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $sourceChecksums[$name]) {
            throw "SHA-256 verification failed for release asset $name."
        }
        [IO.Path]::GetFullPath($package)
        continue
    }

    $feed = Join-Path $packageRoot $rid
    $package = Join-Path $feed $name
    $manifest = Join-Path $feed 'SHA256SUMS.txt'
    $valid = $false
    if ((Test-Path -LiteralPath $package -PathType Leaf) -and (Test-Path -LiteralPath $manifest -PathType Leaf)) {
        try {
            $checksums = Read-HyperlightRuntimePackageChecksums -ChecksumManifest $manifest
            $valid = $checksums.ContainsKey($name) -and (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -eq $checksums[$name]
        } catch { Write-Warning "Rebuilding the incomplete Hyperlight release feed for ${rid}: $($_.Exception.Message)" }
    }
    if (!$valid) {
        if (Test-Path -LiteralPath $feed) { Remove-Item -LiteralPath $feed -Recurse -Force }
        & (Join-Path $PSScriptRoot 'New-HyperlightRuntimePackages.ps1') -OutputDirectory $feed -CacheDirectory $DownloadCache -RuntimeIdentifier $rid -PackageVersion $PackageVersion | Out-Host
    }
    [IO.Path]::GetFullPath((Get-Item -LiteralPath $package).FullName)
}
$versionPath = Join-Path $packageRoot 'PACKAGE-VERSION.txt'
[IO.File]::WriteAllText($versionPath, "$PackageVersion`n", [Text.Encoding]::ASCII)
$inputsPath = Join-Path $packageRoot 'inputs.json'
Copy-Item -LiteralPath $catalog -Destination $inputsPath -Force
[IO.Path]::GetFullPath($versionPath)
[IO.Path]::GetFullPath($inputsPath)
