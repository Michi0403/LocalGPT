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
& (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $payload -Mode Release
& (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $payload -Mode Release -VerifyOnly
$feed = Join-Path $ScratchRoot 'native-local-feed'
$restored = Join-Path $ScratchRoot 'native-restored-feed'
& (Join-Path $build 'New-HyperlightRuntimePackages.ps1') -OutputDirectory $feed -CacheDirectory (Join-Path $env:LOCALGPT_HYPERLIGHT_BUILD_CACHE 'downloads') -RuntimeIdentifier $RuntimeIdentifier
& (Join-Path $build 'Restore-ReleaseToolchainArtifacts.ps1') -ArtifactDirectory $feed -OutputDirectory $restored
$env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES = Join-Path $restored 'hyperlight-bundles'
$fromFeed = Join-Path $ScratchRoot 'native-feed-payload'
& (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $fromFeed -Mode Release
& (Join-Path $build 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $fromFeed -Mode Release -VerifyOnly
