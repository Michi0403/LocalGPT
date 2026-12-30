[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$CacheDirectory,
    [string[]]$RuntimeIdentifier,
    [switch]$LauncherOnly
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
foreach ($rid in $RuntimeIdentifier) {
    if ($null -ne $inputs.unsupported.PSObject.Properties[$rid]) { throw "$rid is unsupported. $($inputs.unsupported.$rid)" }
    if ($rid -cnotin $available) { throw "Unknown Hyperlight target runtime identifier: $rid" }
}
if ($RuntimeIdentifier -contains 'osx-arm64' -and -not [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::OSX)) {
    throw 'The macOS Hyperlight package needs macOS to sign its launcher with the hypervisor entitlement.'
}

$output = [IO.Path]::GetFullPath($OutputDirectory)
$cache = [IO.Path]::GetFullPath($CacheDirectory)
if (Test-Path -LiteralPath $output) { throw "Bundle output already exists: $output" }
$outputParent = Split-Path -Parent $output
$null = [IO.Directory]::CreateDirectory($outputParent)
$null = [IO.Directory]::CreateDirectory($cache)
$work = Join-Path $outputParent ('.hyperlight-bundles-' + [guid]::NewGuid().ToString('N'))

. (Join-Path $PSScriptRoot 'PinnedBuildArchives.Common.ps1')
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Export-WindowsDriver([string]$Archive, [string]$Destination) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $drivers = @(
            foreach ($entry in $zip.Entries) {
                Assert-PinnedArchivePath $entry.FullName
                if ((($entry.ExternalAttributes -shr 16) -band 0xf000) -eq 0xa000) {
                    throw "Unexpected zip link: $($entry.FullName)"
                }
                if ($entry.FullName -ceq 'hluk.exe') { $entry }
            }
        )
        if ($drivers.Count -ne 1) { throw "Expected one hluk.exe in $Archive." }
        $stream = $drivers[0].Open()
        $file = [IO.File]::Open($Destination, [IO.FileMode]::CreateNew)
        try { $stream.CopyTo($file) } finally { $file.Dispose(); $stream.Dispose() }
    } finally {
        $zip.Dispose()
    }
}

try {
    $null = [IO.Directory]::CreateDirectory($work)
    $bundleRoot = Join-Path $work 'bundles'
    $null = [IO.Directory]::CreateDirectory($bundleRoot)
    $version = $inputs.protocolVersion
    $repository = 'hyperlight-dev/hyperlight-unikraft'
    $license = Get-PinnedBuildDownload "https://raw.githubusercontent.com/$repository/$version/LICENSE" (Join-Path $cache "hyperlight-$version-LICENSE.txt") $inputs.upstreamLicenseSha256
    $wabtHash = [BitConverter]::ToString([Convert]::FromBase64String($inputs.wabt.archiveIntegrity)).Replace('-', '')
    $compilerArchive = Get-PinnedBuildDownload "https://registry.npmjs.org/wabt/-/$($inputs.wabt.file)" (Join-Path $cache $inputs.wabt.file) $wabtHash 'SHA512'
    $wabtExtract = Join-Path $work 'wabt-extract'
    Expand-PinnedBuildTar $compilerArchive $wabtExtract @('package/index.js', 'package/LICENSE')
    $wabt = Join-Path $wabtExtract 'package'
    $compiler = Join-Path $wabt 'wabt.js'
    [IO.File]::Move((Join-Path $wabt 'index.js'), $compiler)
    if ((Get-FileHash -LiteralPath $compiler -Algorithm SHA256).Hash -ne $inputs.wabt.compilerSha256) {
        throw 'Pinned WABT compiler verification failed.'
    }

    $guestReceipts = @{}
    foreach ($rid in $RuntimeIdentifier) {
        $architecture = if ($rid.EndsWith('-arm64')) { 'arm64' } else { 'amd64' }
        $images = Join-Path $work "images/$architecture"
        if ($LauncherOnly) {
            # No OCI layers are fetched or staged for application builds.
            $guestReceipts[$architecture] = [ordered]@{}
            foreach ($entry in $inputs.guests.PSObject.Properties) {
                $guestReceipts[$architecture][$entry.Name] = $entry.Value.images.$architecture
            }
        } elseif (!$guestReceipts.ContainsKey($architecture)) {
            $guestReceipts[$architecture] = [ordered]@{}
            $null = [IO.Directory]::CreateDirectory($images)
            foreach ($entry in $inputs.guests.PSObject.Properties) {
                $guest = $entry.Name
                $guestRepository = "$repository/$guest"
                $digest = $entry.Value.layers.$architecture
                $layer = Join-Path $cache "$architecture-$guest.tar.gz"
                $layer = Get-PinnedBuildDownload "https://ghcr.io/v2/$guestRepository/blobs/$digest" $layer $digest.Substring(7) -GetHeaders {
                    $scope = [uri]::EscapeDataString("repository:${guestRepository}:pull")
                    $token = Invoke-RestMethod -Uri "https://ghcr.io/token?service=ghcr.io&scope=$scope" -TimeoutSec 30 -UseBasicParsing
                    @{ Authorization = "Bearer $($token.token)" }
                }
                $image = Join-Path $images "$guest.cpio"
                $layerExtract = Join-Path $work "layer-$architecture-$guest"
                Expand-PinnedBuildTar $layer $layerExtract @('initrd.cpio')
                [IO.File]::Move((Join-Path $layerExtract 'initrd.cpio'), $image)
                $guestReceipts[$architecture][$guest] = (Get-FileHash -LiteralPath $image -Algorithm SHA256).Hash
            }
        }

        $bundle = Join-Path $bundleRoot $rid
        $bin = Join-Path $bundle 'hyperlight/bin'
        $runtimes = Join-Path $bundle 'hyperlight/runtimes'
        $null = [IO.Directory]::CreateDirectory($bin)
        $null = [IO.Directory]::CreateDirectory($runtimes)
        $driver = $inputs.drivers.$rid
        $archive = Get-PinnedBuildDownload "https://github.com/$repository/releases/download/$version/$($driver.file)" (Join-Path $cache $driver.file) $driver.sha256
        $executableName = if ($rid.StartsWith('win-')) { 'hluk.exe' } else { 'hluk' }
        $executable = Join-Path $bin $executableName
        if ($rid.StartsWith('win-')) {
            Export-WindowsDriver $archive $executable
        } else {
            $driverExtract = Join-Path $work "driver-$rid"
            Expand-PinnedBuildTar $archive $driverExtract @('hluk')
            [IO.File]::Move((Join-Path $driverExtract 'hluk'), $executable)
            if (-not [Runtime.InteropServices.RuntimeInformation]::IsOSPlatform([Runtime.InteropServices.OSPlatform]::Windows)) {
                & chmod 755 $executable
                if ($LASTEXITCODE -ne 0) { throw "Could not set the executable mode for $rid." }
            }
        }
        if ($rid -eq 'osx-arm64') {
            $entitlements = Join-Path $work 'hypervisor.plist'
            [IO.File]::WriteAllText($entitlements, '<plist version="1.0"><dict><key>com.apple.security.hypervisor</key><true/></dict></plist>')
            & codesign --force --sign - --timestamp=none --entitlements $entitlements $executable
            if ($LASTEXITCODE -ne 0) { throw 'Could not sign the arm64 macOS Hyperlight launcher.' }
        }
        foreach ($guest in $inputs.guests.PSObject.Properties.Name) {
            if (!$LauncherOnly) { Copy-Item -LiteralPath (Join-Path $images "$guest.cpio") -Destination $runtimes }
        }
        Copy-Item -LiteralPath $wabt -Destination (Join-Path $bundle 'hyperlight/wabt') -Recurse
        $licenses = Join-Path $bundle 'hyperlight/licenses'
        $null = [IO.Directory]::CreateDirectory($licenses)
        Copy-Item -LiteralPath $license -Destination (Join-Path $licenses 'Hyperlight-Unikraft-LICENSE.txt')
        $receipt = [ordered]@{
            Version = $version
            TargetRuntimeIdentifier = $rid
            BinarySha256 = (Get-FileHash -LiteralPath $executable -Algorithm SHA256).Hash
            Images = $guestReceipts[$architecture]
        }
        $receipt | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $runtimes 'manifest.json') -Encoding UTF8
        & (Join-Path $PSScriptRoot 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $bundle -Mode Release -TargetRuntimeIdentifier $rid -VerifyOnly -LauncherOnly:$LauncherOnly
    }
    [IO.Directory]::Move($bundleRoot, $output)
} finally {
    if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
}
