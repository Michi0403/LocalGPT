function Get-PinnedBuildDownload {
    param([string]$Uri, [string]$Path, [string]$Hash, [string]$Algorithm = 'SHA256', [scriptblock]$GetHeaders)

    $parent = Split-Path -Parent $Path
    $null = [IO.Directory]::CreateDirectory($parent)
    $key = $Hash.Substring(0, 24)
    $mutex = [Threading.Mutex]::new($false, "LocalGPT.ToolchainDownload.$key")
    $locked = $false
    $temporary = "$Path.$([guid]::NewGuid().ToString('N')).partial"
    try {
        try { $locked = $mutex.WaitOne([TimeSpan]::FromMinutes(10)) }
        catch [Threading.AbandonedMutexException] { $locked = $true }
        if (!$locked) { throw "Timed out waiting for $Path." }
        if ((Test-Path -LiteralPath $Path -PathType Leaf) -and
            (Get-FileHash -LiteralPath $Path -Algorithm $Algorithm).Hash -eq $Hash) { return $Path }

        Write-Host "Downloading pinned build input $([IO.Path]::GetFileName($Path))."
        $request = @{ Uri = $Uri; OutFile = $temporary; TimeoutSec = 300; UseBasicParsing = $true }
        if ($GetHeaders) { $request.Headers = & $GetHeaders }
        $protocol = [Net.ServicePointManager]::SecurityProtocol
        try {
            [Net.ServicePointManager]::SecurityProtocol = $protocol -bor [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest @request
        } finally { [Net.ServicePointManager]::SecurityProtocol = $protocol }
        if ((Get-FileHash -LiteralPath $temporary -Algorithm $Algorithm).Hash -ne $Hash) {
            throw "$Algorithm verification failed for $Uri."
        }
        Move-Item -LiteralPath $temporary -Destination $Path -Force
        return $Path
    } finally {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
        if ($locked) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}

function Assert-PinnedArchivePath([string]$Name) {
    if ($Name.StartsWith('/') -or $Name -match '[\x00-\x1f\\:]|(?:^|/)\.\.(?:/|$)') {
        throw "Unsafe archive member path: $Name"
    }
}

function Expand-PinnedBuildTar {
    param([string]$Archive, [string]$Destination, [string[]]$Members = @())

    # Windows PowerShell 5.1 and modern PowerShell use the same OS tar command.
    # Callers verify the pinned archive digest before inspecting or extracting any members.
    $details = @(& tar -tvf $Archive @Members)
    if ($LASTEXITCODE -ne 0) { throw "Could not inspect $Archive." }
    foreach ($line in $details) {
        if ($line -notmatch '^[-d]') { throw "Non-regular archive member in $Archive." }
    }
    $names = @(& tar -tf $Archive @Members)
    if ($LASTEXITCODE -ne 0 -or $names.Count -ne $details.Count -or $names.Count -eq 0) {
        throw "Could not validate member names in $Archive."
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($name in $names) {
        $relative = ($name -replace '^\./', '').TrimEnd('/')
        Assert-PinnedArchivePath $name
        if ($relative -match '(^|/)\.(/|$)|//') { throw "Ambiguous archive member path: $name" }
        if ($relative -and !$seen.Add($relative)) { throw "Duplicate archive member: $name" }
    }
    if (Test-Path -LiteralPath $Destination) { throw "Archive destination already exists: $Destination" }
    $null = [IO.Directory]::CreateDirectory($Destination)
    & tar -xf $Archive -C $Destination @Members
    if ($LASTEXITCODE -ne 0) { throw "Could not extract pinned archive $Archive." }
}
