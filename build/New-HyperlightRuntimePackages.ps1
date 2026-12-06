#requires -Version 7.4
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
$inputs = Get-Content -LiteralPath (Join-Path $packageFiles 'inputs.json') -Raw | ConvertFrom-Json -AsHashtable
$available = [string[]]@($inputs.drivers.Keys)
if (!$RuntimeIdentifier) { $RuntimeIdentifier = $available }
$RuntimeIdentifier = @($RuntimeIdentifier | Select-Object -Unique)
foreach ($rid in $RuntimeIdentifier) {
    if ($inputs.unsupported.Contains($rid)) { throw "$rid is unsupported. $($inputs.unsupported[$rid])" }
    if ($rid -cnotin $available) { throw "Unknown Hyperlight target runtime identifier: $rid" }
}
if ($RuntimeIdentifier -contains 'osx-arm64' -and -not [OperatingSystem]::IsMacOS()) {
    throw 'The macOS Hyperlight package needs macOS to sign its launcher with the hypervisor entitlement.'
}
if (!$PackageVersion) { $PackageVersion = $inputs.protocolVersion.TrimStart('v') }

$output = [IO.Path]::GetFullPath($OutputDirectory)
$cache = [IO.Path]::GetFullPath($CacheDirectory)
if (Test-Path -LiteralPath $output) { throw "Package output already exists: $output" }
$outputParent = Split-Path -Parent $output
$null = [IO.Directory]::CreateDirectory($outputParent)
$null = [IO.Directory]::CreateDirectory($cache)
$work = Join-Path $outputParent ('.hyperlight-pack-' + [guid]::NewGuid().ToString('N'))

function Get-VerifiedDownload {
    param([string]$Uri, [string]$FileName, [string]$Hash, [string]$Algorithm = 'SHA256', [hashtable]$Headers)

    $file = Join-Path $cache $FileName
    if ((Test-Path -LiteralPath $file -PathType Leaf) -and
        (Get-FileHash -LiteralPath $file -Algorithm $Algorithm).Hash -eq $Hash) { return $file }

    $partial = Join-Path $cache ('.partial-' + [guid]::NewGuid().ToString('N'))
    try {
        $request = @{ Uri = $Uri; OutFile = $partial; TimeoutSec = 180 }
        if ($Headers) { $request.Headers = $Headers }
        Invoke-WebRequest @request
        if ((Get-FileHash -LiteralPath $partial -Algorithm $Algorithm).Hash -ne $Hash) {
            throw "$Algorithm verification failed for $FileName."
        }
        [IO.File]::Move($partial, $file, $true)
        return $file
    } finally {
        if (Test-Path -LiteralPath $partial) { Remove-Item -LiteralPath $partial -Force }
    }
}

function Assert-ArchivePath([string]$Name) {
    if ($Name.StartsWith('/') -or $Name -match '[\\:]|(?:^|/)\.\.(?:/|$)') {
        throw "Unsafe archive member path: $Name"
    }
}

function Copy-ArchiveFile([IO.Stream]$Source, [string]$Destination) {
    $file = [IO.File]::Open($Destination, [IO.FileMode]::CreateNew)
    try { $Source.CopyTo($file) } finally { $file.Dispose() }
}

function Export-VerifiedTarFiles {
    param([string]$Archive, [hashtable]$Destinations)

    $stream = [IO.File]::OpenRead($Archive)
    $gzip = [IO.Compression.GZipStream]::new($stream, [IO.Compression.CompressionMode]::Decompress)
    $reader = [System.Formats.Tar.TarReader]::new($gzip)
    $found = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    try {
        while ($null -ne ($entry = $reader.GetNextEntry())) {
            Assert-ArchivePath $entry.Name
            if ($entry.EntryType -eq [System.Formats.Tar.TarEntryType]::Directory) { continue }
            if ($entry.EntryType -notin @([System.Formats.Tar.TarEntryType]::RegularFile, [System.Formats.Tar.TarEntryType]::V7RegularFile)) {
                throw "Unexpected tar member type $($entry.EntryType): $($entry.Name)"
            }
            $name = $entry.Name -replace '^\./', ''
            if (!$Destinations.ContainsKey($name)) { continue }
            if (!$found.Add($name)) { throw "Duplicate tar member: $name" }
            Copy-ArchiveFile $entry.DataStream $Destinations[$name]
        }
    } finally {
        $reader.Dispose()
    }
    if ($found.Count -ne $Destinations.Count) { throw "Expected entries missing from $Archive." }
}

function Export-WindowsDriver([string]$Archive, [string]$Destination) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Archive)
    try {
        $drivers = @(
            foreach ($entry in $zip.Entries) {
                Assert-ArchivePath $entry.FullName
                if ((($entry.ExternalAttributes -shr 16) -band 0xf000) -eq 0xa000) {
                    throw "Unexpected zip link: $($entry.FullName)"
                }
                if ($entry.FullName -ceq 'hluk.exe') { $entry }
            }
        )
        if ($drivers.Count -ne 1) { throw "Expected one hluk.exe in $Archive." }
        $stream = $drivers[0].Open()
        try { Copy-ArchiveFile $stream $Destination } finally { $stream.Dispose() }
    } finally {
        $zip.Dispose()
    }
}

try {
    $null = [IO.Directory]::CreateDirectory($work)
    $feed = Join-Path $work 'feed'
    $null = [IO.Directory]::CreateDirectory($feed)
    $version = $inputs.protocolVersion
    $repository = 'hyperlight-dev/hyperlight-unikraft'
    $license = Get-VerifiedDownload "https://raw.githubusercontent.com/$repository/$version/LICENSE" "hyperlight-$version-LICENSE.txt" $inputs.upstreamLicenseSha256
    $wabt = Join-Path $work 'wabt'
    $null = [IO.Directory]::CreateDirectory($wabt)
    $wabtHash = [Convert]::ToHexString([Convert]::FromBase64String($inputs.wabt.archiveIntegrity))
    $compilerArchive = Get-VerifiedDownload "https://registry.npmjs.org/wabt/-/$($inputs.wabt.file)" $inputs.wabt.file $wabtHash 'SHA512'
    $compiler = Join-Path $wabt 'wabt.js'
    Export-VerifiedTarFiles $compilerArchive @{ 'package/index.js' = $compiler; 'package/LICENSE' = (Join-Path $wabt 'LICENSE') }
    if ((Get-FileHash -LiteralPath $compiler -Algorithm SHA256).Hash -ne $inputs.wabt.compilerSha256) {
        throw 'Pinned WABT compiler verification failed.'
    }

    $guestReceipts = @{}
    foreach ($rid in $RuntimeIdentifier) {
        $architecture = if ($rid.EndsWith('-arm64')) { 'arm64' } else { 'amd64' }
        $images = Join-Path $work "images/$architecture"
        if (!$guestReceipts.ContainsKey($architecture)) {
            $guestReceipts[$architecture] = [ordered]@{}
            $null = [IO.Directory]::CreateDirectory($images)
            foreach ($entry in $inputs.guests.GetEnumerator()) {
                $guest = $entry.Key
                $guestRepository = "$repository/$guest"
                $digest = $entry.Value.layers[$architecture]
                $layer = Join-Path $cache "$architecture-$guest.tar.gz"
                $authorization = $null
                if (!(Test-Path -LiteralPath $layer -PathType Leaf) -or
                    (Get-FileHash -LiteralPath $layer -Algorithm SHA256).Hash -ne $digest.Substring(7)) {
                    $scope = [uri]::EscapeDataString("repository:${guestRepository}:pull")
                    $token = Invoke-RestMethod -Uri "https://ghcr.io/token?service=ghcr.io&scope=$scope" -TimeoutSec 30
                    $authorization = @{ Authorization = "Bearer $($token.token)" }
                }
                $layer = Get-VerifiedDownload "https://ghcr.io/v2/$guestRepository/blobs/$digest" "$architecture-$guest.tar.gz" $digest.Substring(7) -Headers $authorization
                $image = Join-Path $images "$guest.cpio"
                Export-VerifiedTarFiles $layer @{ 'initrd.cpio' = $image }
                $guestReceipts[$architecture][$guest] = (Get-FileHash -LiteralPath $image -Algorithm SHA256).Hash
            }
        }

        $bundle = Join-Path $work "bundles/$rid"
        $bin = Join-Path $bundle 'hyperlight/bin'
        $runtimes = Join-Path $bundle 'hyperlight/runtimes'
        $null = [IO.Directory]::CreateDirectory($bin)
        $null = [IO.Directory]::CreateDirectory($runtimes)
        $driver = $inputs.drivers[$rid]
        $archive = Get-VerifiedDownload "https://github.com/$repository/releases/download/$version/$($driver.file)" $driver.file $driver.sha256
        $executableName = if ($rid.StartsWith('win-')) { 'hluk.exe' } else { 'hluk' }
        $executable = Join-Path $bin $executableName
        if ($rid.StartsWith('win-')) {
            Export-WindowsDriver $archive $executable
        } else {
            Export-VerifiedTarFiles $archive @{ 'hluk' = $executable }
            if (-not [OperatingSystem]::IsWindows()) {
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
        foreach ($guest in $inputs.guests.Keys) {
            Copy-Item -LiteralPath (Join-Path $images "$guest.cpio") -Destination $runtimes
        }
        Copy-Item -LiteralPath $wabt -Destination (Join-Path $bundle 'hyperlight') -Recurse
        $licenses = Join-Path $bundle 'hyperlight/licenses'
        $null = [IO.Directory]::CreateDirectory($licenses)
        Copy-Item -LiteralPath $license -Destination (Join-Path $licenses 'Hyperlight-Unikraft-LICENSE.txt')
        $receipt = [ordered]@{
            Version = $version
            TargetRuntimeIdentifier = $rid
            BinarySha256 = (Get-FileHash -LiteralPath $executable -Algorithm SHA256).Hash
            Images = $guestReceipts[$architecture]
        }
        $receipt | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $runtimes 'manifest.json') -Encoding utf8NoBOM
        & (Join-Path $PSScriptRoot 'Provision-HyperlightGuestRuntimes.ps1') -OutputDirectory $bundle -Mode Release -TargetRuntimeIdentifier $rid -VerifyOnly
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
