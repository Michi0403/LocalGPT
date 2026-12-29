param(
    [switch]$CompileOnly,
    [ValidateSet("all", "all-rids", "win-x64", "win-x86", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64")]
    [string]$Runtime = "all",
    [ValidateSet("Release", "Debug")]
    [string]$Configuration = "Release",
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$WireProtocolVersion = "2.1.1",
    [string]$WireProtocolPackageUrl = "",
    [switch]$UseBundledWireProtocolPackage,
    [switch]$IncludeWindowsWrapper,
    [switch]$UseContainerPackaging,
    [switch]$ProvisionNativePackagingTools,
    [switch]$RequireOptionalNativePackages,
    [switch]$AllowUnsignedMacPackages,
    [string]$DocumentationCacheRoot = "",
    [switch]$DisableDocumentationToolProvisioning,
    [string]$ReleaseOutputRoot = "",
    [string]$ToolchainArtifactsDirectory = "",
    [switch]$ForceRebuildArtifacts,
    [switch]$AllowMissingDevExpressLicense,
    [ValidateSet("Auto", "Off", "Require")]
    [string]$WslLinux = "Auto",
    [string]$WslDistribution = "",
    [ValidateSet("IfStarted", "Always", "Never")]
    [string]$WslShutdown = "IfStarted",
    [switch]$ProvisionWslBuildTools,
    [switch]$KeepWslBuildTree,
    [switch]$WslChildBuild,
    [switch]$SkipReleaseBundle,
    [string]$PreparedDocumentationRoot = "",
    [ValidateSet('None', 'Update', 'UpdateWithSudo')][string]$DotNetWorkloads = 'None',
    [ValidateSet('Auto','Require','Off')][string]$LinuxPackageTests = 'Auto',
    [ValidateSet('Auto','Require','Off')][string]$ArchPackage = 'Auto',
    [switch]$IncludeFlatpak,
    [string]$WireProtocolPackagePath = "",
    [string]$WireProtocolPackageSha256 = "",
    [switch]$SkipLinux
)

$ErrorActionPreference = "Stop"
# File-provider progress is deliberately suppressed. Recursive Remove-Item progress races with
# DocFX/Spectre rendering and can report impossible file/byte totals in the shared terminal.
$ProgressPreference = "SilentlyContinue"
Set-StrictMode -Version Latest

function Initialize-BuildConsoleEncoding {
    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) {
        $utf8 = New-Object Text.UTF8Encoding($false)
        [Console]::InputEncoding = $utf8
        [Console]::OutputEncoding = $utf8
        $global:OutputEncoding = $utf8
    }
}
Initialize-BuildConsoleEncoding

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
if ($SkipLinux -and ($Runtime -ne 'all' -or $CompileOnly -or $IncludeFlatpak -or $WslChildBuild -or
    $WslLinux -eq 'Require' -or $ProvisionWslBuildTools -or $LinuxPackageTests -eq 'Require' -or $ArchPackage -eq 'Require' -or
    [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Linux))) {
    throw 'Use -SkipLinux only with -Runtime all on macOS or Windows and without required Linux or WSL steps.'
}
if ($IncludeFlatpak) {
    if ($CompileOnly -or $Runtime -cnotin @('all','linux-x64','linux-arm64') -or
        ![Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Linux)) {
        throw 'Use -IncludeFlatpak for a full Linux build with all or one Linux -Runtime.'
    }
    $flatpakTargets = if ($Runtime -eq 'all') { 'linux-x64','linux-arm64' } else { $Runtime }
    foreach ($target in $flatpakTargets) {
        & (Join-Path $root 'build/flatpak/Build-Flatpak.ps1') -Rid $target -CheckHost
    }
}
. (Join-Path $root 'build/RepositoryBuildLock.Common.ps1')
$repositoryBuildLock = Enter-LocalGptRepositoryBuildLock -RepositoryRoot $root -Operation 'the release build'
$restoredToolchains = $null
$suppliedHyperlightPackageVersion = ''
$downloadedBrowserInputs = $null
$previousBrowserSdk = $env:LOCALGPT_BROWSER_COMPILER_SDK
$previousBrowserClang = $env:LOCALGPT_BROWSER_COMPILER_CLANG
$previousPreparedHyperlightRoot = $env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES
try {
$buildStorageScript = Join-Path $root 'build/RepositoryBuildStorage.Common.ps1'
if (-not (Test-Path -LiteralPath $buildStorageScript -PathType Leaf)) { throw "Repository build-storage helper is missing: $buildStorageScript" }
. $buildStorageScript
$buildStorage = Initialize-Future2RepositoryBuildStorage -RepositoryRoot $root -DocumentationCacheRoot $DocumentationCacheRoot
if ([string]::IsNullOrWhiteSpace($env:LOCALGPT_HYPERLIGHT_BUILD_CACHE)) {
    $env:LOCALGPT_HYPERLIGHT_BUILD_CACHE = Join-Path $buildStorage.Root 'hyperlight-build-cache'
}
Write-Host "[Build stage: preflight] LocalGPT: configuration=$Configuration; runtime=$Runtime; compileOnly=$CompileOnly." -ForegroundColor Cyan
if ($ToolchainArtifactsDirectory) {
    $restoredToolchains = Join-Path $buildStorage.Temp ('release-toolchains-' + [guid]::NewGuid().ToString('N'))
    & (Join-Path $root 'build/Restore-ReleaseToolchainArtifacts.ps1') -ArtifactDirectory $ToolchainArtifactsDirectory -OutputDirectory $restoredToolchains
    $suppliedHyperlightPackageVersion = (Get-Content -LiteralPath (Join-Path $ToolchainArtifactsDirectory 'PACKAGE-VERSION.txt') -Raw).Trim()
    $env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES = Join-Path $restoredToolchains 'hyperlight-bundles'
}
$browserInputs = @{
    ArchiveDirectory = Join-Path $buildStorage.Root 'browser-compiler/archives'
    TemporaryDirectory = $buildStorage.Temp
}
if ($restoredToolchains) { $browserInputs.PreparedDirectory = Join-Path $restoredToolchains 'browser-compiler' }
$resolvedBrowserInputs = & (Join-Path $root 'build/Resolve-BrowserCompilerBuildInputs.ps1') @browserInputs
$downloadedBrowserInputs = $resolvedBrowserInputs.TemporaryDirectory
$browserCompilerSdk = $resolvedBrowserInputs.Sdk
$browserCompilerClang = $resolvedBrowserInputs.Clang
$env:LOCALGPT_BROWSER_COMPILER_SDK = $browserCompilerSdk
$env:LOCALGPT_BROWSER_COMPILER_CLANG = $browserCompilerClang
if ($CompileOnly) {
    $compileTargets = if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) {
        'src/LocalGPTWebviewWrapper.sln'
    }
    else {
        'src/LocalGPT/LocalGPT.csproj'
        'src/LocalGPTInstallerConsole/LocalGPTInstallerConsole.csproj'
    }
    & (Join-Path $root 'build/Invoke-ReleaseCompileValidation.ps1') -Target $compileTargets -Configuration $Configuration -DotNetWorkloads $DotNetWorkloads
    return
}
& (Join-Path $root 'build/Assert-ThirdPartyNotices.ps1') -RepositoryRoot $root
$nodeRuntimeCommonScript = Join-Path $root 'build/NodeRuntime.Common.ps1'
if (-not (Test-Path -LiteralPath $nodeRuntimeCommonScript -PathType Leaf)) { throw "Documentation runtime helper is missing: $nodeRuntimeCommonScript" }
. $nodeRuntimeCommonScript
$wslCommonScript = Join-Path $root 'build/WslRelease.Common.ps1'
if (-not (Test-Path -LiteralPath $wslCommonScript -PathType Leaf)) { throw "WSL release helper is missing: $wslCommonScript" }
. $wslCommonScript
& (Join-Path $root 'build/Assert-PowerShellCompatibility.ps1')
. (Join-Path $root 'build/ReleaseSourceFingerprint.Common.ps1')
& (Join-Path $root 'build/Assert-ReleaseSourceFingerprint.ps1')
& (Join-Path $root 'build/Assert-ProjectVersionResolution.ps1')
# Check platform ownership and sandbox isolation before licensing/Node provisioning:
# the same contracts must fail early on every release host, not after setup work.
& (Join-Path $root 'build/Assert-CrossPlatformBoundaries.ps1')
& (Join-Path $root 'build/Assert-SessionSandboxIsolation.ps1')
& (Join-Path $root 'build/Assert-NetworkCertificateContract.ps1')
& (Join-Path $root 'build/Assert-InteractiveFormsAndPairing.ps1')
& (Join-Path $root 'build/Assert-RazorFormEncapsulation.ps1')
& (Join-Path $root 'build/Initialize-BuildPrerequisites.ps1') -AllowMissingDevExpressLicense:$AllowMissingDevExpressLicense -SkipDocumentationNodeProvisioning:($WslChildBuild -and -not [string]::IsNullOrWhiteSpace($PreparedDocumentationRoot))
& (Join-Path $root 'build/Initialize-DotNetBuildTools.ps1') -ToolManifest '.config/dotnet-tools.json' -DotNetWorkloads $DotNetWorkloads
Write-Host "Refreshing reviewed LocalGPT frontend SHA-256 inventory before the ordered CLI build..." -ForegroundColor DarkCyan
& (Join-Path $root 'build/Update-JavaScriptDiagnosticsManifest.ps1')
& (Join-Path $root 'build/Assert-JavaScriptDiagnostics.ps1')
# Confirm the service-owned text policy with the same guard used by MSBuild.
# Its uninitialized exception-set regression must never be hidden behind a
# later expensive release stage or a different platform's build ordering.
& (Join-Path $root 'build/Assert-TextServiceOwnership.ps1')
# Audit authored image/CSS assets before cleaning bin/obj, signing checks, SDK
# compilation or the long documentation render. MSBuild also runs this guard.
# A Git checkout missing an ignored image must fail here with the exact path.
& (Join-Path $root 'build/Assert-StaticWebAssets.ps1')
. (Join-Path $root 'build/RepositoryBuildCleanup.Common.ps1')
function Clear-RepositoryReleaseBuildState {
    param([switch]$BestEffort)
    Clear-LocalGptProjectBuildState -SourceRoot (Join-Path $root 'src') -Configuration $Configuration -IncludeBin -BestEffort:$BestEffort
}

Write-Host "[Build stage: preflight] LocalGPT: release-entrypoint checks complete; MSBuild architecture gates still run during compilation." -ForegroundColor Green
Write-Host "[Build stage: compile] LocalGPT: preparing authoritative build inputs." -ForegroundColor Cyan
Write-Host "Clearing repository-local $Configuration bin/obj build state for the authoritative release build..." -ForegroundColor Cyan
$clearedBuildStateCount = Clear-RepositoryReleaseBuildState
Write-Host "Cleared $clearedBuildStateCount repository-local $Configuration bin/obj director$(if ($clearedBuildStateCount -eq 1) { 'y' } else { 'ies' }). Durable documentation caches outside bin/obj were preserved." -ForegroundColor DarkCyan
$solutionRoot = Join-Path $root "src"
$configuredReleaseOutputRoot = if (-not [string]::IsNullOrWhiteSpace($ReleaseOutputRoot)) { $ReleaseOutputRoot } else { [string]$env:FUTURE2_RELEASE_OUTPUT_ROOT }
$artifacts = if (-not [string]::IsNullOrWhiteSpace($configuredReleaseOutputRoot)) { [IO.Path]::GetFullPath($configuredReleaseOutputRoot) } else {
    $defaultReleaseDirectory = if ($AllowUnsignedMacPackages -and [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) {
        'artifacts/release-local'
    } else {
        'artifacts/release'
    }
    Join-Path $root $defaultReleaseDirectory
}
# A release output *root* must not be a directory already labelled with a
# different semantic version. Otherwise a 6.1.x build can silently publish under
# a historic 6.0.x directory when its caller retains an old environment override.
$releaseOutputLeaf = [IO.Path]::GetFileName($artifacts.TrimEnd([char[]]@('\', '/')))
if ($releaseOutputLeaf -match '^\d+\.\d+\.\d+$') {
    throw "ReleaseOutputRoot '$artifacts' points to a version directory '$releaseOutputLeaf', not a release output root. Select its parent instead; the build creates its own current-version directory."
}
$packageDirectory = Join-Path $root "packages"
$appProject = Join-Path $solutionRoot "LocalGPT/LocalGPT.csproj"
$setupProject = Join-Path $solutionRoot "LocalGPTInstallerConsole/LocalGPTInstallerConsole.csproj"
$wrapperProject = Join-Path $solutionRoot "LocalGPTWebviewWrapper/LocalGPTWebviewWrapper.csproj"
$wireProject = Join-Path $solutionRoot "LocalGPT.WireProtocolVersion/LocalGPT.WireProtocolVersion.csproj"
$documentationScript = Join-Path $root "build/Build-Documentation.ps1"
$pagesSnapshotScript = Join-Path $root "build/Update-GitHubPagesSnapshot.ps1"
$pagesSnapshotArchive = Join-Path $root ".github/pages/localgpt-kawaii-docs.zip"
$wirePackageName = "LocalGPT.WireProtocolVersion.$WireProtocolVersion.nupkg"
$wirePackage = Join-Path $packageDirectory $wirePackageName
$sharedWirePackageDirectory = Join-Path $buildStorage.Root 'shared-package-cache/LocalGPT/NuGet'
$documentationToolCacheBase = Get-LocalGptDocumentationToolCacheRoot -FallbackRoot (Join-Path $root 'docs/.tools')
$documentationCacheRoot = Join-Path $buildStorage.Temp "lg-docs-$([guid]::NewGuid().ToString('N'))"
$documentationPrepared = $false
$releaseZipPaths = New-Object 'System.Collections.Generic.List[string]'
$deferMacNotarization = $false
# The release packaging NuGet version is owned by its project, not by a
# second constant in the release coordinator. This remains independent of
# the LocalGPT application version and the 1-Wire protocol package version.
$releasePackagingProject = Join-Path $solutionRoot 'LocalGPT.ReleasePackaging/LocalGPT.ReleasePackaging.csproj'
if (-not (Test-Path -LiteralPath $releasePackagingProject -PathType Leaf)) {
    throw "Required release-packaging project is missing: $releasePackagingProject"
}
[xml]$releasePackagingProjectXml = Get-Content -LiteralPath $releasePackagingProject -Raw
$releasePackagingVersion = [string]$releasePackagingProjectXml.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($releasePackagingVersion)) {
    throw "LocalGPT.ReleasePackaging must declare a package version in its project."
}
Write-Host "LocalGPT.ReleasePackaging version $releasePackagingVersion resolved from its project." -ForegroundColor DarkCyan
$releasePackagingPackageName = "LocalGPT.ReleasePackaging.$releasePackagingVersion.nupkg"
$releasePackagingPackage = Join-Path $packageDirectory $releasePackagingPackageName
$thirdPartyNoticesPath = Join-Path $root 'THIRD-PARTY-NOTICES.txt'
$releasePackagingTool = $null
$nativeReleasePackagingScript = Join-Path $root 'build/NativeReleasePackaging.ps1'

function Invoke-DotNet {
    param([Parameter(Mandatory)][string[]]$Arguments, [Parameter(Mandatory)][string]$FailureMessage)
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) { throw $FailureMessage }
}

function Get-ReleaseHostFamily {
    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) { return 'Windows' }
    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Linux)) { return 'Linux' }
    if ([Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) { return 'macOS' }
    throw 'Unsupported release host. LocalGPT release builds support Windows, Linux, and macOS.'
}

function Get-HostDefaultRuntimes([string]$HostFamily, [switch]$WithoutLinux) {
    switch ($HostFamily) {
        'Windows' { return @('win-x64', 'win-x86', 'win-arm64') }
        'Linux'   {
            if ($WithoutLinux) { throw 'A Linux host requires Linux release targets.' }
            return @('linux-x64', 'linux-arm64')
        }
        'macOS'   {
            'osx-x64', 'osx-arm64'
            if (!$WithoutLinux) { 'linux-x64', 'linux-arm64' }
            'win-x64', 'win-x86', 'win-arm64'
        }
        default { throw "Unknown release host: $HostFamily" }
    }
}

function Assert-LocalGptDocumentationPayload {
    param(
        [Parameter(Mandatory)][string]$DocumentationRoot,
        [Parameter(Mandatory)][string]$Version,
        [switch]$RequirePhysicalPdf
    )
    $requiredArtifacts = @(
        (Join-Path $DocumentationRoot "index.html"),
        (Join-Path $DocumentationRoot "documentation-status.json"),
        (Join-Path $DocumentationRoot "LocalGPT.xml"),
        (Join-Path $DocumentationRoot "LocalGPT-$Version.pdf")
    )
    foreach ($requiredArtifact in $requiredArtifacts) {
        if (-not (Test-Path -LiteralPath $requiredArtifact -PathType Leaf)) {
            throw "Published LocalGPT documentation is incomplete: $requiredArtifact"
        }
    }

    $statusPath = Join-Path $DocumentationRoot "documentation-status.json"
    $status = Get-Content -LiteralPath $statusPath -Raw | ConvertFrom-Json
    if (-not [string]::Equals([string]$status.version, $Version, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Published LocalGPT documentation version '$($status.version)' does not match application version '$Version'."
    }
    $versionedPdfs = @(Get-ChildItem -LiteralPath $DocumentationRoot -File -Filter 'LocalGPT-*.pdf' -ErrorAction SilentlyContinue)
    $versionedPdfNames = @($versionedPdfs | ForEach-Object { $_.Name })
    $versionedPdfDisplay = if ($versionedPdfNames.Count -eq 0) { '<none>' } else { $versionedPdfNames -join ', ' }
    if ($versionedPdfs.Count -ne 1 -or -not [string]::Equals($versionedPdfs[0].Name, "LocalGPT-$Version.pdf", [StringComparison]::OrdinalIgnoreCase)) {
        throw "Published LocalGPT documentation must contain exactly one current embedded PDF (LocalGPT-$Version.pdf). Found: $versionedPdfDisplay"
    }
    $apiIndex = Join-Path $DocumentationRoot 'api/index.html'
    if (-not (Test-Path -LiteralPath $apiIndex -PathType Leaf)) { throw "Published LocalGPT documentation is missing api/index.html: $apiIndex" }
    $physicalApiHtmlCount = @(Get-ChildItem -LiteralPath (Join-Path $DocumentationRoot 'api') -Filter '*.html' -File -Recurse -ErrorAction SilentlyContinue).Count
    if ($physicalApiHtmlCount -le 1) { throw "Published LocalGPT documentation API directory is physically incomplete ($physicalApiHtmlCount HTML file(s))." }
    if ([string]$status.documentationMode -ne "docfx") { throw "Published LocalGPT documentation did not use the DocFX modern site." }
    $browserBackedPdfModes = @("html-browser-print", "html-browser-print-compatibility", "html-browser-chunked")
    if ([string]$status.pdfMode -notin @($browserBackedPdfModes + "docfx-pdf-plugin")) { throw "Published LocalGPT documentation does not contain the complete HTML-backed documentation PDF." }
    $acceptedPdfAccessibilityModes = if ([string]$status.pdfMode -eq "html-browser-print" -and [string]$status.pdfCompressionMode -eq "browser-native") {
        @("tagged-pdf-required")
    } elseif ([string]$status.pdfMode -eq "html-browser-print" -and [string]$status.pdfCompressionMode -in @("cached-validated-pdf", "published-validated-pdf")) {
        # Reuse preserves the validated PDF and accessibility result but records its source
        # rather than the original compression mode. A cached browser-native tagged PDF and a cached post-processed
        # HTML-fallback PDF are therefore both valid, while unknown/unavailable accessibility states remain rejected.
        @("tagged-pdf-required", "html-accessibility-fallback")
    } else {
        @("html-accessibility-fallback")
    }
    if ([string]$status.pdfAccessibilityMode -notin $acceptedPdfAccessibilityModes) { throw "Published LocalGPT documentation has an unexpected PDF accessibility mode '$($status.pdfAccessibilityMode)' for PDF mode '$($status.pdfMode)' and compression mode '$($status.pdfCompressionMode)'." }
    if ([string]$status.pdfMode -in $browserBackedPdfModes -and [int]$status.pdfSourcePageCount -lt 10) { throw "The LocalGPT documentation PDF did not include the expected HTML page set." }
    if ([string]$status.pdfMode -in $browserBackedPdfModes -and [int]$status.apiHtmlCount -gt 0 -and [int]$status.pdfSourcePageCount -lt [int]$status.apiHtmlCount) { throw "The LocalGPT documentation PDF omitted generated API pages." }
    if (-not ([bool]$status.completeApiReference)) { throw "Published LocalGPT documentation is missing the complete XML-generated API reference." }
    if (-not ([bool]$status.htmlPreflightValidated)) { throw "Published LocalGPT documentation did not pass the pre-PDF HTML accessibility/link preflight." }
    if ([int]$status.unresolvedAssemblyReferenceCount -ne 0) { throw "Published LocalGPT documentation contains unresolved assembly references: $($status.unresolvedAssemblyReferences -join ', ')" }
    if ([int]$status.apiYamlCount -le 1 -or [int]$status.apiHtmlCount -le 1) { throw "Published LocalGPT documentation contains an incomplete API graph." }
    if ([long]$status.pdfBytes -lt 1048576) { throw "Published LocalGPT documentation contains an unexpectedly small PDF." }
    if ([int]$status.pdfCandidateCount -lt 1 -or [string]::IsNullOrWhiteSpace([string]$status.pdfGeneratedSourcePath)) { throw "Published LocalGPT documentation did not record a real documentation PDF source." }
    if (-not ([bool]$status.pdfAvailable)) { throw "Runtime documentation status must declare pdfAvailable=true because the compressed handbook is embedded." }
    if (-not ([bool]$status.runtimePdfPublished)) { throw "Runtime documentation status must declare runtimePdfPublished=true because the compressed handbook is embedded." }
    if (-not [string]::Equals([string]$status.releasePdfFileName, "LocalGPT-$Version.pdf", [StringComparison]::OrdinalIgnoreCase)) { throw "Runtime documentation did not preserve the embedded PDF identity." }
    if ([long]$status.releasePdfBytes -lt 1048576) { throw "Runtime documentation did not preserve the embedded PDF size metadata." }
    $physicalPdf = Get-Item -LiteralPath (Join-Path $DocumentationRoot "LocalGPT-$Version.pdf")
    if ([long]$physicalPdf.Length -ne [long]$status.pdfBytes) { throw "Embedded LocalGPT PDF byte size does not match documentation-status.json." }

    Write-Host "Verified complete LocalGPT $Version DocFX modern HTML and compressed embedded PDF documentation in $DocumentationRoot" -ForegroundColor Green
}

$appVersion = & (Join-Path $root 'build/Get-ProjectVersion.ps1') -ProjectPath $appProject
$setupVersion = & (Join-Path $root 'build/Get-ProjectVersion.ps1') -ProjectPath $setupProject
# The paired Undersuperiority Series title is display metadata. Tags and package names stay numeric.
$releaseAnimal = ([xml](Get-Content -LiteralPath $appProject -Raw -Encoding UTF8)).SelectSingleNode('/Project/PropertyGroup/ReleaseCodename')
if ($null -eq $releaseAnimal -or [string]::IsNullOrWhiteSpace($releaseAnimal.InnerText)) {
    Write-Warning 'Choose the paired animal codename for this release.'
}
else {
    $releaseTitle = "LocalGPT $appVersion $([char]0x00B7) $($releaseAnimal.InnerText.Trim())"
    Write-Host "GitHub release title   $releaseTitle"
    $releaseNotesPath = Join-Path $root 'RELEASE.md'
    if (-not (Test-Path -LiteralPath $releaseNotesPath -PathType Leaf) -or
        (Get-Content -LiteralPath $releaseNotesPath -Encoding UTF8 -TotalCount 1) -cne "# $releaseTitle") {
        Write-Warning 'Check the release notes heading against the application version and animal codename.'
    }
}
# Every publish below passes these versions explicitly, so a csproj edit during a long release run cannot mix versions between RIDs.
if ($appVersion -notmatch '^\d+\.[0-9]\.[0-9]$') {
    throw "LocalGPT application release version '$appVersion' must follow the repository's Major.Minor.Patch convention with single-digit minor/patch fields. Update LocalGPT.csproj before packaging."
}


function Initialize-ReleaseArtifactSourceIdentity {
    param([Parameter(Mandatory)][string]$Version)
    New-Item -ItemType Directory -Path $artifacts -Force | Out-Null
    $markerPath = Join-Path $artifacts "LocalGPT-$Version-SOURCE-SHA256.txt"
    $existingFingerprint = if (Test-Path -LiteralPath $markerPath -PathType Leaf) { ([string](Get-Content -LiteralPath $markerPath -Raw -Encoding UTF8)).Trim().ToLowerInvariant() } else { '' }
    $sourceChanged = -not [string]::Equals($existingFingerprint, $script:releaseSourceFingerprint, [StringComparison]::Ordinal)
    if ($ForceRebuildArtifacts -or $sourceChanged) {
        $reason = if ($ForceRebuildArtifacts) { 'forced rebuild' } elseif ([string]::IsNullOrWhiteSpace($existingFingerprint)) { 'missing source fingerprint' } else { 'source fingerprint changed' }
        Write-Host "Clearing same-version release artifacts for $Version because $reason; stale signed/notarized payloads must not be reused." -ForegroundColor Yellow
        $versionDirectory = Join-Path $artifacts $Version
        Remove-Item -LiteralPath $versionDirectory -Recurse -Force -ErrorAction SilentlyContinue
        Get-ChildItem -LiteralPath $artifacts -File -Force -ErrorAction SilentlyContinue |
            Where-Object {
                $_.Name -ne [IO.Path]::GetFileName($markerPath) -and
                ($_.Name -like "*-$Version-*" -or $_.Name -like "*-$Version.*" -or $_.Name -like "LocalGPT-$Version*")
            } |
            Remove-Item -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath (Join-Path $artifacts 'LocalGPT.app') -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath (Join-Path $artifacts "staging/$appVersion") -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $script:runtimeResumeDirectory -Recurse -Force -ErrorAction SilentlyContinue
    }
    [IO.File]::WriteAllText($markerPath, "$($script:releaseSourceFingerprint)`n", (New-Object Text.UTF8Encoding($false)))
}

$script:runtimeResumeDirectory = Join-Path $artifacts ".runtime-resume-$appVersion"
$script:releaseSourceFingerprint = Get-ReleaseSourceFingerprint -RepositoryRoot $root `
    -PreparedHyperlightRoot ([string]$env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES) -HyperlightPackageVersion $suppliedHyperlightPackageVersion


function Prepare-LocalGptDocumentation {
    if ($script:documentationPrepared) { return }

    if (-not [string]::IsNullOrWhiteSpace($PreparedDocumentationRoot)) {
        $preparedRoot = [IO.Path]::GetFullPath($PreparedDocumentationRoot)
        if (-not (Test-Path -LiteralPath $preparedRoot -PathType Container)) { throw "Prepared LocalGPT documentation root is missing: $preparedRoot" }
        Assert-LocalGptDocumentationPayload -DocumentationRoot $preparedRoot -Version $appVersion -RequirePhysicalPdf
        Remove-Item -LiteralPath $script:documentationCacheRoot -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Path $script:documentationCacheRoot -Force | Out-Null
        Copy-Item -Path (Join-Path $preparedRoot '*') -Destination $script:documentationCacheRoot -Recurse -Force
        $script:documentationPrepared = $true
        Write-Host "Reused parent-prepared LocalGPT documentation for this Linux release child." -ForegroundColor Green
        return
    }

    if (-not (Test-Path -LiteralPath $documentationScript -PathType Leaf)) {
        throw "Documentation build script not found: $documentationScript"
    }

    $appProjectDirectory = Split-Path -Parent $appProject
    $neutralOutputRoot = Join-Path $appProjectDirectory "bin/$Configuration/net10.0"
    $documentationAssembly = Join-Path $neutralOutputRoot "LocalGPT.dll"
    $documentationXml = Join-Path $neutralOutputRoot "LocalGPT.xml"
    $documentationOutput = Join-Path $neutralOutputRoot "wwwroot/help-docs"
    # Documentation is produced from the authoritative source-project graph. Project references remain
    # enabled so freshly cleaned dependencies such as LocalGPT.PluginContracts and the local wire protocol
    # are built in dependency order before LocalGPT itself. The release package is still packed and delivered
    # for package-mode consumers, but rebuilding that same mutable local package version through NuGet can
    # reuse a stale global-packages entry. That failure presents as hundreds of missing LocalGPT.WireProtocol
    # types even though packing itself succeeded.
    $documentationBuildProperties = @(
        "-p:UseLocalWireProtocolProject=true",
        "-p:RuntimeIdentifier=",
        "-p:RuntimeIdentifiers=",
        "-p:BuildLocalGptDocumentation=false",
        "-p:EnableLocalGptHyperlightGuestProvisioning=false",
        "-p:EnableLocalGptBrowserCompilerProvisioning=false",
        "-p:SeedLocalGptGitHubPagesSnapshotOnBuild=false",
        "-p:CopyLocalLockFileAssemblies=true"
    )

    Write-Host "Building the RID-neutral LocalGPT assembly once for shared release documentation..." -ForegroundColor Cyan
    Invoke-DotNet -Arguments (@("restore", $appProject, "--disable-parallel", "--force-evaluate") + $documentationBuildProperties) -FailureMessage "RID-neutral LocalGPT restore for documentation failed."
    Invoke-DotNet -Arguments (@("build", $appProject, "-c", $Configuration, "--no-restore", "-maxcpucount:1") + $documentationBuildProperties) -FailureMessage "RID-neutral LocalGPT build for documentation failed."

    if (-not (Test-Path -LiteralPath $documentationAssembly -PathType Leaf)) { throw "Documentation assembly not found: $documentationAssembly" }
    if (-not (Test-Path -LiteralPath $documentationXml -PathType Leaf)) { throw "Documentation XML not found: $documentationXml" }

    Write-Host "[Build stage: documentation] LocalGPT: DocFX HTML + resumable browser-PDF pipeline." -ForegroundColor Cyan
    Write-Host "Generating the complete LocalGPT documentation once for all runtime packages..." -ForegroundColor Cyan
    & $documentationScript `
        -RepositoryRoot $root `
        -AssemblyPath $documentationAssembly `
        -XmlDocumentationPath $documentationXml `
        -Version $appVersion `
        -OutputWebRoot $documentationOutput `
        -DocumentationCacheRoot $documentationToolCacheBase `
        -PackagingTool $releasePackagingTool `
        -RequirePdf `
        -DisablePdfToolProvisioning:$DisableDocumentationToolProvisioning

    Assert-LocalGptDocumentationPayload -DocumentationRoot $documentationOutput -Version $appVersion -RequirePhysicalPdf
    if (-not (Test-Path -LiteralPath $pagesSnapshotScript -PathType Leaf)) { throw "GitHub Pages snapshot script not found: $pagesSnapshotScript" }
    Write-Host "Validating and seeding the LocalGPT $appVersion GitHub Pages snapshot from the release documentation payload..." -ForegroundColor Cyan
    & $pagesSnapshotScript -DocumentationRoot $documentationOutput -OutputArchive $pagesSnapshotArchive
    if (-not (Test-Path -LiteralPath $pagesSnapshotArchive -PathType Leaf)) { throw "LocalGPT GitHub Pages snapshot update failed to create $pagesSnapshotArchive." }
    Remove-Item -LiteralPath $script:documentationCacheRoot -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $script:documentationCacheRoot -Force | Out-Null
    Copy-Item -Path (Join-Path $documentationOutput "*") -Destination $script:documentationCacheRoot -Recurse -Force
    $script:documentationPrepared = $true
    Write-Host "Cached one verified documentation payload for all RID publishes." -ForegroundColor Green
}

function Copy-LocalGptRuntimeDocumentation {
    param(
        [Parameter(Mandatory)][string]$SourceRoot,
        [Parameter(Mandatory)][string]$DestinationRoot,
        [Parameter(Mandatory)][string]$Version
    )

    $pdfName = "LocalGPT-$Version.pdf"
    Remove-Item -LiteralPath $DestinationRoot -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $DestinationRoot -Force | Out-Null
    foreach ($entry in Get-ChildItem -LiteralPath $SourceRoot -Force) {
        Copy-Item -LiteralPath $entry.FullName -Destination (Join-Path $DestinationRoot $entry.Name) -Recurse -Force
    }

    $pdfPath = Join-Path $DestinationRoot $pdfName
    if (-not (Test-Path -LiteralPath $pdfPath -PathType Leaf)) {
        throw "Embedded LocalGPT documentation PDF is missing after runtime documentation copy: $pdfPath"
    }
    $statusPath = Join-Path $DestinationRoot "documentation-status.json"
    $status = Get-Content -LiteralPath $statusPath -Raw | ConvertFrom-Json
    $releasePdfBytes = [long](Get-Item -LiteralPath $pdfPath).Length
    $status | Add-Member -NotePropertyName releasePdfFileName -NotePropertyValue $pdfName -Force
    $status | Add-Member -NotePropertyName releasePdfBytes -NotePropertyValue $releasePdfBytes -Force
    $status | Add-Member -NotePropertyName runtimePdfPublished -NotePropertyValue $true -Force
    $status | Add-Member -NotePropertyName pdfAvailable -NotePropertyValue $true -Force
    $status | Add-Member -NotePropertyName pdfBytes -NotePropertyValue $releasePdfBytes -Force
    $status | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $statusPath -Encoding utf8
}

function Resolve-ReleaseProfile {
    param([Parameter(Mandatory)][string]$Rid)
    switch ($Rid) {
        "win-x64"     { return @{ AppAsset = "winx64.zip";     SetupAsset = "setupwinx64.zip";     AppProfile = "winx64";     SetupProfile = "winx64";     WrapperProfile = "winx64" } }
        "win-x86"     { return @{ AppAsset = "winx86.zip";     SetupAsset = "setupwinx86.zip";     AppProfile = "winx86";     SetupProfile = "winx86";     WrapperProfile = "winx86" } }
        "win-arm64"   { return @{ AppAsset = "winarm64.zip";   SetupAsset = "setupwinarm64.zip";   AppProfile = "winarm64";   SetupProfile = "winarm64";   WrapperProfile = "winarm64" } }
        "linux-x64"   { return @{ AppAsset = "linuxx64.zip";   SetupAsset = "setuplinuxx64.zip";   AppProfile = "linuxx64";   SetupProfile = "linuxx64";   WrapperProfile = $null } }
        "linux-arm64" { return @{ AppAsset = "linuxarm64.zip"; SetupAsset = "setuplinuxarm64.zip"; AppProfile = "linuxarm64"; SetupProfile = "linuxarm64"; WrapperProfile = $null } }
        "osx-x64"     { return @{ AppAsset = "macosx64.zip";   SetupAsset = "setupmacosx64.zip";   AppProfile = "macosx64";   SetupProfile = "macosx64";   WrapperProfile = $null } }
        "osx-arm64"   { return @{ AppAsset = "macosarm64.zip"; SetupAsset = "setupmacosarm64.zip"; AppProfile = "macosarm64"; SetupProfile = "macosarm64"; WrapperProfile = $null } }
        default { throw "Unsupported release runtime: $Rid" }
    }
}


function New-PortableReleaseArchive {
    param(
        [Parameter(Mandatory)][string]$SourceDirectory,
        [Parameter(Mandatory)][string]$DestinationPath,
        [Parameter(Mandatory)][string]$RootFolderName,
        [string]$ExpectedReleaseVersion = '',
        [string[]]$UnixExecutableRelativePaths = @(),
        [switch]$WriteUnixPermissions
    )

    $sourceRoot = [IO.Path]::GetFullPath($SourceDirectory).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    if (-not (Test-Path -LiteralPath $sourceRoot -PathType Container)) {
        throw "Release archive source directory does not exist: $sourceRoot"
    }
    if ([string]::IsNullOrWhiteSpace($RootFolderName) -or $RootFolderName.IndexOfAny([char[]]"/\\") -ge 0) {
        throw "Release archive wrapper must be one directory name: $RootFolderName"
    }

    $files = @(Get-ChildItem -LiteralPath $sourceRoot -File -Recurse | Sort-Object FullName)
    if ($files.Count -eq 0) { throw "Release archive source is empty: $sourceRoot" }

    $unixExecutableSet = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($unixExecutablePath in @($UnixExecutableRelativePaths)) {
        if ([string]::IsNullOrWhiteSpace($unixExecutablePath)) { continue }
        $normalizedExecutablePath = $unixExecutablePath.TrimStart([char[]]"\/").Replace('\', '/')
        if ($normalizedExecutablePath.Split('/') -contains '..') { throw "Unsafe Unix executable path: $unixExecutablePath" }
        [void]$unixExecutableSet.Add($normalizedExecutablePath)
    }
    $unixRegularFileAttributes = [int]-2119958528 # 0100644 << 16
    $unixExecutableFileAttributes = [int]-2115174400 # 0100755 << 16

    $destination = [IO.Path]::GetFullPath($DestinationPath)
    New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
    $temporaryArchive = "$destination.$([Guid]::NewGuid().ToString('N')).tmp"

    Add-Type -AssemblyName System.IO.Compression -ErrorAction SilentlyContinue
    Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction SilentlyContinue
    try {
        $archive = [IO.Compression.ZipFile]::Open($temporaryArchive, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in $files) {
                $relative = $file.FullName.Substring($sourceRoot.Length).TrimStart([char[]]"\/").Replace('\', '/')
                if ([string]::IsNullOrWhiteSpace($relative) -or $relative.Split('/') -contains '..') {
                    throw "Unsafe release archive source path: $($file.FullName)"
                }
                $entryName = "$RootFolderName/$relative"
                if ($entryName.Contains('\')) {
                    throw "Portable ZIP entries may not contain Windows path separators: $entryName"
                }

                $entry = $archive.CreateEntry($entryName, [IO.Compression.CompressionLevel]::Optimal)
                $entry.LastWriteTime = [DateTimeOffset]::new(1980, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
                if ($WriteUnixPermissions) {
                    $entry.ExternalAttributes = if ($unixExecutableSet.Contains($relative)) { $unixExecutableFileAttributes } else { $unixRegularFileAttributes }
                }
                $input = [IO.File]::Open($file.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
                try {
                    $output = $entry.Open()
                    try { $input.CopyTo($output) }
                    finally { $output.Dispose() }
                }
                finally { $input.Dispose() }
            }
        }
        finally { $archive.Dispose() }

        $verification = [IO.Compression.ZipFile]::OpenRead($temporaryArchive)
        try {
            $entries = @($verification.Entries | Where-Object { -not [string]::IsNullOrWhiteSpace($_.Name) })
            if ($entries.Count -ne $files.Count) {
                throw "Release archive entry count $($entries.Count) does not match source file count $($files.Count): $temporaryArchive"
            }
            # Reject a stale or incorrectly labelled application/setup archive while it is
            # still temporary. Validate payload version independently of its stable runtime folder.
            if (-not [string]::IsNullOrWhiteSpace($ExpectedReleaseVersion)) {
                $expectedMarker = "$RootFolderName/RELEASE-VERSION.txt"
                $versionEntry = $verification.GetEntry($expectedMarker)
                if ($null -eq $versionEntry) { throw "Release archive is missing its version marker: $expectedMarker" }
                $versionStream = $versionEntry.Open()
                try {
                    $versionReader = [IO.StreamReader]::new($versionStream, [Text.Encoding]::UTF8)
                    try { $archivedVersion = $versionReader.ReadToEnd().Trim() }
                    finally { $versionReader.Dispose() }
                }
                finally { $versionStream.Dispose() }
                if (-not [string]::Equals($archivedVersion, $ExpectedReleaseVersion, [StringComparison]::Ordinal)) {
                    throw "Release archive '$destination' contains version '$archivedVersion', expected '$ExpectedReleaseVersion'."
                }
                # The version belongs to RELEASE-VERSION.txt, not to the installed
                # folder name. Canonical folders must remain stable across updates.
            }
            if ($WriteUnixPermissions) {
                foreach ($unixExecutablePath in $unixExecutableSet) {
                    $expectedEntryName = "$RootFolderName/$unixExecutablePath"
                    $executableEntry = $entries | Where-Object { $_.FullName -eq $expectedEntryName } | Select-Object -First 1
                    if ($null -eq $executableEntry) { throw "Unix executable entry is missing from release archive: $expectedEntryName" }
                    $permissionBits = (($executableEntry.ExternalAttributes -shr 16) -band 511)
                    if ($permissionBits -ne 493) { throw "Unix executable entry '$expectedEntryName' does not carry mode 0755 (actual permission bits: $permissionBits)." }
                }
            }
            foreach ($entry in $entries) {
                if ($entry.FullName.Contains('\')) {
                    throw "Release archive is not POSIX/ZIP portable because it contains a backslash entry: $($entry.FullName)"
                }
                if (-not $entry.FullName.StartsWith("$RootFolderName/", [StringComparison]::Ordinal)) {
                    throw "Release archive entry '$($entry.FullName)' escapes expected wrapper '$RootFolderName'."
                }
            }
        }
        finally { $verification.Dispose() }

        Remove-Item -LiteralPath $destination -Force -ErrorAction SilentlyContinue
        [IO.File]::Move($temporaryArchive, $destination)
    }
    finally {
        Remove-Item -LiteralPath $temporaryArchive -Force -ErrorAction SilentlyContinue
    }
}

function Test-VersionDirectoryName {
    param([Parameter(Mandatory)][string]$Name)
    return $Name -match '^\d+\.\d+\.\d+(?:[-+][0-9A-Za-z.-]+)?$'
}

function Test-ExistingReleaseBundleComplete {
    param([Parameter(Mandatory)][string]$Version, [string[]]$RequiredArtifacts = @(), [string[]]$RequiredSupportArtifacts = @())
    $versionDirectory = Join-Path $artifacts $Version
    $sourceFingerprintPath = Join-Path $versionDirectory 'SOURCE-SHA256.txt'
    if (-not (Test-Path -LiteralPath $sourceFingerprintPath -PathType Leaf)) { return $false }
    $bundleSourceFingerprint = ([string](Get-Content -LiteralPath $sourceFingerprintPath -Raw -Encoding UTF8)).Trim().ToLowerInvariant()
    if (-not [string]::Equals($bundleSourceFingerprint, $script:releaseSourceFingerprint, [StringComparison]::Ordinal)) { return $false }
    $checksumPath = Join-Path $versionDirectory 'SHA256SUMS.txt'
    if (-not (Test-Path -LiteralPath $checksumPath -PathType Leaf)) { return $false }
    $lines = @(Get-Content -LiteralPath $checksumPath -Encoding UTF8 | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
    if ($lines.Count -eq 0) { return $false }
    $manifestNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($line in $lines) {
        if ([string]$line -notmatch '^([0-9A-Fa-f]{64})\s+(.+)$') { return $false }
        $expectedHash = $Matches[1].ToLowerInvariant()
        $name = $Matches[2].Trim()
        if ([string]::IsNullOrWhiteSpace($name) -or $name.IndexOfAny([char[]]"/\\") -ge 0) { return $false }
        $path = Join-Path $versionDirectory $name
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { return $false }
        $actualHash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if (-not [string]::Equals($expectedHash, $actualHash, [StringComparison]::Ordinal)) { return $false }
        [void]$manifestNames.Add($name)
    }
    $requiredBundleNames = @($wirePackageName, $releasePackagingPackageName, "LocalGPT-$Version.pdf", 'THIRD-PARTY-NOTICES.txt') + $RequiredArtifacts + $RequiredSupportArtifacts
    foreach ($requiredBundleName in $requiredBundleNames) {
        if (-not $manifestNames.Contains($requiredBundleName)) { return $false }
    }
    # A Windows x64 bundle is not complete without the upload-ready setup executable.
    # Checking only the ZIPs would allow a previously interrupted release to be reused.
    if ($manifestNames.Contains('winx64.zip')) {
        foreach ($requiredWindowsFile in @('setupwinx64.zip', 'LocalGPTInstallerConsole.exe')) {
            if (-not $manifestNames.Contains($requiredWindowsFile)) { return $false }
        }
    }
    $payloadFiles = @(Get-ChildItem -LiteralPath $versionDirectory -File | Where-Object { $_.Name -ne 'SHA256SUMS.txt' })
    return $manifestNames.Count -eq $payloadFiles.Count
}

function Move-OrReuseReleaseFile {
    param(
        [Parameter(Mandatory)][string]$SourcePath,
        [Parameter(Mandatory)][string]$DestinationDirectory,
        [switch]$Move
    )
    $destination = Join-Path $DestinationDirectory ([IO.Path]::GetFileName($SourcePath))
    $sourceFull = [IO.Path]::GetFullPath($SourcePath)
    $destinationFull = [IO.Path]::GetFullPath($destination)
    if ([string]::Equals($sourceFull, $destinationFull, [StringComparison]::OrdinalIgnoreCase)) {
        if (-not (Test-Path -LiteralPath $destinationFull -PathType Leaf)) { throw "Release file is missing: $destinationFull" }
        return $destinationFull
    }

    if (Test-Path -LiteralPath $destinationFull -PathType Leaf) {
        if (Test-Path -LiteralPath $sourceFull -PathType Leaf) {
            $sourceInfo = Get-Item -LiteralPath $sourceFull
            $destinationInfo = Get-Item -LiteralPath $destinationFull
            if ($sourceInfo.Length -ne $destinationInfo.Length) { throw "Release resume conflict: $sourceFull and $destinationFull have different sizes." }
            $sourceHash = (Get-FileHash -LiteralPath $sourceFull -Algorithm SHA256).Hash
            $destinationHash = (Get-FileHash -LiteralPath $destinationFull -Algorithm SHA256).Hash
            if (-not [string]::Equals($sourceHash, $destinationHash, [StringComparison]::OrdinalIgnoreCase)) { throw "Release resume conflict: $sourceFull and $destinationFull contain different bytes." }
            if ($Move) { Remove-Item -LiteralPath $sourceFull -Force }
        }
        return $destinationFull
    }

    if (-not (Test-Path -LiteralPath $sourceFull -PathType Leaf)) { throw "Required release file is missing: $sourceFull" }
    if ($Move) { Move-Item -LiteralPath $sourceFull -Destination $destinationFull }
    else { Copy-Item -LiteralPath $sourceFull -Destination $destinationFull -Force }
    return $destinationFull
}

function Assert-ThirdPartyNoticeInPayload {
    param([Parameter(Mandatory)][string]$PayloadDirectory)
    $published = Join-Path $PayloadDirectory 'THIRD-PARTY-NOTICES.txt'
    if (-not (Test-Path -LiteralPath $published -PathType Leaf)) {
        throw "Published runtime/setup payload is missing THIRD-PARTY-NOTICES.txt: $PayloadDirectory"
    }
    $expectedHash = (Get-FileHash -LiteralPath $thirdPartyNoticesPath -Algorithm SHA256).Hash
    $publishedHash = (Get-FileHash -LiteralPath $published -Algorithm SHA256).Hash
    if (-not [string]::Equals($expectedHash, $publishedHash, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Published third-party notice is stale or changed in $PayloadDirectory."
    }
}

function Complete-ReleaseBundle {
    param(
        [Parameter(Mandatory)][string]$Version,
        [Parameter(Mandatory)][string[]]$ReleaseZipPaths,
        [Parameter(Mandatory)][string]$DocumentationPdfPath,
        [Parameter(Mandatory)][string]$WindowsX64SetupExecutablePath,
        [Parameter(Mandatory)][string]$ReadmePath,
        [Parameter(Mandatory)][string]$LicensePath,
        [Parameter(Mandatory)][string]$ThirdPartyNoticesPath,
        [Parameter(Mandatory)][string]$WireProtocolPackagePath,
        [Parameter(Mandatory)][string]$ReleasePackagingPackagePath,
        [Parameter(Mandatory)][string]$SetupIconPath,
        [Parameter(Mandatory)][bool]$RequireWindowsX64Setup,
        [Parameter(Mandatory)][string[]]$RequiredArtifacts,
        [string[]]$ReleaseSupportPaths = @(),
        [string[]]$RequiredSupportArtifacts = @()
    )

    $versionDirectory = Join-Path $artifacts $Version
    if ($ForceRebuildArtifacts -and (Test-Path -LiteralPath $versionDirectory -PathType Container)) {
        Remove-Item -LiteralPath $versionDirectory -Recurse -Force
    }
    $supportNames = @($ReleaseSupportPaths | ForEach-Object { [IO.Path]::GetFileName($_) })
    foreach ($required in $RequiredSupportArtifacts) {
        if ($required -cnotin $supportNames) { throw "Required release support file was not produced: $required" }
    }
    if ((Test-ExistingReleaseBundleComplete -Version $Version -RequiredArtifacts $RequiredArtifacts -RequiredSupportArtifacts $RequiredSupportArtifacts) -and -not $ForceRebuildArtifacts) {
        Write-Host "Upload-ready release bundle already exists and all SHA-256 entries validate: $versionDirectory" -ForegroundColor Green
        return
    }
    New-Item -ItemType Directory -Path $versionDirectory -Force | Out-Null

    $uniqueZipPaths = @($ReleaseZipPaths | Where-Object { -not [string]::IsNullOrWhiteSpace($_) } | Select-Object -Unique)
    if ($uniqueZipPaths.Count -eq 0) { throw "No release artifacts were produced for release $Version." }
    $producedNames = @($uniqueZipPaths | ForEach-Object { [IO.Path]::GetFileName($_) })
    foreach ($required in $RequiredArtifacts) {
        if ($required -ceq 'LocalGPTInstallerConsole.exe') { continue }
        if ($required -cnotin $producedNames) { throw "Required release artifact was not produced: $required" }
    }

    # The GitHub release's standalone setup executable is not in artifacts/release/setupwinx64.
    # Publish-Runtime writes the authoritative win-x64 setup into staging/<version>/win-x64/setup.
    # Check it before moving any ZIPs, so a missing/stale executable cannot leave a partial bundle.
    if ($RequireWindowsX64Setup) {
        if (-not (Test-Path -LiteralPath $WindowsX64SetupExecutablePath -PathType Leaf)) {
            throw "Windows x64 setup executable is missing from the freshly published setup payload: $WindowsX64SetupExecutablePath"
        }
        if (@($uniqueZipPaths | Where-Object { [IO.Path]::GetFileName($_) -ceq 'setupwinx64.zip' }).Count -ne 1) {
            throw 'A Windows x64 release requires setupwinx64.zip from the same publish operation as its standalone setup executable.'
        }
    }

    # Move large generated artifacts directly into the final version directory. If a previous run
    # died halfway through this step, byte-identical files already present there are reused instead
    # of copied again. This keeps peak disk usage low and makes final-bundle assembly crash-resumable.
    foreach ($zipPath in $uniqueZipPaths) {
        Move-OrReuseReleaseFile -SourcePath $zipPath -DestinationDirectory $versionDirectory -Move | Out-Null
    }
    Move-OrReuseReleaseFile -SourcePath $DocumentationPdfPath -DestinationDirectory $versionDirectory -Move | Out-Null
    foreach ($supportFile in (@($ReadmePath, $LicensePath, $ThirdPartyNoticesPath, $WireProtocolPackagePath, $ReleasePackagingPackagePath, $SetupIconPath) + $ReleaseSupportPaths)) {
        if (-not (Test-Path -LiteralPath $supportFile -PathType Leaf)) { throw "Required upload-ready release file is missing: $supportFile" }
        Move-OrReuseReleaseFile -SourcePath $supportFile -DestinationDirectory $versionDirectory | Out-Null
    }
    if ($RequireWindowsX64Setup) {
        Move-OrReuseReleaseFile -SourcePath $WindowsX64SetupExecutablePath -DestinationDirectory $versionDirectory | Out-Null
    }
    elseif (Test-Path -LiteralPath $WindowsX64SetupExecutablePath -PathType Leaf) {
        Move-OrReuseReleaseFile -SourcePath $WindowsX64SetupExecutablePath -DestinationDirectory $versionDirectory | Out-Null
    }

    $sourceFingerprintPath = Join-Path $versionDirectory 'SOURCE-SHA256.txt'
    [IO.File]::WriteAllText($sourceFingerprintPath, "$($script:releaseSourceFingerprint)`n", (New-Object Text.UTF8Encoding($false)))
    $checksumPath = Join-Path $versionDirectory 'SHA256SUMS.txt'
    $checksumLines = foreach ($file in Get-ChildItem -LiteralPath $versionDirectory -File | Sort-Object Name) {
        if ($file.Name -eq 'SHA256SUMS.txt') { continue }
        $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        "$hash  $($file.Name)"
    }
    [IO.File]::WriteAllLines($checksumPath, [string[]]$checksumLines, (New-Object Text.UTF8Encoding($false)))
    if (-not (Test-ExistingReleaseBundleComplete -Version $Version -RequiredArtifacts $RequiredArtifacts -RequiredSupportArtifacts $RequiredSupportArtifacts)) { throw "Release bundle checksum verification failed after assembly: $versionDirectory" }
    Write-Host "Upload-ready release bundle: $versionDirectory" -ForegroundColor Green
}

function Ensure-WireProtocolPackage {
    New-Item -ItemType Directory -Path $packageDirectory -Force | Out-Null
    if (($WireProtocolPackagePath -and $WireProtocolPackageUrl) -or
        ($UseBundledWireProtocolPackage -and ($WireProtocolPackagePath -or $WireProtocolPackageUrl))) {
        throw 'Select only one 1-Wire package file, download or bundled package.'
    }
    if ($UseBundledWireProtocolPackage) {
        $null = Get-WirePackageIdentity $wirePackage $WireProtocolVersion $WireProtocolPackageSha256
        return
    }

    $source = $WireProtocolPackagePath
    $download = $null
    try {
        if ($WireProtocolPackageUrl) {
            $download = "$wirePackage.$([guid]::NewGuid().ToString('N')).download"
            try { Invoke-WebRequest -Uri $WireProtocolPackageUrl -OutFile $download -UseBasicParsing }
            catch { throw "Cannot download $wirePackageName. Supply the verified LocalGPT package file." }
            $source = $download
        }
        if (!$source -and !$ForceRebuildArtifacts) {
            # A resumed release owns the original bytes, even after a later Debug pack.
            $marker = Join-Path $artifacts "LocalGPT-$appVersion-SOURCE-SHA256.txt"
            if ((Test-Path -LiteralPath $marker -PathType Leaf) -and
                (Get-Content -LiteralPath $marker -Raw -Encoding UTF8).Trim() -eq $script:releaseSourceFingerprint) {
                foreach ($prior in $wireResumePackage,(Join-Path $previousBundle $wirePackageName)) {
                    if (Test-Path -LiteralPath $prior -PathType Leaf) { $source = $prior; break }
                }
            }
        }
        if ($source) {
            $identity = Get-WirePackageIdentity $source $WireProtocolVersion $WireProtocolPackageSha256
            Copy-WirePackage $identity $wirePackage
            return
        }
    } finally {
        if ($download -and (Test-Path -LiteralPath $download)) { Remove-Item -LiteralPath $download -Force }
    }
    Write-Host "Packing the RID-neutral LocalGPT 1-Wire protocol once..." -ForegroundColor Cyan
    Invoke-DotNet -Arguments @(
        "pack", $wireProject,
        "-c", $Configuration,
        "-o", $packageDirectory,
        "-p:PackageVersion=$WireProtocolVersion",
        "-p:GeneratePackageOnBuild=false",
        "-p:Platform=AnyCPU",
        "-p:PlatformTarget=AnyCPU",
        "-p:RuntimeIdentifier=",
        "-p:RuntimeIdentifiers="
    ) -FailureMessage "LocalGPT 1-Wire package creation failed."
}

function Save-WireReleaseHandoff {
    if ($SkipReleaseBundle) { return }
    $handoff = Join-Path $packageDirectory 'release'
    New-Item -ItemType Directory -Path $handoff -Force | Out-Null
    Copy-WirePackage $wireIdentity (Join-Path $handoff $wirePackageName)
    Write-Host "LocalGPT 1-Wire release handoff: $handoff ($($wireIdentity.Sha256))"
}


function Install-ReleaseBrowserCompiler {
    param([Parameter(Mandatory)][string]$PayloadDirectory)

    & (Join-Path $root 'build/Provision-BrowserCompilerToolchain.ps1') -OutputDirectory $PayloadDirectory `
        -SdkPackageDirectory $browserCompilerSdk -ClangPackageDirectory $browserCompilerClang -RefreshBuildOutput
}

function Get-WireProperties {
    return @(
        "-p:UseLocalWireProtocolProject=false",
        "-p:RestoreForceEvaluate=true",
        "-p:LocalGptWireProtocolVersion=$WireProtocolVersion",
        "-p:LocalGptWireProtocolPackageDirectory=$packageDirectory",
        "-p:RestoreAdditionalProjectSources=$packageDirectory"
    )
}

function Publish-UnixRuntime {
    param([Parameter(Mandatory)][string]$Rid)
    if ($Rid.StartsWith('win-')) { throw "Publish-UnixRuntime received Windows RID $Rid." }
    if (-not $script:releasePackagingTool) { throw 'Release packaging tool was not prepared.' }
    if (-not (Test-Path -LiteralPath $script:nativeReleasePackagingScript -PathType Leaf)) { throw "Native packaging script is missing: $script:nativeReleasePackagingScript" }

    $mode = 'Full'
    $selfContained = 'true'
    $profile = Resolve-ReleaseProfile -Rid $Rid
    $portableAppZip = Join-Path $artifacts $profile.AppAsset
    $portableSetupZip = Join-Path $artifacts $profile.SetupAsset
    $publishFolder = Join-Path $artifacts ("staging/$appVersion/$Rid/$($mode.ToLowerInvariant())")
    $setupPublishFolder = Join-Path $artifacts ("staging/$appVersion/$Rid/setup")
    if ($Rid.StartsWith('osx-') -and -not $ForceRebuildArtifacts) {
        $existingNativeArtifacts = @(
            & $script:nativeReleasePackagingScript -ProductName 'LocalGPT' -ExecutableName 'LocalGPT' -Version $appVersion -Rid $Rid -Mode $mode -PayloadDirectory $publishFolder -OutputDirectory $artifacts -PackagingTool $script:releasePackagingTool -DependencyPolicy LocalGPT -ProbeExistingArtifactsOnly -DeferMacNotarization:$script:deferMacNotarization -SkipMacNotarization:$AllowUnsignedMacPackages
        )
        # Native packages may be cached, but the matching portable installer ZIP pair
        # must exist too; otherwise the release is incomplete and must be rebuilt.
        if ($existingNativeArtifacts.Count -eq 3 -and
            (Test-Path -LiteralPath $portableAppZip -PathType Leaf) -and
            (Test-Path -LiteralPath $portableSetupZip -PathType Leaf)) {
            foreach ($artifact in $existingNativeArtifacts) { $script:releaseZipPaths.Add([string]$artifact) }
            $script:releaseZipPaths.Add($portableAppZip)
            $script:releaseZipPaths.Add($portableSetupZip)
            return
        }
    }
        Remove-Item -LiteralPath $publishFolder -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Path $publishFolder -Force | Out-Null
        Write-Host "Publishing LocalGPT $Rid $mode application payload (no setup console)..." -ForegroundColor Cyan
        $wireProperties = Get-WireProperties
        Invoke-DotNet -Arguments (@(
            'restore', $appProject, '-r', $Rid, '--disable-parallel', '--force-evaluate'
        ) + $wireProperties) -FailureMessage "LocalGPT application restore failed for $Rid $mode."
        Invoke-DotNet -Arguments (@(
            'publish', $appProject, '-c', $Configuration, '-r', $Rid, '--no-restore', '-o', $publishFolder,
            '--self-contained', $selfContained,
            "-p:Version=$appVersion",
            '-p:PublishSingleFile=false',
            '-p:BuildLocalGptDocumentation=false',
            '-p:EnableLocalGptBrowserCompilerProvisioning=false',
            '-p:SeedLocalGptGitHubPagesSnapshotOnBuild=false',
            '-p:RequireLocalGptDocumentationPdf=false'
        ) + $wireProperties) -FailureMessage "LocalGPT application publish failed for $Rid $mode."
        $appExecutable = 'LocalGPT'
        & (Join-Path $root 'build/Assert-LocalGptReleaseRuntime.ps1') -PublishDirectory $publishFolder
        if (-not (Test-Path -LiteralPath (Join-Path $publishFolder $appExecutable) -PathType Leaf)) { throw "Published LocalGPT apphost is missing for $Rid $mode." }
        Assert-WirePayload $wireIdentity $publishFolder
        $publishedAssemblyPath = Join-Path $publishFolder 'LocalGPT.dll'
        if (-not (Test-Path -LiteralPath $publishedAssemblyPath -PathType Leaf)) { throw "Published LocalGPT managed assembly is missing for $Rid $mode." }
        $publishedAssemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($publishedAssemblyPath).Version
        $publishedSemanticVersion = "$($publishedAssemblyVersion.Major).$($publishedAssemblyVersion.Minor).$($publishedAssemblyVersion.Build)"
        if (-not [string]::Equals($publishedSemanticVersion, $appVersion, [StringComparison]::Ordinal)) {
            throw "Published LocalGPT assembly identity mismatch for $Rid ${mode}: expected $appVersion, found $publishedSemanticVersion. Refusing to package a stale runtime."
        }
        $utf8NoBom = New-Object Text.UTF8Encoding($false)
        [IO.File]::WriteAllText((Join-Path $publishFolder 'RELEASE-VERSION.txt'), "$appVersion`n", $utf8NoBom)
        [IO.File]::WriteAllText((Join-Path $publishFolder 'SOURCE-SHA256.txt'), "$($script:releaseSourceFingerprint)`n", $utf8NoBom)
        Write-Host "Stamped $Rid runtime payload with version $appVersion and source fingerprint $($script:releaseSourceFingerprint)." -ForegroundColor DarkCyan
        & (Join-Path $root 'build/Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $publishFolder -TargetRuntimeIdentifier $Rid -Mode Release -VerifyOnly
        Install-ReleaseBrowserCompiler -PayloadDirectory $publishFolder
        Assert-ThirdPartyNoticeInPayload -PayloadDirectory $publishFolder
        Copy-LocalGptRuntimeDocumentation -SourceRoot $script:documentationCacheRoot -DestinationRoot (Join-Path $publishFolder 'wwwroot/help-docs') -Version $appVersion
        Assert-LocalGptDocumentationPayload -DocumentationRoot (Join-Path $publishFolder 'wwwroot/help-docs') -Version $appVersion
        $protocolDirectory = Join-Path $publishFolder 'protocol'; New-Item -ItemType Directory -Path $protocolDirectory -Force | Out-Null
        Copy-WirePackage $wireIdentity (Join-Path $protocolDirectory $wirePackageName)

        # PublisherStudio releases a portable application/setup ZIP pair for each RID
        # in addition to native Mac/Linux distributions. Keep the existing native
        # payload unchanged, and produce LocalGPT's own exact stable-folder ZIP pair.
        Remove-Item -LiteralPath $setupPublishFolder, $portableAppZip, $portableSetupZip -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "Publishing LocalGPT $Rid setup for the portable installer ZIP..." -ForegroundColor Cyan
        Invoke-DotNet -Arguments @(
            'publish', $setupProject, '-c', $Configuration, '-r', $Rid,
            '-o', $setupPublishFolder, '--self-contained', 'true',
            "-p:Version=$setupVersion",
            '-p:PublishSingleFile=true',
            '-p:IncludeNativeLibrariesForSelfExtract=true',
            '-p:EnableCompressionInSingleFile=true'
        ) -FailureMessage "LocalGPT portable setup publish failed for $Rid."
        $portableSetupExecutable = 'LocalGPTInstallerConsole'
        if (-not (Test-Path -LiteralPath (Join-Path $setupPublishFolder $portableSetupExecutable) -PathType Leaf)) {
            throw "LocalGPT portable setup executable is missing for $Rid."
        }
        [IO.File]::WriteAllText((Join-Path $setupPublishFolder 'RELEASE-VERSION.txt'), "$appVersion`n", $utf8NoBom)
        [IO.File]::WriteAllText((Join-Path $setupPublishFolder 'SETUP-VERSION.txt'), "$setupVersion`n", $utf8NoBom)
        [IO.File]::WriteAllText((Join-Path $setupPublishFolder 'SOURCE-SHA256.txt'), "$($script:releaseSourceFingerprint)`n", $utf8NoBom)
        $setupProtocol = Join-Path $setupPublishFolder 'protocol'
        New-Item -ItemType Directory -Path $setupProtocol -Force | Out-Null
        Copy-WirePackage $wireIdentity (Join-Path $setupProtocol $wirePackageName)
        Assert-ThirdPartyNoticeInPayload -PayloadDirectory $setupPublishFolder
        $unixAppExecutables = @('LocalGPT')
        if (Test-Path -LiteralPath (Join-Path $publishFolder 'hyperlight/bin/hluk') -PathType Leaf) {
            $unixAppExecutables += 'hyperlight/bin/hluk'
        }
        New-PortableReleaseArchive -SourceDirectory $publishFolder -DestinationPath $portableAppZip -RootFolderName $profile.AppProfile -ExpectedReleaseVersion $appVersion -WriteUnixPermissions -UnixExecutableRelativePaths $unixAppExecutables
        New-PortableReleaseArchive -SourceDirectory $setupPublishFolder -DestinationPath $portableSetupZip -RootFolderName "setup$($profile.SetupProfile)" -ExpectedReleaseVersion $appVersion -WriteUnixPermissions -UnixExecutableRelativePaths @($portableSetupExecutable)
        $script:releaseZipPaths.Add($portableAppZip)
        $script:releaseZipPaths.Add($portableSetupZip)
        Write-Host "Created portable $Rid application/setup ZIPs $portableAppZip and $portableSetupZip." -ForegroundColor Green

        $nativeArtifacts = & $script:nativeReleasePackagingScript -ProductName 'LocalGPT' -ExecutableName $appExecutable -Version $appVersion -Rid $Rid -Mode $mode -PayloadDirectory $publishFolder -OutputDirectory $artifacts -PackagingTool $script:releasePackagingTool -DependencyPolicy LocalGPT -UseContainerFallback:$UseContainerPackaging -ProvisionHomebrewTools:$ProvisionNativePackagingTools -RequireOptionalPackages:$RequireOptionalNativePackages -IncludeFlatpak:$IncludeFlatpak -IncludeArchPackage:$IncludeArchPackage -ForceRebuildArtifacts:$ForceRebuildArtifacts -DeferMacNotarization:$script:deferMacNotarization -MacIconSource (Join-Path $root 'src/LocalGPT/wwwroot/android-chrome-512x512.png') -DmgBackgroundPath (Join-Path $root 'build/assets/LocalGPT-dmg-background.png') -SkipMacNotarization:$AllowUnsignedMacPackages
        foreach ($artifact in @($nativeArtifacts)) { if (-not [string]::IsNullOrWhiteSpace([string]$artifact)) { $script:releaseZipPaths.Add([string]$artifact) } }
        # Native artifacts are now complete; do not keep another multi-gigabyte documentation-bearing RID tree alive.
        Remove-Item -LiteralPath $publishFolder, $setupPublishFolder -Recurse -Force -ErrorAction SilentlyContinue
        $transientMacApp = Join-Path $artifacts 'LocalGPT.app'
        if ($Rid.StartsWith('osx-')) { Remove-Item -LiteralPath $transientMacApp -Recurse -Force -ErrorAction SilentlyContinue }
        Write-Host "Released transient $Rid $mode staging workspace after native package validation." -ForegroundColor DarkCyan
}

function Publish-Runtime {
    param([Parameter(Mandatory)][string]$Rid)

    if (-not $Rid.StartsWith('win-')) { Publish-UnixRuntime -Rid $Rid; return }

    $profile = Resolve-ReleaseProfile $Rid
    # Profiles still own runtime/architecture/trim settings. Their historical static
    # PublishDir paths are *not* release identity: never reuse their output across
    # application versions or when -ReleaseOutputRoot selects another destination.
    $appFolder = Join-Path $artifacts "staging/$appVersion/$Rid/app"
    $setupFolder = Join-Path $artifacts "staging/$appVersion/$Rid/setup"
    $appPublishDir = $appFolder.TrimEnd([char[]]@('\', '/')) + [IO.Path]::DirectorySeparatorChar
    $setupPublishDir = $setupFolder.TrimEnd([char[]]@('\', '/')) + [IO.Path]::DirectorySeparatorChar
    $appZip = Join-Path $artifacts $profile.AppAsset
    $setupZip = Join-Path $artifacts $profile.SetupAsset

    Remove-Item $appFolder, $setupFolder, $appZip, $setupZip -Recurse -Force -ErrorAction SilentlyContinue

    $appExecutable = if ($Rid.StartsWith("win-")) { "LocalGPT.exe" } else { "LocalGPT" }
    $setupExecutable = if ($Rid.StartsWith("win-")) { "LocalGPTInstallerConsole.exe" } else { "LocalGPTInstallerConsole" }

    $buildDocumentation = "false"
    $requireDocumentationPdf = "false"
    Write-Host "Publishing LocalGPT application through profile $($profile.AppProfile)..." -ForegroundColor Cyan
    $wireProperties = Get-WireProperties
    Invoke-DotNet -Arguments (@(
        "publish", $appProject,
        "-c", $Configuration,
        "-p:Version=$appVersion",
        "-p:PublishProfile=$($profile.AppProfile)",
        "-p:PublishDir=$appPublishDir",
        "-p:PublishUrl=$appPublishDir",
        "-p:BuildLocalGptDocumentation=$buildDocumentation",
        "-p:EnableLocalGptBrowserCompilerProvisioning=false",
        "-p:SeedLocalGptGitHubPagesSnapshotOnBuild=false",
        "-p:RequireLocalGptDocumentationPdf=$requireDocumentationPdf"
    ) + $wireProperties) -FailureMessage "LocalGPT application publish failed for $Rid."

    & (Join-Path $root 'build/Assert-LocalGptReleaseRuntime.ps1') -PublishDirectory $appFolder
    $setupPublishProperties = @(
        "-p:Configuration=$Configuration",
        "-p:Version=$setupVersion",
        "-p:PublishProfile=$($profile.SetupProfile)",
        "-p:PublishDir=$setupPublishDir",
        "-p:PublishUrl=$setupPublishDir"
    )
    # Single-file publishing bundles the DLL into the installer executable.
    # Resolve the managed build output using the same profile as the publish.
    $builtSetupAssembly = & dotnet msbuild $setupProject '-nologo' '-getProperty:TargetPath' @setupPublishProperties
    if ($LASTEXITCODE -ne 0 -or $builtSetupAssembly -isnot [string] -or [string]::IsNullOrWhiteSpace($builtSetupAssembly)) {
        throw "MSBuild could not resolve the LocalGPT setup assembly path for $Rid."
    }
    Write-Host "Publishing LocalGPT setup through profile $($profile.SetupProfile)..." -ForegroundColor Cyan
    Invoke-DotNet -Arguments (@('publish', $setupProject) + $setupPublishProperties) -FailureMessage "LocalGPT setup publish failed for $Rid."

    if (-not (Test-Path (Join-Path $appFolder $appExecutable))) {
        throw "Published LocalGPT executable not found in the publish-profile output: $(Join-Path $appFolder $appExecutable)"
    }
    if (-not (Test-Path (Join-Path $setupFolder $setupExecutable))) {
        throw "Published LocalGPT setup executable not found in the publish-profile output: $(Join-Path $setupFolder $setupExecutable)"
    }

    # The setup tool has its own independent assembly version, but both shipped
    # products must carry the same authoritative LocalGPT release identity.
    Assert-WirePayload $wireIdentity $appFolder
    $publishedAssemblyPath = Join-Path $appFolder 'LocalGPT.dll'
    if (-not (Test-Path -LiteralPath $publishedAssemblyPath -PathType Leaf)) {
        throw "Published LocalGPT managed assembly is missing for ${Rid}: $publishedAssemblyPath"
    }
    $publishedAssemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($publishedAssemblyPath).Version
    $publishedSemanticVersion = "$($publishedAssemblyVersion.Major).$($publishedAssemblyVersion.Minor).$($publishedAssemblyVersion.Build)"
    if (-not [string]::Equals($publishedSemanticVersion, $appVersion, [StringComparison]::Ordinal)) {
        throw "Published LocalGPT assembly identity mismatch for ${Rid}: expected $appVersion, found $publishedSemanticVersion. Refusing to package a stale runtime."
    }
    # Read the setup version from the assembly that was compiled for this publish.
    if (-not (Test-Path -LiteralPath $builtSetupAssembly -PathType Leaf)) {
        throw "LocalGPT setup build output is missing: $builtSetupAssembly"
    }
    $builtSetupIdentity = [Reflection.AssemblyName]::GetAssemblyName($builtSetupAssembly).Version
    $builtSetupVersion = "$($builtSetupIdentity.Major).$($builtSetupIdentity.Minor).$($builtSetupIdentity.Build)"
    if (-not [string]::Equals($builtSetupVersion, $setupVersion, [StringComparison]::Ordinal)) {
        throw "LocalGPT setup assembly version $builtSetupVersion does not match setup project version $setupVersion. Refusing to ship an unverified setup binary."
    }
    $utf8NoBom = New-Object Text.UTF8Encoding($false)
    [IO.File]::WriteAllText((Join-Path $setupFolder 'SETUP-VERSION.txt'), "$setupVersion`n", $utf8NoBom)
    foreach ($payload in @($appFolder, $setupFolder)) {
        [IO.File]::WriteAllText((Join-Path $payload 'RELEASE-VERSION.txt'), "$appVersion`n", $utf8NoBom)
        [IO.File]::WriteAllText((Join-Path $payload 'SOURCE-SHA256.txt'), "$($script:releaseSourceFingerprint)`n", $utf8NoBom)
    }
    Write-Host "Validated and stamped LocalGPT $appVersion $Rid application/setup payloads." -ForegroundColor DarkCyan

    $publishedDocumentationRoot = Join-Path $appFolder "wwwroot/help-docs"
    if ($script:documentationPrepared) {
        if (-not (Test-Path -LiteralPath $script:documentationCacheRoot -PathType Container)) {
            throw "The shared LocalGPT documentation cache is missing: $script:documentationCacheRoot"
        }
        Copy-LocalGptRuntimeDocumentation -SourceRoot $script:documentationCacheRoot -DestinationRoot $publishedDocumentationRoot -Version $appVersion
        Write-Host "Reused the verified HTML documentation and compressed embedded PDF payload for $Rid." -ForegroundColor Cyan
    }

    Assert-LocalGptDocumentationPayload -DocumentationRoot $publishedDocumentationRoot -Version $appVersion
    # Match PublisherStudio's three non-destructive launchers; keep LocalGPT's
    # optional Ollama/learning/model scripts without requiring obsolete names.
    foreach ($requiredSetupLauncher in @('Install.cmd', 'Update.cmd', 'Start.cmd')) {
        if (-not (Test-Path -LiteralPath (Join-Path $setupFolder $requiredSetupLauncher) -PathType Leaf)) {
            throw "LocalGPT $Rid setup publish omitted required launcher $requiredSetupLauncher."
        }
    }
 
    $protocolAppDirectory = Join-Path $appFolder "protocol"
    New-Item -ItemType Directory -Path $protocolAppDirectory -Force | Out-Null
    Copy-WirePackage $wireIdentity (Join-Path $protocolAppDirectory $wirePackageName)
    $protocolSetupDirectory = Join-Path $setupFolder "protocol"
    New-Item -ItemType Directory -Path $protocolSetupDirectory -Force | Out-Null
    Copy-WirePackage $wireIdentity (Join-Path $protocolSetupDirectory $wirePackageName)

    if ($IncludeWindowsWrapper -and $profile.WrapperProfile) {
        if ($releaseHost -ne 'Windows') {
            Write-Warning "Skipping the optional WinUI/WebView wrapper for $Rid because it is a Windows-native finishing step. The Windows LocalGPT application and setup payloads are still cross-published from $releaseHost."
        }
        else {
            $wrapperFolder = Join-Path $artifacts "staging/$appVersion/$Rid/wrapper"
            $wrapperPublishDir = $wrapperFolder.TrimEnd([char[]]@('\', '/')) + [IO.Path]::DirectorySeparatorChar
            Remove-Item $wrapperFolder -Recurse -Force -ErrorAction SilentlyContinue
            Write-Host "Publishing the optional WinUI wrapper through profile $($profile.WrapperProfile)..." -ForegroundColor Cyan
            Invoke-DotNet -Arguments @(
                "publish", $wrapperProject,
                "-c", $Configuration,
                "-p:BuildLocalGptDocumentation=$buildDocumentation",
                "-p:PublishProfile=$($profile.WrapperProfile)",
                "-p:PublishDir=$wrapperPublishDir",
                "-p:PublishUrl=$wrapperPublishDir"
            ) -FailureMessage "WinUI wrapper publish failed for $Rid."
            Copy-Item (Join-Path $wrapperFolder "*") $appFolder -Recurse -Force
        }
    }

    # Release owns browser provisioning after all publish and optional wrapper content is in place.
    Install-ReleaseBrowserCompiler -PayloadDirectory $appFolder
    Assert-ThirdPartyNoticeInPayload -PayloadDirectory $appFolder
    Assert-ThirdPartyNoticeInPayload -PayloadDirectory $setupFolder
    # Final release-boundary check: optional wrapper/publish steps must not reintroduce stale documentation.
    Assert-LocalGptDocumentationPayload -DocumentationRoot $publishedDocumentationRoot -Version $appVersion
    # Match PublisherStudio and the original LocalGPT installer: one stable
    # runtime directory per architecture. The release VERSION is in the payload,
    # not in a nested directory that the installer will never launch.
    $appRootFolderName = $profile.AppProfile
    $setupRootFolderName = "setup$($profile.SetupProfile)"
    & (Join-Path $root 'build/Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $appFolder -TargetRuntimeIdentifier $Rid -Mode Release -VerifyOnly
    New-PortableReleaseArchive -SourceDirectory $appFolder -DestinationPath $appZip -RootFolderName $appRootFolderName -ExpectedReleaseVersion $appVersion -WriteUnixPermissions:(!$Rid.StartsWith("win-")) -UnixExecutableRelativePaths @($appExecutable)
    New-PortableReleaseArchive -SourceDirectory $setupFolder -DestinationPath $setupZip -RootFolderName $setupRootFolderName -ExpectedReleaseVersion $appVersion -WriteUnixPermissions:(!$Rid.StartsWith("win-")) -UnixExecutableRelativePaths @($setupExecutable)
    $script:releaseZipPaths.Add($appZip)
    $script:releaseZipPaths.Add($setupZip)
    Write-Host "Created portable ZIP $appZip" -ForegroundColor Green
    Write-Host "Created portable ZIP $setupZip" -ForegroundColor Green
}

function Get-RequiredRuntimeArtifactNames([string]$Rid, [string]$Version) {
    $profile = Resolve-ReleaseProfile $Rid
    $profile.AppAsset
    $profile.SetupAsset
    $baseName = "LocalGPT-$Version-$Rid-full"
    if ($Rid.StartsWith('osx-')) { "$baseName.tar.gz"; "$baseName.dmg"; "$baseName.pkg" }
    elseif ($Rid.StartsWith('linux-')) {
        "$baseName.tar.gz"
        "$baseName.deb"
        if ($IncludeArchPackage) {
            $archName = if ($Rid -ceq 'linux-x64') { 'x86_64' } else { 'aarch64' }
            "localgpt-$Version-1-$archName.pkg.tar.zst"
        }
        if ($IncludeFlatpak) { "$baseName.flatpak" }
        if ($RequireOptionalNativePackages) { "$baseName.rpm"; "$baseName.AppImage" }
    }
    elseif ($Rid -eq 'win-x64') { 'LocalGPTInstallerConsole.exe' }
}

function Get-RuntimeResumeKey {
    return "$script:releaseSourceFingerprint|$Configuration|$IncludeWindowsWrapper|$UseContainerPackaging|$ProvisionNativePackagingTools|$RequireOptionalNativePackages|$IncludeFlatpak|$IncludeArchPackage|$($wireIdentity.Sha256)"
}

function Get-ResumableRuntimeFiles([string]$Rid) {
    if ($ForceRebuildArtifacts) { return }
    $manifestPath = Join-Path $script:runtimeResumeDirectory "$Rid.json"
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { return }
    try {
        $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
        if ($manifest.Key -cne (Get-RuntimeResumeKey)) { return }
        $names = @($manifest.Files | ForEach-Object Name)
        foreach ($required in (Get-RequiredRuntimeArtifactNames -Rid $Rid -Version $appVersion)) {
            if ($required -cnotin $names) { return }
        }
        $resolved = [Collections.Generic.List[string]]::new()
        foreach ($entry in $manifest.Files) {
            $name = [string]$entry.Name
            if ($name -notmatch '^[0-9A-Za-z][0-9A-Za-z._-]+$') { return }
            $standalone = $name -ceq 'LocalGPTInstallerConsole.exe'
            if ($standalone -and $Rid -ne 'win-x64') { return }
            $path = if ($standalone) { Join-Path $script:runtimeResumeDirectory $name } else { Join-Path $artifacts $name }
            if (-not (Test-Path -LiteralPath $path -PathType Leaf) -and -not $standalone) { $path = Join-Path $artifacts "$appVersion/$name" }
            if (-not (Test-Path -LiteralPath $path -PathType Leaf) -or (Get-FileHash -LiteralPath $path).Hash -cne $entry.Sha256) { return }
            if (-not $standalone) { $resolved.Add($path) }
        }
        return $resolved.ToArray()
    }
    catch { Write-Warning "Could not verify the $Rid release cache. Its packages will be rebuilt: $($_.Exception.Message)" }
}

function Save-ResumableRuntimeFiles([string]$Rid, [string[]]$Paths) {
    New-Item -ItemType Directory -Path $script:runtimeResumeDirectory -Force | Out-Null
    if ($Rid -eq 'win-x64') {
        $standalone = Join-Path $script:runtimeResumeDirectory 'LocalGPTInstallerConsole.exe'
        Copy-Item -LiteralPath (Join-Path $artifacts "staging/$appVersion/$Rid/setup/LocalGPTInstallerConsole.exe") -Destination $standalone -Force
        $Paths += $standalone
    }
    $files = @(foreach ($path in $Paths) {
        @{ Name = [IO.Path]::GetFileName($path); Sha256 = (Get-FileHash -LiteralPath $path).Hash }
    })
    $manifestPath = Join-Path $script:runtimeResumeDirectory "$Rid.json"
    $temporary = "$manifestPath.tmp"
    @{ Key = Get-RuntimeResumeKey; Files = $files } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $temporary -Encoding utf8
    if (Test-Path -LiteralPath $manifestPath -PathType Leaf) {
        [IO.File]::Replace($temporary, $manifestPath, [NullString]::Value)
    }
    else { [IO.File]::Move($temporary, $manifestPath) }
}

function Invoke-MacCoordinatedReleaseWork([string[]]$Runtimes, [scriptblock]$Publish, [scriptblock]$Finalize) {
    $problems = [Collections.Generic.List[string]]::new()
    $packagedMacRuntimes = [Collections.Generic.List[string]]::new()
    foreach ($rid in $Runtimes) {
        try {
            & $Publish $rid
            if ($rid.StartsWith('osx-')) { $packagedMacRuntimes.Add($rid) }
            Write-Host "$rid packaging completed." -ForegroundColor Green
        }
        catch {
            $problem = "$rid packaging failed. $($_.Exception.Message)"
            $problems.Add($problem)
            Write-Warning $problem
        }
    }
    foreach ($rid in $packagedMacRuntimes) {
        foreach ($kind in @('dmg','pkg')) {
            try {
                & $Finalize $rid $kind
                Write-Host "$rid $kind notarization verified." -ForegroundColor Green
            }
            catch {
                $status = if ($_.Exception -is [TimeoutException]) { 'pending' } else { 'failed' }
                $problem = "$rid $kind notarization $status. $($_.Exception.Message)"
                $problems.Add($problem)
                Write-Warning $problem
            }
        }
    }
    if ($problems.Count -gt 0) {
        throw "Release bundle withheld. Runtime and notarization results:$([Environment]::NewLine)$($problems -join [Environment]::NewLine)"
    }
}

$releaseHost = Get-ReleaseHostFamily
$runtimes = if ($Runtime -eq "all") {
    @(Get-HostDefaultRuntimes -HostFamily $releaseHost -WithoutLinux:$SkipLinux)
} elseif ($Runtime -eq "all-rids") {
    @("win-x64", "win-x86", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64")
} else {
    @($Runtime)
}

$linuxTargets = @($runtimes | Where-Object { $_ -in @('linux-x64','linux-arm64') })
$linuxBuild = $releaseHost -eq 'Linux' -and $linuxTargets.Count -gt 0
$IncludeArchPackage = $false
if ($linuxBuild -and $ArchPackage -ne 'Off') {
    $missing = @('makepkg','fakeroot','bsdtar','zstd','pacman' | Where-Object { !(Get-Command $_ -CommandType Application -ErrorAction SilentlyContinue) })
    $IncludeArchPackage = !$missing.Count -and (& id -u) -ne '0'
    if (!$IncludeArchPackage) {
        $reason = "Arch packaging needs non-root makepkg. Missing commands: $($missing -join ', ')."
        if ($ArchPackage -eq 'Require') { throw $reason }
        Write-Host $reason
    }
}
if ($ArchPackage -eq 'Require' -and !$IncludeArchPackage) { throw 'Arch packages require a Linux build host and target.' }
if ($LinuxPackageTests -eq 'Require' -and (!$linuxBuild -or $SkipReleaseBundle)) { throw 'Package tests require a versioned Linux bundle on Linux.' }
function Test-LinuxReleasePackages {
    if (!$linuxBuild -or $SkipReleaseBundle -or $LinuxPackageTests -eq 'Off') { return }
    foreach ($target in $linuxTargets) {
        & (Join-Path $root 'build/Test-LinuxPackages.ps1') -VersionDirectory (Join-Path $artifacts $appVersion) -Runtime $target -Mode $LinuxPackageTests
    }
}

$wslLinuxRuntimes = @()
$wslResolvedDistribution = ''
$wslWasRunningBeforeProbe = $false
$wslEffectiveShutdown = $WslShutdown
$wslExecutable = $null
if ($releaseHost -eq 'Windows' -and -not $SkipLinux -and -not $WslChildBuild -and $WslLinux -ne 'Off') {
    $wslCandidates = @(
        if ($Runtime -eq 'all') {
            'linux-x64','linux-arm64'
        } else {
            $runtimes | Where-Object { $_ -in @('linux-x64','linux-arm64') }
        }
    )

    if ($wslCandidates.Count -gt 0) {
        $wslExecutable = Get-WslReleaseExecutable
        if (-not [string]::IsNullOrWhiteSpace($wslExecutable)) {
            $wslResolvedDistribution = Resolve-WslReleaseDistribution -WslExecutable $wslExecutable -RequestedDistribution $WslDistribution
        }

        if (-not [string]::IsNullOrWhiteSpace($wslResolvedDistribution)) {
            $runningBeforeProbe = @(Get-WslReleaseRunningDistributions -WslExecutable $wslExecutable)
            $wslWasRunningBeforeProbe = @($runningBeforeProbe | Where-Object { [string]::Equals($_, $wslResolvedDistribution, [StringComparison]::OrdinalIgnoreCase) }).Count -gt 0
            $wslStatus = Get-WslReleaseBuildStatus -WslExecutable $wslExecutable -Distribution $wslResolvedDistribution
            if ((-not $wslStatus.CoreReady) -and $ProvisionWslBuildTools) {
                Write-Host "Provisioning the existing WSL distribution '$wslResolvedDistribution' because -ProvisionWslBuildTools was requested..." -ForegroundColor Cyan
                & (Join-Path $root 'Setup-WslLinuxBuild.ps1') -Distribution $wslResolvedDistribution -Provision -Shutdown Never
                $wslStatus = Get-WslReleaseBuildStatus -WslExecutable $wslExecutable -Distribution $wslResolvedDistribution
            }
            $wslLicenseReady = $wslStatus.CoreReady -and (Test-WslReleaseDevExpressLicenseAvailable -WslExecutable $wslExecutable -Distribution $wslResolvedDistribution -Status $wslStatus)
            if ($wslStatus.CoreReady -and $wslLicenseReady) {
                $wslLinuxRuntimes = @($wslCandidates)
                $runtimes = @($runtimes | Where-Object { $_ -notin $wslLinuxRuntimes })
                if ($WslShutdown -eq 'IfStarted') { $wslEffectiveShutdown = if ($wslWasRunningBeforeProbe) { 'Never' } else { 'Always' } }
                Write-Host "Ready WSL Linux backend '$wslResolvedDistribution' will build: $($wslLinuxRuntimes -join ', ')." -ForegroundColor Cyan
            }
            else {
                $reason = if (-not $wslStatus.CoreReady) { Get-WslReleaseReadinessMessage $wslStatus } else { 'DevExpress build license is not available through the WSL profile or Windows license bridge.' }
                if (-not $wslWasRunningBeforeProbe) { & $wslExecutable --terminate $wslResolvedDistribution 2>$null | Out-Null }
                if ($WslLinux -eq 'Require') { throw "WSL Linux release was required, but '$wslResolvedDistribution' is not ready: $reason" }
                Write-Host "WSL Linux release backend not used: $reason" -ForegroundColor DarkCyan
                if ($Runtime -eq 'all') { Write-Host 'Continuing with the normal Windows release only. Run .\\Setup-WslLinuxBuild.ps1 -Provision to enable automatic Linux packaging.' -ForegroundColor DarkCyan }
                else { Write-Host 'Explicit Linux RIDs remain in the local runtime list, so the existing cross-publish path is preserved.' -ForegroundColor DarkCyan }
            }
        }
        else {
            if ($WslLinux -eq 'Require') { throw 'WSL Linux release was required, but no usable WSL distribution is installed and initialized.' }
            if ($Runtime -eq 'all') { Write-Host 'No ready WSL distribution was found; continuing with the normal Windows release only.' -ForegroundColor DarkCyan }
            else { Write-Host 'No ready WSL distribution was found; explicit Linux RIDs will use the existing Windows cross-publish path.' -ForegroundColor DarkCyan }
        }
    }
}

$displayRuntimes = @($runtimes) + @($wslLinuxRuntimes | ForEach-Object { "$_ (WSL)" })
Write-Host "Release host $releaseHost selected runtime(s): $($displayRuntimes -join ', ')" -ForegroundColor Cyan
$requiredReleaseArtifacts = @(foreach ($rid in @($runtimes) + @($wslLinuxRuntimes)) {
    Get-RequiredRuntimeArtifactNames -Rid $rid -Version $appVersion
})
$communityRuntimes = @()
if (-not $SkipReleaseBundle) {
    $communityRuntimes = @((@($runtimes) + @($wslLinuxRuntimes)) | Select-Object -Unique)
    foreach ($rid in $communityRuntimes) { $requiredReleaseArtifacts += "LocalGPT-WebServer-$appVersion-$rid.zip" }
}
$hyperlightPackageRids = @()
$hyperlightSupportNames = @()
$hyperlightPackageVersion = ''
if (-not $SkipReleaseBundle) {
    $hyperlightInputs = Get-Content -LiteralPath (Join-Path $root 'build/HyperlightRuntimePackages/inputs.json') -Raw | ConvertFrom-Json
    $suppliedRids = @()
    $hyperlightPackageVersion = $hyperlightInputs.protocolVersion.TrimStart('v')
    if ($restoredToolchains) {
        $hyperlightPackageVersion = $suppliedHyperlightPackageVersion
        $suppliedRids = @(Get-ChildItem -LiteralPath (Join-Path $restoredToolchains 'hyperlight-bundles') -Directory | ForEach-Object Name)
    }
    $selectedRids = @($runtimes) + @($wslLinuxRuntimes) + @($suppliedRids | Where-Object { !$SkipLinux -or $_ -notlike 'linux-*' })
    $hyperlightPackageRids = @($hyperlightInputs.drivers.PSObject.Properties.Name | Where-Object { $_ -cin $selectedRids })
    if ($hyperlightPackageRids.Count -gt 0) {
        $hyperlightSupportNames = @('PACKAGE-VERSION.txt', 'inputs.json') + @(
            $hyperlightPackageRids | ForEach-Object { "LocalGPT.Hyperlight.$_.$hyperlightPackageVersion.nupkg" }
        )
    }
}
# Resolve 1-Wire before consulting completed bundles, notarization or runtime resume state.
. (Join-Path $root 'build/WireProtocolPackage.Common.ps1')
$previousBundle = Join-Path $artifacts $appVersion
if ($SkipLinux -and (Test-Path -LiteralPath $previousBundle -PathType Container)) {
    # Completion hashes every file in this directory, including files left by another builder.
    $linuxFiles = @(Get-ChildItem -LiteralPath $previousBundle -File -Force | Where-Object {
        $_.Name -match 'linux|\.(deb|rpm|AppImage|flatpak|pkg\.tar\.zst)$'
    })
    if ($linuxFiles.Count) { throw 'The existing bundle contains Linux files. Use a fresh -ReleaseOutputRoot for -SkipLinux.' }
}
$wireResumePackage = Join-Path $script:runtimeResumeDirectory $wirePackageName
Ensure-WireProtocolPackage
$wireIdentity = Get-WirePackageIdentity $wirePackage $WireProtocolVersion $WireProtocolPackageSha256
Write-Host "1-Wire $WireProtocolVersion package SHA-256 $($wireIdentity.Sha256)"
$wireArchives = @(foreach ($target in @($runtimes) + @($wslLinuxRuntimes)) {
    (Resolve-ReleaseProfile $target).AppAsset
})
# The loose output folder is shared by multiple app versions. Only the matching version owns this pin.
foreach ($priorWire in $wireResumePackage,(Join-Path $previousBundle $wireIdentity.Name)) {
    if ((Test-Path -LiteralPath $priorWire -PathType Leaf) -and
        (Get-FileHash -LiteralPath $priorWire -Algorithm SHA256).Hash -ne $wireIdentity.Sha256) {
        throw "1-Wire package changed for $appVersion. Choose a fresh -ReleaseOutputRoot to preserve existing artifacts."
    }
}
Initialize-ReleaseArtifactSourceIdentity -Version $appVersion
New-Item -ItemType Directory -Path $script:runtimeResumeDirectory -Force | Out-Null
Copy-WirePackage $wireIdentity $wireResumePackage
Sync-WireRestoreCache $wireIdentity $buildStorage.NuGetPackages
if (-not $ForceRebuildArtifacts -and -not $SkipReleaseBundle -and (Test-ExistingReleaseBundleComplete -Version $appVersion -RequiredArtifacts $requiredReleaseArtifacts -RequiredSupportArtifacts $hyperlightSupportNames)) {
    foreach ($rid in @($runtimes) + @($wslLinuxRuntimes)) {
        $archiveName = (Resolve-ReleaseProfile -Rid $rid).AppAsset
        & (Join-Path $root 'build/Assert-LocalGptReleaseRuntime.ps1') -Archive (Join-Path (Join-Path $artifacts $appVersion) $archiveName)
    }
    Assert-WireBundle $wireIdentity $previousBundle $wireArchives
    Test-LinuxReleasePackages
    Save-WireReleaseHandoff
    Write-Host "Release $appVersion already contains all requested packages, and its SHA-256 checksums match: $(Join-Path $artifacts $appVersion)" -ForegroundColor Green
    return
}
if ($Runtime -eq 'all') {
    Write-Host "Runtime 'all' is host-aware. Use -Runtime all-rids only for an explicit cross-host publish attempt." -ForegroundColor DarkCyan
    if ($releaseHost -eq 'Windows' -and $wslLinuxRuntimes.Count -gt 0) {
        Write-Host 'Windows is the release coordinator: Windows packages are native; Linux self-contained Full packages are delegated headlessly to WSL and imported into the same release bundle.' -ForegroundColor DarkCyan
    }
    if ($SkipLinux) {
        Write-Host 'Linux packages are delegated to a separate builder. Use this same Git revision and the verified 1-Wire package.' -ForegroundColor Cyan
    }
    elseif ($releaseHost -eq 'macOS') {
        Write-Host "macOS is the full release coordinator: macOS x64/ARM64, Linux x64/ARM64, and Windows x64/x86/ARM64 application/setup payloads are built in one run." -ForegroundColor DarkCyan
        Write-Host "macOS produces native self-contained Full DMG/PKG/TAR.GZ packages; Linux self-contained Full TAR.GZ/DEB are managed and RPM uses Homebrew rpmbuild when available. AppImage remains a Linux/WSL/container finishing step." -ForegroundColor DarkCyan
        if ($IncludeWindowsWrapper) { Write-Host 'The optional WinUI/WebView wrapper remains Windows-host-only and is skipped on macOS.' -ForegroundColor DarkCyan }
    }
}
$deferMacNotarization = $releaseHost -eq 'macOS' -and @($runtimes | Where-Object { $_.StartsWith('osx-') }).Count -gt 0 -and
    (-not $AllowUnsignedMacPackages)
& (Join-Path $root 'build/Initialize-MacReleaseTrust.ps1') -ProductName 'LocalGPT' -SelectedRuntimes @($runtimes) -AllowUnsignedMacPackages:$AllowUnsignedMacPackages
$requiresNativePackaging = @($runtimes | Where-Object { -not $_.StartsWith('win-') }).Count -gt 0

$hyperlightReleaseFiles = @()
if ($hyperlightPackageRids.Count -gt 0) {
    Write-Host "[Build stage: preflight] Preparing public Hyperlight NuGets for $($hyperlightPackageRids -join ', ')." -ForegroundColor Cyan
    $hyperlightReleaseFiles = @(& (Join-Path $root 'build/Resolve-HyperlightReleasePackageFiles.ps1') `
        -RuntimeIdentifier $hyperlightPackageRids -PackageVersion $hyperlightPackageVersion `
        -ResumeDirectory $script:runtimeResumeDirectory -DownloadCache (Join-Path $env:LOCALGPT_HYPERLIGHT_BUILD_CACHE 'downloads') `
        -ArtifactDirectory $ToolchainArtifactsDirectory)
}

New-Item -ItemType Directory -Path $artifacts -Force | Out-Null
Remove-Item -LiteralPath $documentationCacheRoot -Recurse -Force -ErrorAction SilentlyContinue

# Documentation PDF assembly now also uses the shared release-packaging tool, so prepare it on every host.
$releasePackagingToolOutput = @(& (Join-Path $root 'build/Ensure-ReleasePackagingPackage.ps1') -Configuration $Configuration -Version $releasePackagingVersion)
if ($releasePackagingToolOutput.Count -ne 1 -or [string]::IsNullOrWhiteSpace([string]$releasePackagingToolOutput[0])) { throw "Release-packaging tool preparation returned $($releasePackagingToolOutput.Count) pipeline value(s); expected exactly one executable path." }
$releasePackagingTool = [string]$releasePackagingToolOutput[0]
if (-not (Test-Path -LiteralPath $releasePackagingTool -PathType Leaf)) { throw "Prepared release-packaging tool is missing: $releasePackagingTool" }
if (-not (Test-Path -LiteralPath $releasePackagingPackage -PathType Leaf)) { throw "Release-packaging package preparation did not produce $releasePackagingPackage" }

Copy-WirePackage $wireIdentity (Join-Path $artifacts $wirePackageName)
Copy-Item $releasePackagingPackage (Join-Path $artifacts $releasePackagingPackageName) -Force
if ($sharedWirePackageDirectory) {
    New-Item -ItemType Directory -Path $sharedWirePackageDirectory -Force | Out-Null
    Copy-WirePackage $wireIdentity (Join-Path $sharedWirePackageDirectory $wirePackageName)
    Copy-Item $releasePackagingPackage (Join-Path $sharedWirePackageDirectory $releasePackagingPackageName) -Force
    Write-Host "Updated shared LocalGPT protocol/release-packaging package cache: $sharedWirePackageDirectory" -ForegroundColor Green
}

# Compile the dependency-light installer before the multi-hour documentation/notarization lane.
# This deliberately catches setup-only source failures while the release can still fail cheaply.
$installerPreflightProperties = @('-p:RuntimeIdentifier=', '-p:RuntimeIdentifiers=')
Write-Host "Preflighting the LocalGPT installer compile before expensive documentation and native packaging..." -ForegroundColor Cyan
Invoke-DotNet -Arguments (@("restore", $setupProject, "--disable-parallel", "--force-evaluate") + $installerPreflightProperties) -FailureMessage "LocalGPT installer preflight restore failed."
Invoke-DotNet -Arguments (@("build", $setupProject, "-c", $Configuration, "--no-restore", "-maxcpucount:1") + $installerPreflightProperties) -FailureMessage "LocalGPT installer preflight compile failed."
Write-Host "LocalGPT installer compile preflight passed." -ForegroundColor Green

Prepare-LocalGptDocumentation

try {
    if ($deferMacNotarization) {
        Invoke-MacCoordinatedReleaseWork -Runtimes $runtimes -Publish {
            param($Rid)
            $isMacRuntime = $Rid.StartsWith('osx-')
            $cached = if (-not $isMacRuntime) { @(Get-ResumableRuntimeFiles $Rid) }
            if ($cached) {
                foreach ($file in $cached) { $script:releaseZipPaths.Add([string]$file) }
                Write-Host "Reusing SHA-256 verified $Rid packages." -ForegroundColor Green
                return
            }
            $start = $script:releaseZipPaths.Count
            Publish-Runtime $Rid
            if (-not $isMacRuntime) { Save-ResumableRuntimeFiles $Rid $script:releaseZipPaths.GetRange($start, $script:releaseZipPaths.Count - $start).ToArray() }
        } -Finalize {
            param($Rid, $Kind)
            & $script:nativeReleasePackagingScript -ProductName 'LocalGPT' -ExecutableName 'LocalGPT' -Version $appVersion -Rid $Rid -Mode Full -PayloadDirectory $artifacts -OutputDirectory $artifacts -PackagingTool $script:releasePackagingTool -FinalizeMacArtifact $Kind
        }
    }
    else {
        foreach ($rid in $runtimes) { Publish-Runtime $rid }
    }

    if ($wslLinuxRuntimes.Count -gt 0) {
        $wslArtifacts = @(& (Join-Path $root 'build/Invoke-WslLinuxRelease.ps1') `
            -ProductName LocalGPT `
            -RepositoryRoot $root `
            -OutputDirectory $artifacts `
            -PreparedDocumentationRoot $documentationCacheRoot `
            -Version $appVersion `
            -WireProtocolVersion $WireProtocolVersion -WireProtocolPackageSha256 $wireIdentity.Sha256 `
            -Runtimes $wslLinuxRuntimes `
            -Configuration $Configuration `
            -Distribution $wslResolvedDistribution `
            -BrowserCompilerSdkDirectory $browserCompilerSdk `
            -BrowserCompilerClangPath $browserCompilerClang `
            -UseContainerPackaging:$UseContainerPackaging `
            -RequireOptionalNativePackages:$RequireOptionalNativePackages `
            -KeepBuildTree:$KeepWslBuildTree `
            -Shutdown $wslEffectiveShutdown)
        foreach ($artifact in $wslArtifacts) { if (-not [string]::IsNullOrWhiteSpace([string]$artifact)) { $script:releaseZipPaths.Add([string]$artifact) } }
    }

    foreach ($rid in @($runtimes) + @($wslLinuxRuntimes)) {
        $archiveName = (Resolve-ReleaseProfile -Rid $rid).AppAsset
        $candidate = @($script:releaseZipPaths | Where-Object { [IO.Path]::GetFileName($_) -ceq $archiveName })
        if ($candidate.Count -ne 1) { throw "Expected one release archive named $archiveName." }
        & (Join-Path $root 'build/Assert-LocalGptReleaseRuntime.ps1') -Archive $candidate[0]
    }
    $documentationPdf = Join-Path $documentationCacheRoot "LocalGPT-$appVersion.pdf"
    # Publish-Runtime overrides the old .pubxml PublishDir with a release-scoped staging
    # directory. The standalone installer must be copied from that SAME published
    # setup payload as setupwinx64.zip, never from the obsolete profile directory.
    $winX64SetupFolder = Join-Path $artifacts "staging/$appVersion/win-x64/setup"
    $winX64SetupExecutable = Join-Path $winX64SetupFolder "LocalGPTInstallerConsole.exe"
    if ($deferMacNotarization -and ($runtimes -contains 'win-x64')) {
        $winX64SetupExecutable = Join-Path $script:runtimeResumeDirectory 'LocalGPTInstallerConsole.exe'
    }
    $requireWinX64Setup = @($runtimes) -contains "win-x64"
    $licensePath = Join-Path $root "LICENSE.MD"
    if (-not (Test-Path -LiteralPath $licensePath -PathType Leaf)) { $licensePath = Join-Path $root "LICENSE" }

    if (-not $SkipReleaseBundle) {
        # Optional downloads are separate from all installed desktop payloads and native signing.
        $webStage = Join-Path $artifacts "staging/$appVersion"
        New-Item -ItemType Directory -Force -Path $webStage | Out-Null
        & (Join-Path $root 'build/Publish-CommunityWebServer.ps1') -Runtime $communityRuntimes -Version $appVersion -ReleaseStage $webStage
        foreach ($rid in $communityRuntimes) {
            $script:releaseZipPaths.Add((Join-Path $webStage "LocalGPT-WebServer-$appVersion-$rid.zip"))
        }
        Complete-ReleaseBundle `
            -Version $appVersion `
            -ReleaseZipPaths @($releaseZipPaths) `
            -DocumentationPdfPath $documentationPdf `
            -WindowsX64SetupExecutablePath $winX64SetupExecutable `
            -ReadmePath (Join-Path $root "README.md") `
            -LicensePath $licensePath `
            -ThirdPartyNoticesPath $thirdPartyNoticesPath `
            -WireProtocolPackagePath $wirePackage `
            -ReleasePackagingPackagePath $releasePackagingPackage `
            -SetupIconPath (Join-Path $root "src/LocalGPT/wwwroot/favicon.ico") `
            -RequireWindowsX64Setup $requireWinX64Setup `
            -RequiredArtifacts $requiredReleaseArtifacts `
            -ReleaseSupportPaths $hyperlightReleaseFiles `
            -RequiredSupportArtifacts $hyperlightSupportNames
    }
    else {
        Write-Host 'Skipping the upload-ready version bundle because this is a delegated Linux release child.' -ForegroundColor DarkCyan
    }
}
finally {
    Remove-Item -LiteralPath $documentationCacheRoot -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath (Join-Path $artifacts "staging/$appVersion") -Recurse -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath (Join-Path $artifacts 'LocalGPT.app') -Recurse -Force -ErrorAction SilentlyContinue
    $postReleaseBuildStateCount = Clear-RepositoryReleaseBuildState -BestEffort
    if ($postReleaseBuildStateCount -gt 0) {
        Write-Host "Released $postReleaseBuildStateCount repository-local $Configuration bin/obj build-state director$(if ($postReleaseBuildStateCount -eq 1) { 'y' } else { 'ies' }) after the release attempt." -ForegroundColor DarkCyan
    }
}

$releaseBundle = if ($SkipReleaseBundle) { $artifacts } else { Join-Path $artifacts $appVersion }
Assert-WireBundle $wireIdentity $releaseBundle $wireArchives
Test-LinuxReleasePackages
Save-WireReleaseHandoff
Write-Host "Release output: $releaseBundle" -ForegroundColor Green
Write-Host "Protocol package cache: $(Join-Path $artifacts $wirePackageName)" -ForegroundColor Green
Write-Host "Release-packaging package cache: $(Join-Path $artifacts $releasePackagingPackageName)" -ForegroundColor Green
}
finally {
    try {
        $env:LOCALGPT_BROWSER_COMPILER_SDK = $previousBrowserSdk
        $env:LOCALGPT_BROWSER_COMPILER_CLANG = $previousBrowserClang
        if ($downloadedBrowserInputs -and (Test-Path -LiteralPath $downloadedBrowserInputs)) {
            Remove-Item -LiteralPath $downloadedBrowserInputs -Recurse -Force -ErrorAction SilentlyContinue
        }
        if ($restoredToolchains) {
            $env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES = $previousPreparedHyperlightRoot
            if (Test-Path -LiteralPath $restoredToolchains) {
                Remove-Item -LiteralPath $restoredToolchains -Recurse -Force -ErrorAction SilentlyContinue
            }
        }
    } finally {
        $repositoryBuildLock.Dispose()
    }
}
