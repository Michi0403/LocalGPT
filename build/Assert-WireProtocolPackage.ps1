# Offline tests for the package, payload and release-cache contracts. No restore or application startup.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
. (Join-Path $PSScriptRoot 'WireProtocolPackage.Common.ps1')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = Split-Path -Parent $PSScriptRoot
$qa = Join-Path $root 'artifacts/qa'
$work = Join-Path $qa ('wire-' + [guid]::NewGuid().ToString('N'))
$version = '2.1.1'
$package = "LocalGPT.WireProtocolVersion.$version.nupkg"
$dll = 'LocalGPT.WireProtocolVersion.dll'
function Write-TestEntry($Zip,[string]$Name,[byte[]]$Bytes) {
    $outStream = $Zip.CreateEntry($Name).Open()
    try { $outStream.Write($Bytes,0,$Bytes.Length) } finally { $outStream.Dispose() }
}
function New-TestPackage([string]$Path,[string]$Label,[int]$Count=1,[string]$Id='LocalGPT.WireProtocolVersion') {
    $archive = [IO.Compression.ZipFile]::Open($Path,[IO.Compression.ZipArchiveMode]::Create)
    try {
        $spec = "<package><metadata><id>$Id</id><version>$version</version></metadata></package>"
        Write-TestEntry $archive 'LocalGPT.WireProtocolVersion.nuspec' ([Text.Encoding]::UTF8.GetBytes($spec))
        for ($i=0; $i -lt $Count; $i++) {
            Write-TestEntry $archive "lib/net10.0/$dll" ([Text.Encoding]::UTF8.GetBytes($Label))
        }
    } finally { $archive.Dispose() }
}
function Assert-Rejection([scriptblock]$Operation,[string]$Expected) {
    try { & $Operation | Out-Null }
    catch {
        if ($_.Exception.Message -notlike $Expected) { throw }
        return
    }
    throw "Accepted an invalid 1-Wire input. Expected: $Expected"
}
$previousCache = $env:NUGET_PACKAGES
New-Item -ItemType Directory -Path $work -Force | Out-Null
try {
    $file = Join-Path $work $package
    $old = Join-Path $work 'previous.nupkg'
    New-TestPackage $file 'current'
    New-TestPackage $old 'old'
    $identity = Get-WirePackageIdentity $file $version
    Assert-Rejection { Get-WirePackageIdentity $file '2.1.2' } 'Expected one 1-Wire version*'
    Assert-Rejection { Get-WirePackageIdentity $old $version $identity.Sha256 } '1-Wire SHA-256 mismatch*'
    foreach ($count in 0,2) {
        $bad = Join-Path $work "bad-$count.nupkg"
        New-TestPackage $bad 'bad' $count
        Assert-Rejection { Get-WirePackageIdentity $bad $version } '*1-Wire*'
    }
    $wrong = Join-Path $work 'wrong.nupkg'
    New-TestPackage $wrong 'wrong' 1 'Other'
    Assert-Rejection { Get-WirePackageIdentity $wrong $version } 'Expected one 1-Wire id*'
    $env:NUGET_PACKAGES = Join-Path $work 'nuget/p'
    Sync-WireRestoreCache $identity $env:NUGET_PACKAGES
    $env:NUGET_PACKAGES = Join-Path $work 'nuget/other'
    Assert-Rejection { Sync-WireRestoreCache $identity $env:NUGET_PACKAGES } 'Expected the configured repository*'
    $env:NUGET_PACKAGES = Join-Path $work 'nuget/packages'
    $cached = Join-Path $env:NUGET_PACKAGES "localgpt.wireprotocolversion/$version"
    New-Item -ItemType Directory -Path $cached -Force | Out-Null
    Copy-Item -LiteralPath $old -Destination (Join-Path $cached $package.ToLowerInvariant())
    Sync-WireRestoreCache $identity $env:NUGET_PACKAGES
    if (Test-Path -LiteralPath $cached) { throw 'Stale package extraction survived.' }

    New-Item -ItemType Directory -Path $cached -Force | Out-Null
    $resolved = Join-Path $cached $package.ToLowerInvariant()
    [IO.File]::WriteAllBytes((Join-Path $work $dll),[Text.Encoding]::UTF8.GetBytes('current'))
    Copy-Item -LiteralPath $old -Destination $resolved
    Assert-Rejection { Assert-WirePayload $identity $work } 'NuGet restored a different*'
    Copy-Item -LiteralPath $file -Destination $resolved -Force
    Assert-WirePayload $identity $work
    foreach ($variant in 'match','stale-dll','stale-package','stale-setup') {
        $leaf = "$variant.zip"
        $zip = [IO.Compression.ZipFile]::Open((Join-Path $work $leaf),[IO.Compression.ZipArchiveMode]::Create)
        try {
            $lib = if ($variant -eq 'stale-dll') { 'old' } else { 'current' }
            $source = if ($variant -eq 'stale-package') { $old } else { $file }
            Write-TestEntry $zip "app/$dll" ([Text.Encoding]::UTF8.GetBytes($lib))
            Write-TestEntry $zip "app/protocol/$package" ([IO.File]::ReadAllBytes($source))
        } finally { $zip.Dispose() }
        $setup = [IO.Compression.ZipFile]::Open((Join-Path $work "setup$leaf"),[IO.Compression.ZipArchiveMode]::Create)
        try {
            $inputFile = if ($variant -eq 'stale-setup') { $old } else { $file }
            Write-TestEntry $setup "setup/protocol/$package" ([IO.File]::ReadAllBytes($inputFile))
        } finally { $setup.Dispose() }
        if ($variant -eq 'match') { Assert-WireBundle $identity $work @($leaf) }
        else { Assert-Rejection { Assert-WireBundle $identity $work @($leaf) } '1-Wire content mismatch*' }
    }

    Write-Host 'Verified 1-Wire identity, SHA-256, stale restore cache and release ZIP checks.'
} finally {
    $env:NUGET_PACKAGES = $previousCache
    Remove-Item -LiteralPath $work -Recurse -Force
}
