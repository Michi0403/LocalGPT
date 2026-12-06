param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$TargetRuntimeIdentifier = '',
    [ValidateSet('Developer','Release')][string]$Mode = 'Developer',
    [switch]$VerifyOnly
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Runtime images share the driver protocol of this pinned hluk release. Do not fetch "latest".
$version = 'v0.19.1'
$runtimeIds = @('python', 'dotnet-jit', 'powershell', 'node', 'quickjs', 'php', 'java', 'bash')
$runtimeTemplates = @{ python = 'python'; 'dotnet-jit' = 'dotnet'; powershell = 'powershell'; node = 'node'; quickjs = 'quickjs'; php = 'php'; java = 'java'; bash = 'bash' }
$repo = 'hyperlight-dev/hyperlight-unikraft'
$headers = @{ 'User-Agent' = 'LocalGPT-Hyperlight-Guest-Provisioner'; 'Accept' = 'application/vnd.github+json' }
$compilerHash = 'CECF06AB5C65C3B7C05BAFE601BBBA61A45E4939889C5C51351E8817AC06F48D'

function Test-CompilerPayload([string]$Root) {
    $compiler = Join-Path $Root 'hyperlight/wabt/wabt.js'
    return (Test-Path -LiteralPath (Join-Path $Root 'hyperlight/wabt/LICENSE') -PathType Leaf) -and
        (Test-Path -LiteralPath $compiler -PathType Leaf) -and
        (Get-FileHash -LiteralPath $compiler -Algorithm SHA256).Hash -eq $compilerHash
}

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
            $image = Join-Path $Root ('hyperlight/runtimes/' + $id + '.cpio')
            if (-not (Test-Path -LiteralPath $image -PathType Leaf)) { return $false }
            if ((Get-FileHash -LiteralPath $image -Algorithm SHA256).Hash -ne $metadata.Images.$id) { return $false }
        }
        return (Test-CompilerPayload $Root)
    } catch { return $false }
}

$hostRid = Get-HostRuntimeIdentifier
$effectiveTarget = if ([string]::IsNullOrWhiteSpace($TargetRuntimeIdentifier)) { $hostRid } else { $TargetRuntimeIdentifier.Trim() }
$executableName = if ($effectiveTarget.StartsWith('win-', [StringComparison]::Ordinal)) { 'hluk.exe' } else { 'hluk' }
$unsupported = @('win-x86', 'osx-x64')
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
    Write-Host "Verified all $($runtimeIds.Count) Hyperlight $version guests and WABT for $effectiveTarget in $root."
    return
}
if ($VerifyOnly) {
    throw "Incomplete or invalid Hyperlight $version bundle for $effectiveTarget in $root. Expected hluk, all $($runtimeIds.Count) guest images, the target-specific SHA-256 manifest, and WABT."
}
$prepared = if ($env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES) {
    Join-Path $env:LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES $effectiveTarget
}
if ($prepared -and (Test-Path -LiteralPath $prepared -PathType Container)) {
    if (-not (Assert-PackageComplete $prepared)) {
        throw "The prepared Hyperlight bundle failed verification for $effectiveTarget in $prepared."
    }
    $relativePaths = @("hyperlight/bin/$executableName", 'hyperlight/wabt/wabt.js', 'hyperlight/wabt/LICENSE')
    $relativePaths += @($runtimeIds | ForEach-Object { "hyperlight/runtimes/$_.cpio" })
    $relativePaths += 'hyperlight/runtimes/manifest.json'
    $license = 'hyperlight/licenses/Hyperlight-Unikraft-LICENSE.txt'
    if (Test-Path -LiteralPath (Join-Path $prepared $license) -PathType Leaf) { $relativePaths += $license }
    foreach ($relative in $relativePaths) {
        $destination = Join-Path $root $relative
        [IO.Directory]::CreateDirectory((Split-Path -Parent $destination)) | Out-Null
        Copy-Item -LiteralPath (Join-Path $prepared $relative) -Destination $destination -Force
    }
    if (-not (Assert-PackageComplete $root)) { throw "Copied Hyperlight payload failed verification for $effectiveTarget." }
    Set-OutputExecutableMode
    Write-Host "Verified and staged the prepared Hyperlight $version bundle for $effectiveTarget."
    return
}
if ($effectiveTarget -ne $hostRid) {
    throw "Hyperlight $version needs a verified $effectiveTarget bundle. Restore the target NuGet package or prepare it on that host and set LOCALGPT_HYPERLIGHT_PREPARED_BUNDLES. Current host: $hostRid."
}

$cacheBase = if (-not [string]::IsNullOrWhiteSpace($env:LOCALGPT_HYPERLIGHT_BUILD_CACHE)) { $env:LOCALGPT_HYPERLIGHT_BUILD_CACHE }
    elseif ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA 'LocalGPT/hyperlight-build-cache' }
    elseif ($env:XDG_CACHE_HOME) { Join-Path $env:XDG_CACHE_HOME 'LocalGPT/hyperlight-build-cache' }
    else { Join-Path ([Environment]::GetFolderPath('UserProfile')) '.cache/LocalGPT/hyperlight-build-cache' }
$cacheBase = [IO.Path]::GetFullPath($cacheBase)
$toolDir = Join-Path $cacheBase ('tools/' + $version + '/' + $effectiveTarget)
$tool = Join-Path $toolDir $executableName
$toolReceipt = Join-Path $toolDir 'hluk.sha256'
$downloadDir = Join-Path $cacheBase ('downloads/' + $version)
$cachePath = Join-Path $cacheBase ('images/' + $version + '/' + $effectiveTarget)
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-hluk-provision-' + [guid]::NewGuid().ToString('N'))
$oldCache = [Environment]::GetEnvironmentVariable('HLUK_CACHE_DIR')

function Install-GuestWebAssemblyCompiler {
    $archiveIntegrity = 'ba+dRL/75VQQY7RkU/CgriGbkoWAfS8TDyUlJfJhJ8KhtXgMl5dhNvoPNUcQ9IWRhW8u41glMSuZeTvsYq2rRg=='
    $archiveHash = [BitConverter]::ToString([Convert]::FromBase64String($archiveIntegrity)).Replace('-', '')
    $destination = Join-Path $root 'hyperlight/wabt'
    $compiler = Join-Path $destination 'wabt.js'
    $license = Join-Path $destination 'LICENSE'
    if (Test-CompilerPayload $root) { return }

    $cache = Join-Path $cacheBase 'wasm/wabt-1.0.39.tgz'
    $archive = Join-Path $temporary 'wabt-1.0.39.tgz'
    if ((Test-Path -LiteralPath $cache -PathType Leaf) -and
        (Get-FileHash -LiteralPath $cache -Algorithm SHA512).Hash -eq $archiveHash) {
        Copy-Item -LiteralPath $cache -Destination $archive
    } else {
        Invoke-WebRequest -Uri 'https://registry.npmjs.org/wabt/-/wabt-1.0.39.tgz' -OutFile $archive -UseBasicParsing
    }
    if ((Get-FileHash -LiteralPath $archive -Algorithm SHA512).Hash -ne $archiveHash) { throw 'WABT archive integrity verification failed.' }
    & tar -xf $archive -C $temporary package/index.js package/LICENSE
    if ($LASTEXITCODE -ne 0) { throw 'Could not extract the two pinned WABT package files.' }
    $entry = Join-Path $temporary 'package/index.js'
    if ((Get-FileHash -LiteralPath $entry -Algorithm SHA256).Hash -ne $compilerHash) { throw 'WABT compiler integrity verification failed.' }
    [IO.Directory]::CreateDirectory((Split-Path -Parent $cache)) | Out-Null
    Copy-Item -LiteralPath $archive -Destination $cache -Force
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    Copy-Item -LiteralPath $entry -Destination $compiler -Force
    Copy-Item -LiteralPath (Join-Path $temporary 'package/LICENSE') -Destination $license -Force
}

try {
    [IO.Directory]::CreateDirectory($temporary) | Out-Null
    Install-GuestWebAssemblyCompiler
    if (Assert-PackageComplete $root) {
        Set-OutputExecutableMode
        Write-Host "Verified all $($runtimeIds.Count) Hyperlight $version guests and WABT for $effectiveTarget in $root."
        return
    }

    [IO.Directory]::CreateDirectory($toolDir) | Out-Null
    [IO.Directory]::CreateDirectory($downloadDir) | Out-Null
    [IO.Directory]::CreateDirectory($cachePath) | Out-Null
    # Do not execute remotely downloaded installer scripts. Select a pinned release asset,
    # verify its SHA-256 against the upstream release inventory, then extract locally.
    $verifiedTool = (Test-Path -LiteralPath $tool -PathType Leaf) -and (Test-Path -LiteralPath $toolReceipt -PathType Leaf)
    if ($verifiedTool) {
        $verifiedTool = ((Get-FileHash -LiteralPath $tool -Algorithm SHA256).Hash -eq ((Get-Content -LiteralPath $toolReceipt -Raw).Trim()))
    }
    if (-not $verifiedTool) {
        $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/tags/$version" -Headers $headers
        $target = switch ($effectiveTarget) {
            'win-x64' { 'x86_64-pc-windows-msvc' }
            'win-arm64' { 'aarch64-pc-windows-msvc' }
            'linux-x64' { 'x86_64-unknown-linux-musl' }
            'linux-arm64' { 'aarch64-unknown-linux-musl' }
            'osx-arm64' { 'aarch64-apple-darwin' }
        }
        $baseName = "hluk-$version-$target"
        $matches = @($release.assets | Where-Object { $_.name -in @("$baseName.tar.gz", "$baseName.zip") })
        if ($matches.Count -ne 1) { throw "No unique, supported $effectiveTarget hluk release binary asset found for $version." }
        $asset = $matches[0]
        $checksumFile = Join-Path $downloadDir 'SHA256SUMS'
        $archive = Join-Path $downloadDir $asset.name
        Write-Host "Downloading pinned Hyperlight $version binary for $effectiveTarget; SHA-256 verification is mandatory."
        Invoke-WebRequest -Uri $asset.browser_download_url -Headers $headers -OutFile $archive -UseBasicParsing
        $checksumAssets = @($release.assets | Where-Object { $_.name -eq 'SHA256SUMS' })
        $expected = $null
        if ($checksumAssets.Count -eq 1) {
            Invoke-WebRequest -Uri $checksumAssets[0].browser_download_url -Headers $headers -OutFile $checksumFile -UseBasicParsing
            $line = @(Get-Content -LiteralPath $checksumFile | Where-Object { $_ -match ('\s\*?' + [regex]::Escape($asset.name) + '$') })
            if ($line.Count -ne 1) { throw "SHA256SUMS does not contain a unique checksum for $($asset.name)." }
            $checksumMatch = [regex]::Match($line[0], '^([a-fA-F0-9]{64})\s+')
            if (-not $checksumMatch.Success) { throw "SHA256SUMS contains an invalid checksum for $($asset.name)." }
            $expected = $checksumMatch.Groups[1].Value.ToUpperInvariant()
        }
        else {
            $digestProperty = $asset.PSObject.Properties['digest']
            if ($null -ne $digestProperty -and $digestProperty.Value) {
                $digestMatch = [regex]::Match([string]$digestProperty.Value, '^sha256:([0-9a-fA-F]{64})$')
                if ($digestMatch.Success) { $expected = $digestMatch.Groups[1].Value.ToUpperInvariant() }
            }
        }
        if (-not $expected) { throw "Neither the upstream SHA256SUMS nor a release asset SHA-256 digest is available for $($asset.name)." }
        if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) { throw "SHA-256 verification failed for $($asset.name)." }
        if ($asset.name.EndsWith('.zip', [StringComparison]::Ordinal)) {
            Expand-Archive -LiteralPath $archive -DestinationPath $temporary -Force
        } else {
            & tar -xzf $archive -C $temporary
            if ($LASTEXITCODE -ne 0) { throw 'Could not extract the verified Hyperlight release archive.' }
        }
        $extracted = @(Get-ChildItem -LiteralPath $temporary -Recurse -File | Where-Object { $_.Name -eq $executableName })
        if ($extracted.Count -ne 1) { throw 'Verified Hyperlight archive did not contain exactly one expected executable.' }
        Copy-Item -LiteralPath $extracted[0].FullName -Destination $tool -Force
        if (-not $effectiveTarget.StartsWith('win-', [StringComparison]::Ordinal)) { & chmod 755 $tool; if ($LASTEXITCODE -ne 0) { throw 'chmod failed on the Hyperlight executable.' } }
        if ($effectiveTarget -eq 'osx-arm64') {
            $entitlements = Join-Path $temporary 'hyperlight-entitlements.plist'
            [IO.File]::WriteAllText($entitlements, '<?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>com.apple.security.hypervisor</key><true/></dict></plist>')
            & codesign -f -s - --entitlements $entitlements $tool
            if ($LASTEXITCODE -ne 0) { throw 'Hypervisor.framework entitlement signing of hluk failed.' }
        }
        (Get-FileHash -LiteralPath $tool -Algorithm SHA256).Hash | Set-Content -LiteralPath $toolReceipt -Encoding Ascii
    }
    $toolVersion = (& $tool --version 2>&1 | Out-String)
    if ($LASTEXITCODE -ne 0 -or $toolVersion -notmatch [regex]::Escape($version.TrimStart('v'))) {
        throw "Installed hluk must match the pinned driver protocol $version; found $toolVersion"
    }
    [Environment]::SetEnvironmentVariable('HLUK_CACHE_DIR', $cachePath)
    foreach ($id in $runtimeIds) {
        Write-Host "Ensuring pinned $id Hyperlight guest runtime image is available."
        $rootfs = Join-Path $cachePath ('rootfs/ghcr.io/hyperlight-dev/hyperlight-unikraft/' + $id + '/initrd-' + $version + '.cpio')
        if (-not (Test-Path -LiteralPath $rootfs -PathType Leaf)) {
            $template = $runtimeTemplates[$id]
            $projectName = 'provision-' + $id
            Push-Location $temporary
            try {
                & $tool init $projectName --template $template --image-version ($version.TrimStart('v'))
                if ($LASTEXITCODE -ne 0) { throw "hluk init did not download the $id guest runtime image." }
            } finally { Pop-Location }
        }
        if (-not (Test-Path -LiteralPath $rootfs -PathType Leaf) -or (Get-Item -LiteralPath $rootfs).Length -lt 1024) {
            throw "Hyperlight $id rootfs could not be located in the verified OCI cache at $rootfs."
        }
    }
    $binOutput = Join-Path $root 'hyperlight/bin'
    $imageOutput = Join-Path $root 'hyperlight/runtimes'
    [IO.Directory]::CreateDirectory($binOutput) | Out-Null
    [IO.Directory]::CreateDirectory($imageOutput) | Out-Null
    Copy-Item -LiteralPath $tool -Destination (Join-Path $binOutput $executableName) -Force
    $imageHashes = @{}
    foreach ($id in $runtimeIds) {
        $rootfs = Join-Path $cachePath ('rootfs/ghcr.io/hyperlight-dev/hyperlight-unikraft/' + $id + '/initrd-' + $version + '.cpio')
        $destination = Join-Path $imageOutput ($id + '.cpio')
        Copy-Item -LiteralPath $rootfs -Destination $destination -Force
        $imageHashes[$id] = (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash
    }
    $metadata = @{
        Version = $version
        TargetRuntimeIdentifier = $effectiveTarget
        BinarySha256 = (Get-FileHash -LiteralPath (Join-Path $binOutput $executableName) -Algorithm SHA256).Hash
        Images = $imageHashes
    }
    $manifestPath = Join-Path $imageOutput 'manifest.json'
    $metadata | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    Set-OutputExecutableMode
    Write-Host "Provisioned and verified Python, .NET JIT, PowerShell, Node.js, QuickJS, PHP, Java and shell Hyperlight $version runtimes for $effectiveTarget in $root"
}
catch {
    throw "LocalGPT Hyperlight guest provisioning failed for the $effectiveTarget $Mode output: $($_.Exception.Message)"
}
finally {
    [Environment]::SetEnvironmentVariable('HLUK_CACHE_DIR', $oldCache)
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force -Recurse -ErrorAction SilentlyContinue }
}
