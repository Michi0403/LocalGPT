[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$ChecksumManifest,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string]$PackageVersion,
    [string[]]$RuntimeIdentifier
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$inputs = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'HyperlightRuntimePackages/inputs.json') -Raw | ConvertFrom-Json
$available = [string[]]@($inputs.drivers.PSObject.Properties.Name)
if (!$RuntimeIdentifier) { $RuntimeIdentifier = $available }
$RuntimeIdentifier = @($RuntimeIdentifier | Select-Object -Unique)
foreach ($rid in $RuntimeIdentifier) {
    if ($null -ne $inputs.unsupported.PSObject.Properties[$rid]) { throw "$rid is unsupported. $($inputs.unsupported.$rid)" }
    if ($rid -cnotin $available) { throw "Unknown Hyperlight target runtime identifier: $rid" }
}
if (!$PackageVersion) { $PackageVersion = $inputs.protocolVersion.TrimStart('v') }
if (!$Source.StartsWith('https://', [StringComparison]::OrdinalIgnoreCase)) {
    if (!(Test-Path -LiteralPath $Source -PathType Container)) {
        throw 'The package source must be a local directory or an HTTPS NuGet feed.'
    }
    $Source = (Resolve-Path -LiteralPath $Source).Path
}

$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Prepared bundle output already exists: $output" }
$outputParent = Split-Path -Parent $output
$null = [IO.Directory]::CreateDirectory($outputParent)
$work = Join-Path $outputParent ('.hyperlight-restore-' + [guid]::NewGuid().ToString('N'))

$checksums = @{}
foreach ($line in Get-Content -LiteralPath $ChecksumManifest) {
    if ($line -notmatch '^([a-fA-F0-9]{64})\s+\*?([A-Za-z0-9._-]+\.nupkg)$') { throw 'Invalid package checksum manifest line.' }
    if ($checksums.ContainsKey($Matches[2])) { throw "Duplicate checksum for $($Matches[2])." }
    $checksums[$Matches[2]] = $Matches[1]
}
$packageNames = foreach ($rid in $RuntimeIdentifier) {
    $id = "LocalGPT.Hyperlight.$rid"
    if (!$checksums.ContainsKey("$id.$PackageVersion.nupkg")) { throw "Missing checksum for $id $PackageVersion." }
    $id
}

try {
    $null = [IO.Directory]::CreateDirectory($work)
    $project = Join-Path $work 'Restore.csproj'
    $packages = Join-Path $work 'packages'
    $prepared = Join-Path $work 'prepared'
    $references = foreach ($id in $packageNames) { "    <PackageReference Include=`"$id`" Version=`"[$PackageVersion]`" />" }
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
  <ItemGroup>
$($references -join "`n")
  </ItemGroup>
</Project>
"@ | Set-Content -LiteralPath $project -Encoding UTF8
    & dotnet restore $project --source $Source --packages $packages --no-http-cache '-p:NuGetAudit=false'
    if ($LASTEXITCODE -ne 0) { throw 'Hyperlight NuGet restore failed.' }
    foreach ($rid in $RuntimeIdentifier) {
        $id = "localgpt.hyperlight.$rid"
        $restored = Join-Path $packages "$id/$($PackageVersion.ToLowerInvariant())"
        $packageFile = "$id.$($PackageVersion.ToLowerInvariant()).nupkg"
        $archive = Join-Path $restored $packageFile
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $checksums[$packageFile]) {
            throw "Package SHA-256 verification failed for $rid."
        }
        $bundle = Join-Path $prepared $rid
        $executableName = if ($rid.StartsWith('win-')) { 'hluk.exe' } else { 'hluk' }
        $license = 'hyperlight/licenses/Hyperlight-Unikraft-LICENSE.txt'
        $paths = @("hyperlight/bin/$executableName", 'hyperlight/runtimes/manifest.json', 'hyperlight/wabt/wabt.js', 'hyperlight/wabt/LICENSE', $license)
        $paths += @($inputs.guests.PSObject.Properties.Name | ForEach-Object { "hyperlight/runtimes/$_.cpio" })
        foreach ($path in $paths) {
            $sourceFile = Get-Item -LiteralPath (Join-Path $restored "tools/$path")
            if ($sourceFile.PSIsContainer -or ($sourceFile.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Use a regular unlinked Hyperlight payload: $path"
            }
            $file = Join-Path $bundle $path
            $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $file))
            [IO.File]::Copy($sourceFile.FullName, $file)
        }
        if ((Get-FileHash -LiteralPath (Join-Path $bundle $license) -Algorithm SHA256).Hash -ne $inputs.upstreamLicenseSha256) {
            throw "Hyperlight license verification failed for $rid."
        }
        if (![Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows) -and !$rid.StartsWith('win-')) {
            & chmod 755 (Join-Path $bundle "hyperlight/bin/$executableName")
            if ($LASTEXITCODE -ne 0) { throw "Could not set the executable mode for $rid." }
        }
        & (Join-Path $PSScriptRoot 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $bundle -Mode Release -TargetRuntimeIdentifier $rid -VerifyOnly
    }
    [IO.Directory]::Move($prepared, $output)
    Write-Host "Restored verified Hyperlight runtime bundles to $output."
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
