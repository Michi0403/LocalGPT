param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$TargetRuntimeIdentifier = '',
    [ValidateSet('Developer','Release')][string]$Mode = 'Developer',
    [switch]$LauncherOnly,
    [switch]$VerifyOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Runtime images share the driver protocol of this pinned hluk release. Do not fetch "latest".
$version = 'v0.19.1'
$runtimeIds = @('python', 'dotnet-jit', 'powershell', 'node', 'quickjs', 'php', 'java', 'bash')
$catalog = Join-Path $PSScriptRoot 'HyperlightRuntimePackages/inputs.json'
$inputs = Get-Content -LiteralPath $catalog -Raw | ConvertFrom-Json
$license = 'hyperlight/licenses/Hyperlight-Unikraft-LICENSE.txt'

function Get-HostRuntimeIdentifier {
    $architecture = [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
    if ([System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows)) { return "win-$architecture" }
    if ([System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::OSX)) { return "osx-$architecture" }
    if ([System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Linux)) { return "linux-$architecture" }
    return "unknown-$architecture"
}

function Assert-PackageComplete([string]$Root) {
    $manifest = Join-Path $Root 'hyperlight/runtimes/manifest.json'
    if (-not (Test-Path -LiteralPath $manifest -PathType Leaf)) { return $false }
    try {
        $metadata = Get-Content -LiteralPath $manifest -Raw | ConvertFrom-Json
        if ($metadata.Version -ne $version -or $metadata.TargetRuntimeIdentifier -ne $effectiveTarget) { return $false }
        $binary = Join-Path $Root ('hyperlight/bin/' + $executableName)
        if (-not (Test-Path -LiteralPath $binary -PathType Leaf) -or (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash -ne $metadata.BinarySha256) { return $false }
        foreach ($id in $runtimeIds) {
            $architecture = if ($effectiveTarget.EndsWith('-arm64')) { 'arm64' } else { 'amd64' }
            $pin = $inputs.guests.$id.images.$architecture
            if ($pin -notmatch '^[a-f0-9]{64}$' -or $metadata.Images.$id -ne $pin) { return $false }
            if ($LauncherOnly) { continue }
            $image = Join-Path $Root ('hyperlight/runtimes/' + $id + '.cpio')
            if (-not (Test-Path -LiteralPath $image -PathType Leaf)) { return $false }
            if ((Get-FileHash -LiteralPath $image -Algorithm SHA256).Hash -ne $metadata.Images.$id) { return $false }
        }
        $compiler = Join-Path $Root 'hyperlight/wabt/wabt.js'
        $notice = Join-Path $Root $license
        return (Test-Path -LiteralPath (Join-Path $Root 'hyperlight/wabt/LICENSE') -PathType Leaf) -and
            (Test-Path -LiteralPath $compiler -PathType Leaf) -and
            ((Get-FileHash -LiteralPath $compiler -Algorithm SHA256).Hash -eq $inputs.wabt.compilerSha256) -and
            (Test-Path -LiteralPath $notice -PathType Leaf) -and
            ((Get-FileHash -LiteralPath $notice -Algorithm SHA256).Hash -eq $inputs.upstreamLicenseSha256)
    } catch { return $false }
}

$hostRid = Get-HostRuntimeIdentifier
$effectiveTarget = if ([string]::IsNullOrWhiteSpace($TargetRuntimeIdentifier)) { $hostRid } else { $TargetRuntimeIdentifier.Trim() }
$executableName = if ($effectiveTarget.StartsWith('win-', [StringComparison]::Ordinal)) { 'hluk.exe' } else { 'hluk' }
$unsupported = @('win-x86', 'osx-x64')
if ($LauncherOnly -and $Mode -eq 'Release' -and (Test-Path -LiteralPath $OutputDirectory -PathType Container)) {
    $guests = @(Get-ChildItem -LiteralPath $OutputDirectory -Recurse -File -Force |
        Where-Object { $_.Name -like '*.cpio' -or $_.Name -like 'LocalGPT.Hyperlight.*.nupkg' })
    if ($guests.Count -gt 0) { throw "Guest images cannot ship in the application. Review $($guests[0].FullName)." }
}
if ($effectiveTarget -in $unsupported) {
    Write-Warning "Hyperlight Unikraft $version has no supported $effectiveTarget guest host. LocalGPT remains buildable, but sandbox execution is unavailable for this RID; no native execution fallback."
    return
}
if ($effectiveTarget -notin @('win-x64','win-arm64','linux-x64','linux-arm64','osx-arm64')) {
    throw "Unrecognized Hyperlight guest target $effectiveTarget. Use a supported release runtime identifier."
}
$root = [IO.Path]::GetFullPath($OutputDirectory)
if (-not (Get-Command Get-FileHash -ErrorAction SilentlyContinue)) {
    Import-Module ([IO.Path]::Combine($PSHOME, 'Modules', 'Microsoft.PowerShell.Utility', 'Microsoft.PowerShell.Utility.psd1')) -ErrorAction Stop
}

function Set-OutputExecutableMode {
    if ($hostRid.StartsWith('win-') -or $effectiveTarget.StartsWith('win-')) { return }
    & chmod 755 (Join-Path $root "hyperlight/bin/$executableName")
    if ($LASTEXITCODE -ne 0) { throw 'chmod failed on the bundled Hyperlight executable.' }
}

if (Assert-PackageComplete $root) {
    if (-not $VerifyOnly) { Set-OutputExecutableMode }
    Write-Host "Verified Hyperlight $version and WABT for $effectiveTarget (launcher only: $LauncherOnly)."
    return
}
if ($VerifyOnly) {
    throw "Incomplete or invalid Hyperlight $version bundle for $effectiveTarget in $root. Check hluk, the target-specific SHA-256 receipt and WABT (launcher only: $LauncherOnly)."
}
function Copy-HyperlightBundle {
    $relativePaths = @("hyperlight/bin/$executableName", 'hyperlight/wabt/wabt.js', 'hyperlight/wabt/LICENSE', $license)
    if (!$LauncherOnly) { $relativePaths += @($runtimeIds | ForEach-Object { "hyperlight/runtimes/$_.cpio" }) }
    $relativePaths += 'hyperlight/runtimes/manifest.json'
    foreach ($relative in $relativePaths) {
        $destination = Join-Path $root $relative
        $null = [IO.Directory]::CreateDirectory((Split-Path -Parent $destination))
        Copy-Item -LiteralPath (Join-Path $prepared $relative) -Destination $destination -Force
    }
    if (!(Assert-PackageComplete $root)) { throw "Copied Hyperlight payload failed verification for $effectiveTarget." }
    Set-OutputExecutableMode
    Write-Host "Verified and staged the prepared Hyperlight $version bundle for $effectiveTarget."
}

$prepared = if ($env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES) {
    Join-Path $env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES $effectiveTarget
}
if (!$prepared -or !(Test-Path -LiteralPath $prepared -PathType Container)) {
    $cacheBase = if ($env:LOCALGPT_HYPERLIGHT_BUILD_CACHE) { $env:LOCALGPT_HYPERLIGHT_BUILD_CACHE }
        elseif ($env:FUTURE2_BUILD_STORAGE_ROOT) { Join-Path $env:FUTURE2_BUILD_STORAGE_ROOT 'hyperlight-build-cache' }
        else { Join-Path $PSScriptRoot '../artifacts/.build-storage/hyperlight-build-cache' }
    $cacheBase = [IO.Path]::GetFullPath($cacheBase)
    $catalogHash = (Get-FileHash -LiteralPath $catalog -Algorithm SHA256).Hash
    $kind = if ($LauncherOnly) { "launchers" } else { "bundles" }
    $bundleRoot = Join-Path $cacheBase "$kind/$catalogHash/$effectiveTarget"
    $prepared = Join-Path $bundleRoot $effectiveTarget
    $mutex = [Threading.Mutex]::new($false, "LocalGPT.Hyperlight.$catalogHash.$effectiveTarget")
    $locked = $false
    try {
        try { $locked = $mutex.WaitOne([TimeSpan]::FromMinutes(15)) }
        catch [Threading.AbandonedMutexException] { $locked = $true }
        if (!$locked) { throw "Timed out waiting for the Hyperlight build cache for $effectiveTarget." }
        if (!(Assert-PackageComplete $prepared)) {
            if (Test-Path -LiteralPath $bundleRoot) { Remove-Item -LiteralPath $bundleRoot -Recurse -Force }
            & (Join-Path $PSScriptRoot 'New-HyperlightRuntimeBundles.ps1') -OutputDirectory $bundleRoot `
                -CacheDirectory (Join-Path $cacheBase 'downloads') -RuntimeIdentifier $effectiveTarget -LauncherOnly:$LauncherOnly
        }
        if (!(Assert-PackageComplete $prepared)) { throw "The downloaded Hyperlight bundle failed verification for $effectiveTarget." }
        Copy-HyperlightBundle
    } finally {
        if ($locked) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
} else {
    if (!(Assert-PackageComplete $prepared)) {
        throw "The supplied Hyperlight bundle failed verification for $effectiveTarget in $prepared."
    }
    Copy-HyperlightBundle
}
