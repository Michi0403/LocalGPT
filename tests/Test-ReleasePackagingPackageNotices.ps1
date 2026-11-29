[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PackagePath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path -Parent $PSScriptRoot
$guard = Join-Path $root 'build/Assert-ReleasePackagingPackageNotices.ps1'
$source = (Resolve-Path -LiteralPath $PackagePath).ProviderPath
$changed = Join-Path ([IO.Path]::GetTempPath()) ('localgpt-package-notices-' + [guid]::NewGuid().ToString('N') + '.nupkg')

function Get-FileHash {
    throw 'Get-FileHash is deliberately unavailable to this package notice guard.'
}

& $guard -PackagePath $source -RepositoryRoot $root
[IO.File]::Copy($source, $changed)
try {
    $archive = [IO.Compression.ZipFile]::Open($changed, [IO.Compression.ZipArchiveMode]::Update)
    try {
        $entryName = 'licenses/THIRD-PARTY-NOTICES.txt'
        $archive.GetEntry($entryName).Delete()
        $stream = $archive.CreateEntry($entryName).Open()
        try { $stream.WriteByte(42) }
        finally { $stream.Dispose() }
    }
    finally { $archive.Dispose() }

    try {
        & $guard -PackagePath $changed -RepositoryRoot $root
        throw 'The package notice guard accepted modified license bytes.'
    }
    catch {
        if ($_.Exception.Message -notmatch 'stale or modified third-party license entry: licenses/THIRD-PARTY-NOTICES\.txt') {
            throw
        }
    }
}
finally { [IO.File]::Delete($changed) }

Write-Host 'Package notice guard verified original bytes and rejected tampered bytes while Get-FileHash was unavailable.'
