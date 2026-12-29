# Shared by the two independent release checkouts. Package version alone cannot identify a build.
function Get-WirePackageIdentity {
    param([string]$Path, [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$Version, [string]$ExpectedSha256 = '')
    Add-Type -AssemblyName System.IO.Compression.FileSystem -ErrorAction Stop
    $file = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
    if ($file.Length -gt 32MB -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Invalid 1-Wire package: $Path" }
    $stream = [IO.File]::OpenRead($file.FullName)
    try {
        $hash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($ExpectedSha256 -and $hash -ne $ExpectedSha256) { throw "1-Wire SHA-256 mismatch for $Path. Expected $ExpectedSha256, found $hash." }
        $stream.Position = 0
        $zip = [IO.Compression.ZipArchive]::new($stream,[IO.Compression.ZipArchiveMode]::Read)
        try {
            $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
            foreach ($entry in $zip.Entries) {
                if ($entry.FullName -match '(^/|[:\\]|(^|/)\.\.(/|$))' -or !$names.Add($entry.FullName)) {
                    throw 'Unsafe or duplicate 1-Wire package entry.'
                }
            }
            $specs = @($zip.Entries | Where-Object { $_.FullName -like '*.nuspec' })
            $libs = @($zip.Entries | Where-Object { $_.FullName -like '*.dll' })
            if ($specs.Count -ne 1 -or $libs.Count -ne 1) { throw "Expected one 1-Wire nuspec and DLL, found $($specs.Count) and $($libs.Count)." }
            if ($specs[0].Length -gt 1MB -or $libs[0].Length -gt 16MB -or $libs[0].Length -eq 0 -or
                $libs[0].FullName -cne 'lib/net10.0/LocalGPT.WireProtocolVersion.dll') { throw 'Invalid 1-Wire library or nuspec size.' }
            $settings = [Xml.XmlReaderSettings]::new()
            $settings.DtdProcessing = [Xml.DtdProcessing]::Prohibit
            $settings.XmlResolver = $null
            $settings.CloseInput = $true
            $reader = [Xml.XmlReader]::Create($specs[0].Open(),$settings)
            try {
                $xml = [Xml.XmlDocument]::new()
                $xml.XmlResolver = $null
                $xml.Load($reader)
            } finally { $reader.Dispose() }
            foreach ($field in 'id','version') {
                $nodes = $xml.SelectNodes("/*[local-name()='package']/*[local-name()='metadata']/*[local-name()='$field']")
                $expected = if ($field -eq 'id') { 'LocalGPT.WireProtocolVersion' } else { $Version }
                if ($nodes.Count -ne 1 -or $nodes[0].InnerText -cne $expected) { throw "Expected one 1-Wire $field '$expected', found $($nodes.Count) field(s)." }
            }
            $lib = $libs[0].Open()
            try { $dllHash = (Get-FileHash -InputStream $lib -Algorithm SHA256).Hash.ToLowerInvariant() }
            finally { $lib.Dispose() }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
    return [pscustomobject]@{ Path=$file.FullName; Version=$Version; Sha256=$hash; DllSha256=$dllHash; Name="LocalGPT.WireProtocolVersion.$Version.nupkg" }
}

# Never replace a valid cache with an unverified download, partial copy or wrong version.
function Copy-WirePackage {
    param($Identity,[string]$Destination)
    if (Test-Path -LiteralPath $Destination -PathType Leaf) {
        if ((Get-FileHash -LiteralPath $Destination -Algorithm SHA256).Hash -eq $Identity.Sha256) { return }
    }
    $temporary = "$Destination.$([guid]::NewGuid().ToString('N')).copying"
    try {
        [IO.File]::Copy($Identity.Path,$temporary)
        if ((Get-FileHash -LiteralPath $temporary -Algorithm SHA256).Hash -ne $Identity.Sha256) { throw '1-Wire input changed during copy.' }
        Move-Item -LiteralPath $temporary -Destination $Destination -Force -ErrorAction Stop
    } finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
    }
}

# NuGet resolves a cached ID/version before consulting local sources. Invalidate only the
# generated protocol extraction inside the repository-managed NuGet cache when its bytes differ.
function Sync-WireRestoreCache {
    param($Identity,[string]$Packages)
    # LocalGPT uses nuget/p on Windows to stay below the WinUI path length limit.
    if (!$Packages -or $Packages -ne $env:NUGET_PACKAGES -or (Split-Path -Leaf $Packages) -notin @('packages','p') -or
        (Split-Path -Leaf (Split-Path -Parent $Packages)) -ne 'nuget' -or $Identity.Version -cnotmatch '^[0-9]+\.[0-9]+\.[0-9]+$') {
        throw 'Expected the configured repository NuGet package cache and a numeric 1-Wire version.'
    }
    $idRoot = Join-Path $Packages 'localgpt.wireprotocolversion'
    $folder = Join-Path $idRoot $Identity.Version
    if (!(Test-Path -LiteralPath $folder -PathType Container)) { return }
    foreach ($directory in $Packages,$idRoot,$folder) {
        if ((Get-Item -LiteralPath $directory -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Refusing linked NuGet cache: $directory" }
    }
    $archive = Join-Path $folder $Identity.Name.ToLowerInvariant()
    $library = Join-Path $folder 'lib/net10.0/LocalGPT.WireProtocolVersion.dll'
    if ((Test-Path -LiteralPath $archive -PathType Leaf) -and (Test-Path -LiteralPath $library -PathType Leaf) -and
        (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -eq $Identity.Sha256 -and
        (Get-FileHash -LiteralPath $library -Algorithm SHA256).Hash -eq $Identity.DllSha256) { return }
    if (@(Get-ChildItem -LiteralPath $folder -Force -Recurse -Attributes ReparsePoint).Count) { throw 'Refusing linked NuGet cache contents.' }
    Write-Host "Refreshing stale NuGet extraction for $($Identity.Name)."
    Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction Stop
}

function Assert-WirePayload {
    param($Identity,[string]$Directory)
    $restore = Join-Path $env:NUGET_PACKAGES "localgpt.wireprotocolversion/$($Identity.Version)"
    $resolvedPackage = Join-Path $restore $Identity.Name.ToLowerInvariant()
    if ((Get-FileHash -LiteralPath $resolvedPackage -Algorithm SHA256 -ErrorAction Stop).Hash -ne $Identity.Sha256) {
        throw 'NuGet restored a different 1-Wire package. Check package sources and cache.'
    }
    $library = Join-Path $Directory 'LocalGPT.WireProtocolVersion.dll'
    if ((Get-FileHash -LiteralPath $library -Algorithm SHA256 -ErrorAction Stop).Hash -ne $Identity.DllSha256) {
        throw "The published 1-Wire DLL differs from $($Identity.Name) in $Directory. Check restore sources and package cache."
    }
    if ((Get-FileHash -LiteralPath $Identity.Path -Algorithm SHA256).Hash -ne $Identity.Sha256) { throw '1-Wire package changed during the build.' }
    Write-Host "Verified 1-Wire DLL against $($Identity.Name) ($($Identity.Sha256))."
}

function Assert-WireBundle {
    param($Identity,[string]$Directory,[string[]]$ApplicationArchives)
    $package = Join-Path $Directory $Identity.Name
    if ((Get-FileHash -LiteralPath $package -Algorithm SHA256 -ErrorAction Stop).Hash -ne $Identity.Sha256) {
        throw "1-Wire package mismatch in $Directory. Use a fresh release root for a different package."
    }
    $archives = @($ApplicationArchives) + @(foreach ($app in $ApplicationArchives) { "setup$app" })
    foreach ($archive in $archives) {
        $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $Directory $archive))
        try {
            $libraries = @($zip.Entries | Where-Object { $_.Name -ieq 'LocalGPT.WireProtocolVersion.dll' })
            $packages = @($zip.Entries | Where-Object { $_.Name -like 'LocalGPT.WireProtocolVersion.*.nupkg' })
            $setup = $archive.StartsWith('setup',[StringComparison]::Ordinal)
            if ($libraries.Count -gt 1 -or (!$setup -and $libraries.Count -ne 1) -or
                $packages.Count -ne 1 -or $packages[0].Name -cne $Identity.Name) {
                throw "Invalid 1-Wire DLL and package counts in $archive, found $($libraries.Count) and $($packages.Count)."
            }
            foreach ($entry in ($libraries + $packages)) {
                $expected = if ($entry.Name -ceq $Identity.Name) { $Identity.Sha256 } else { $Identity.DllSha256 }
                $inputStream = $entry.Open()
                try {
                    if ($entry.Length -gt 32MB -or (Get-FileHash -InputStream $inputStream -Algorithm SHA256).Hash -ne $expected) {
                        throw "1-Wire content mismatch in $archive ($($entry.Name))."
                    }
                } finally { $inputStream.Dispose() }
            }
        } finally { $zip.Dispose() }
    }
    Write-Host "Verified 1-Wire package and application/setup archives in $Directory."
}
