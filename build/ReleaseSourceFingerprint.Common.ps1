if (-not (Get-Command -Name Get-FileHash -Module Microsoft.PowerShell.Utility -ErrorAction SilentlyContinue)) {
    Import-Module ([IO.Path]::Combine($PSHOME, 'Modules', 'Microsoft.PowerShell.Utility', 'Microsoft.PowerShell.Utility.psd1')) -Scope Local -ErrorAction Stop
}

function Get-ReleaseSourceFingerprint {
    param([Parameter(Mandatory)][string]$RepositoryRoot)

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
    $payload = [Text.Encoding]::UTF8.GetBytes(($fingerprintLines -join "`n"))
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return ([BitConverter]::ToString($sha.ComputeHash($payload))).Replace('-', '').ToLowerInvariant()
    }
    finally {
        $sha.Dispose()
    }
}
