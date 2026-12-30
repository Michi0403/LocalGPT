[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ScratchRoot,
    [Parameter(Mandatory)][string]$RuntimeIdentifier
)

$build = Join-Path (Split-Path -Parent $PSScriptRoot) 'build'
$ErrorActionPreference = 'Stop'
$env:FUTURE2_BUILD_STORAGE_ROOT = Join-Path $ScratchRoot 'native-build-storage'
$env:LOCALGPT_HYPERLIGHT_BUILD_CACHE = Join-Path $env:FUTURE2_BUILD_STORAGE_ROOT 'hyperlight-build-cache'
$payload = Join-Path $ScratchRoot 'native-build-payload'
$null = [IO.Directory]::CreateDirectory($payload)
New-Item -ItemType File -Path (Join-Path $payload 'LocalGPT.dll') | Out-Null
& (Join-Path $build 'Install-BrowserCompilerForBuild.ps1') -OutputDirectory $payload
if (!(Test-Path -LiteralPath (Join-Path $payload 'wwwroot/browser-compiler/toolchain/manifest.json'))) { throw 'Browser compiler verification receipt is missing.' }
& (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $payload -Mode Release -LauncherOnly
& (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $payload -Mode Release -LauncherOnly -VerifyOnly
if (@(Get-ChildItem -LiteralPath $payload -Filter '*.cpio' -Recurse).Count) { throw 'Application build fetched guests.' }
$stale = Join-Path $payload 'hyperlight/runtimes/unexpected.cpio'
try {
    [IO.File]::WriteAllText($stale, 'invalid test fixture')
    $rejected = $false
    try {
        & (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $payload -Mode Release -LauncherOnly -VerifyOnly
    } catch {
        if ($_.Exception.Message -notlike 'Guest images cannot ship*') { throw }
        $rejected = $true
    }
    if (!$rejected) { throw 'The release accepted a stray guest image.' }
} finally {
    if (Test-Path -LiteralPath $stale) { Remove-Item -LiteralPath $stale -Force }
}
# Exercise the legacy offline input path locally. Only the launcher files can enter the publish tree.
$feed = Join-Path $ScratchRoot 'native-local-feed'
$restored = Join-Path $ScratchRoot 'native-restored-feed'
& (Join-Path $build 'New-HyperlightRuntimePackages.ps1') -OutputDirectory $feed -CacheDirectory (Join-Path $env:LOCALGPT_HYPERLIGHT_BUILD_CACHE 'downloads') -RuntimeIdentifier $RuntimeIdentifier
$version = (Get-Content -LiteralPath (Join-Path $feed 'PACKAGE-VERSION.txt') -Raw).Trim()
$package = "LocalGPT.Hyperlight.$RuntimeIdentifier.$version.nupkg"
$releaseFiles = @(& (Join-Path $build 'Resolve-HyperlightReleasePackageFiles.ps1') -RuntimeIdentifier $RuntimeIdentifier `
    -PackageVersion $version -ArtifactDirectory $feed -ResumeDirectory (Join-Path $ScratchRoot 'native-release-resume') `
    -DownloadCache (Join-Path $env:LOCALGPT_HYPERLIGHT_BUILD_CACHE 'downloads'))
$release = Join-Path $ScratchRoot 'native-release-bundle'
$null = [IO.Directory]::CreateDirectory($release)
foreach ($file in $releaseFiles) { Copy-Item -LiteralPath $file -Destination $release }
if ((Get-FileHash -LiteralPath (Join-Path $feed $package)).Hash -cne (Get-FileHash -LiteralPath (Join-Path $release $package)).Hash) {
    throw 'The verified Hyperlight NuGet was changed while staging the local test feed.'
}
[IO.File]::WriteAllText((Join-Path $release 'README.md'), 'Release documentation')
$checksums = foreach ($file in Get-ChildItem -LiteralPath $release -File) {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $file.FullName).Hash, $file.Name
}
$checksums | Set-Content -LiteralPath (Join-Path $release 'SHA256SUMS.txt') -Encoding ascii
& (Join-Path $build 'Restore-ReleaseToolchainArtifacts.ps1') -ArtifactDirectory $release -OutputDirectory $restored
$env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES = Join-Path $restored 'hyperlight-bundles'
$fromFeed = Join-Path $ScratchRoot 'native-feed-payload'
& (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $fromFeed -Mode Release -LauncherOnly
& (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $fromFeed -Mode Release -LauncherOnly -VerifyOnly
if (@(Get-ChildItem -LiteralPath $fromFeed -Filter '*.cpio' -Recurse).Count) { throw 'Offline feed copied guest data into the release.' }
