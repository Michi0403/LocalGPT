if (-not (Get-Command -Name Get-FileHash -Module Microsoft.PowerShell.Utility -ErrorAction SilentlyContinue)) {
    Import-Module ([IO.Path]::Combine($PSHOME, 'Modules', 'Microsoft.PowerShell.Utility', 'Microsoft.PowerShell.Utility.psd1')) -Scope Local -ErrorAction Stop
}

function Get-ReleaseSourceFingerprint {
    param(
        [Parameter(Mandatory)][string]$RepositoryRoot,
        [AllowEmptyString()][string]$PreparedHyperlightRoot = '',
        [AllowEmptyString()][string]$HyperlightPackageVersion = ''
    )

    $root = [IO.Path]::GetFullPath($RepositoryRoot)
    $separator = [IO.Path]::DirectorySeparatorChar
    $rootPrefix = $root.TrimEnd($separator) + $separator
    $excludedNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $excludedNames.UnionWith([string[]]@('.git', '.vs', 'artifacts', 'bin', 'obj', '__pycache__', '.pytest_cache', 'packages'))
    $excludedDirectories = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $excludedDirectories.UnionWith([string[]]@(
        'docs/input'
        'docs/api'
        'docs/_site'
        'docs/.tools'
        'docs/.print-book'
        '.github/pages'
        'src/LocalGPT/wwwroot/help-docs'
    ))

    $pending = [Collections.Generic.Stack[string]]::new()
    $pending.Push($root)
    $paths = [Collections.Generic.List[string]]::new()
    while ($pending.Count -gt 0) {
        foreach ($entry in Get-ChildItem -LiteralPath $pending.Pop() -Force -ErrorAction Stop) {
            if ($excludedNames.Contains($entry.Name)) { continue }
            $relative = $entry.FullName.Substring($rootPrefix.Length).Replace($separator, [char]'/')
            if ($entry.PSIsContainer) {
                if (-not $excludedDirectories.Contains($relative) -and
                    -not ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
                    $pending.Push($entry.FullName)
                }
                continue
            }
            if ($entry.Name -ceq '.DS_Store' -or $entry.Name -clike '._*') { continue }
            if ($entry.Extension -in @('.pyc', '.pyo') -or $relative -match '^docs/LocalGPT-[^/]*\.pdf$') { continue }
            $paths.Add($relative)
        }
    }

    if ($paths.Count -eq 0) { throw 'Release source fingerprint cannot be computed from an empty source set.' }
    $paths.Sort([StringComparer]::Ordinal)
    $fingerprintLines = foreach ($relative in $paths) {
        $hash = (Get-FileHash -LiteralPath (Join-Path $root $relative) -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
        "$relative`t$hash"
    }
    if ($PreparedHyperlightRoot) {
        if (-not (Test-Path -LiteralPath $PreparedHyperlightRoot -PathType Container)) {
            throw "Prepared Hyperlight bundle directory does not exist: $PreparedHyperlightRoot"
        }
        $bundleFingerprints = foreach ($rid in 'linux-arm64','linux-x64','osx-arm64','win-arm64','win-x64') {
            $bundle = Join-Path $PreparedHyperlightRoot $rid
            if (-not (Test-Path -LiteralPath $bundle -PathType Container)) { continue }
            foreach ($path in 'hyperlight/runtimes/manifest.json','hyperlight/wabt/LICENSE','hyperlight/licenses/Hyperlight-Unikraft-LICENSE.txt') {
                $file = Join-Path $bundle $path
                if ($path -eq 'hyperlight/licenses/Hyperlight-Unikraft-LICENSE.txt' -and -not (Test-Path -LiteralPath $file -PathType Leaf)) { continue }
                $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256 -ErrorAction Stop).Hash.ToLowerInvariant()
                "prepared-hyperlight/$rid/$path`t$hash"
            }
        }
        $fingerprintLines = @($fingerprintLines) + @($bundleFingerprints)
    }
    if ($HyperlightPackageVersion) {
        $fingerprintLines = @($fingerprintLines) + "hyperlight-package-version`t$HyperlightPackageVersion"
    }
    $payload = [Text.Encoding]::UTF8.GetBytes(($fingerprintLines -join "`n"))
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($payload))).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}
