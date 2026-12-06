function Read-HyperlightRuntimePackageChecksums {
    param([Parameter(Mandatory)][string]$ChecksumManifest)

    $checksums = @{}
    foreach ($line in Get-Content -LiteralPath $ChecksumManifest) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^([a-fA-F0-9]{64})\s+\*?([^/\\]+)$') {
            throw "Invalid checksum manifest line in $ChecksumManifest."
        }
        $name = $Matches[2].Trim()
        $hash = $Matches[1]
        if ($name -notmatch '^LocalGPT\.Hyperlight\.[A-Za-z0-9._-]+\.nupkg$') { continue }
        if ($checksums.ContainsKey($name)) { throw "Duplicate checksum for $name." }
        $checksums[$name] = $hash
    }
    return $checksums
}
