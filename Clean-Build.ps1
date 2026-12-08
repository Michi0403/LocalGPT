<#
.SYNOPSIS
Removes generated build files and checkout-local caches.
.DESCRIPTION
Run after builds finish. Use -WhatIf to preview. Finished releases, package
feeds, documentation snapshots, and conventional .NET publish folders are
outside the cleanup scope. If you supplied a custom release output root that
overlaps a cleanup folder, pass the same path with -ReleaseOutputRoot.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string[]]$ReleaseOutputRoot = @()
)

$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath($PSScriptRoot)
$mode = if ($WhatIfPreference) { 'Preview' } else { 'Cleanup' }
Write-Host "$mode of generated build files in $repository"
$separator = [IO.Path]::DirectorySeparatorChar
$comparison = [StringComparison]::OrdinalIgnoreCase
$rootPrefix = $repository.TrimEnd($separator) + $separator
$git = (Get-Command git -CommandType Application -TotalCount 1).Source
$gitRoot = & $git -C $repository rev-parse --show-toplevel
if ($LASTEXITCODE -ne 0 -or -not [string]::Equals([IO.Path]::GetFullPath($gitRoot), $repository, $comparison)) {
    throw 'Run this script from a Git checkout containing the repository build scripts.'
}

$repositoryBuildLock = $null
if (-not $WhatIfPreference) {
    . (Join-Path $repository 'build/RepositoryBuildLock.Common.ps1')
    $repositoryBuildLock = Enter-LocalGptRepositoryBuildLock -RepositoryRoot $repository -Operation 'build cleanup'
}
try {
$trackedFiles = @(& $git -C $repository -c core.quotePath=false ls-files)
if ($LASTEXITCODE -ne 0) {
    throw 'Could not read the Git index for cleanup.'
}

# Index file and directory names once, including the parent of every tracked file.
$trackedPaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($file in $trackedFiles) {
    $entry = $file
    while ($trackedPaths.Add($entry)) {
        $slash = $entry.LastIndexOf('/')
        if ($slash -lt 0) {
            break
        }
        $entry = $entry.Substring(0, $slash)
    }
}

$protectedRoots = foreach ($path in ($ReleaseOutputRoot + @($env:FUTURE2_RELEASE_OUTPUT_ROOT))) {
    if (-not [string]::IsNullOrWhiteSpace($path)) {
        $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($path).TrimEnd($separator)
    }
}

$targets = @(
    'docs/_site'
    'docs/input'
    'docs/.tools'
    'docs/.print-book'
    'artifacts/.build-storage/documentation'
    'artifacts/.build-storage/browser-compiler'
    'artifacts/.build-storage/dotnet-home'
    'artifacts/.build-storage/hyperlight-build-cache'
    'artifacts/.build-storage/tmp'
    'artifacts/.build-storage/nuget/packages'
    'artifacts/.build-storage/nuget/p'
    'artifacts/.build-storage/nuget/http-cache'
    'artifacts/.build-storage/nuget/plugins-cache'
    'artifacts/.build-storage/nuget/scratch'
    'artifacts/.build-storage/npm-cache'
    'artifacts/.build-storage/xdg-cache'
    'src/LocalGPT/wwwroot/help-docs'
    'artifacts/development/.nuget-packages'
)

$projectFolders = $trackedFiles |
    Where-Object { $_ -match '\.(csproj|fsproj|vbproj)$' } |
    ForEach-Object { [IO.Path]::GetDirectoryName($_).Replace('\', '/') } |
    Sort-Object -Unique
foreach ($folder in $projectFolders) {
    $prefix = if ($folder) { "$folder/" } else { '' }
    $targets += "$($prefix)bin", "$($prefix)obj"
}

function Test-ReparsePoint {
    param([string]$Path)

    return [bool]([IO.File]::GetAttributes($Path) -band [IO.FileAttributes]::ReparsePoint)
}

function Get-ProtectedEntry {
    param([string]$Path)

    # Inspect every entry before descending, including file symlinks.
    $pending = [Collections.Generic.Stack[string]]::new()
    $pending.Push($Path)
    while ($pending.Count -gt 0) {
        foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($pending.Pop())) {
            $attributes = [IO.File]::GetAttributes($entry)
            if ($attributes -band [IO.FileAttributes]::ReparsePoint) {
                return $entry
            }
            if ($attributes -band [IO.FileAttributes]::Directory) {
                if ([IO.Path]::GetFileName($entry) -ieq 'publish') {
                    return $entry
                }
                $pending.Push($entry)
            }
        }
    }
}

if (Test-ReparsePoint $repository) {
    throw "The checkout root is a filesystem link: $repository"
}

# Keep authored Markdown alongside the generated API metadata.
try {
    $apiPath = Join-Path $repository 'docs/api'
    $docsPath = Join-Path $repository 'docs'
    if ((Test-Path -LiteralPath $docsPath -PathType Container) -and -not (Test-ReparsePoint $docsPath) -and
        (Test-Path -LiteralPath $apiPath -PathType Container) -and -not (Test-ReparsePoint $apiPath)) {
        $targets += @(Get-ChildItem -LiteralPath $apiPath -Filter '*.yml' -File -Force |
            ForEach-Object { 'docs/api/' + $_.Name })
    }
}
catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException], [System.Management.Automation.ItemNotFoundException] {
    if (-not $WhatIfPreference) { throw }
    Write-Warning "The generated API directory changed during the preview. Run again after the current build finishes for a complete list."
}

$removed = 0
$eligible = 0
$skipped = 0
$missing = 0
foreach ($relative in ($targets | Sort-Object -Unique)) {
    try {
        $target = [IO.Path]::GetFullPath((Join-Path $repository $relative))
        if (-not $target.StartsWith($rootPrefix, $comparison)) {
            throw "Cleanup target is outside the checkout: $target"
        }
        if ($trackedPaths.Contains($relative)) {
            Write-Warning "Skipping $relative because it contains tracked files."
            $skipped++
            continue
        }
        if ($protectedRoots | Where-Object {
            [string]::Equals($target, $_, $comparison) -or
            $_.StartsWith($target + $separator, $comparison) -or
            $target.StartsWith($_ + $separator, $comparison)
        } | Select-Object -First 1) {
            Write-Warning "Skipping $relative because it overlaps a custom release output."
            $skipped++
            continue
        }

        $current = $repository
        $linkedPath = $null
        foreach ($part in $relative.Split('/')) {
            $current = Join-Path $current $part
            if (-not (Test-Path -LiteralPath $current)) {
                break
            }
            if (Test-ReparsePoint $current) {
                $linkedPath = $current
                break
            }
        }
        if ($linkedPath) {
            Write-Warning "Skipping $relative because it crosses a filesystem link: $linkedPath"
            $skipped++
            continue
        }
        if (-not (Test-Path -LiteralPath $target)) {
            $missing++
            continue
        }

        $isDirectory = Test-Path -LiteralPath $target -PathType Container
        if ($isDirectory) {
            $protectedEntry = Get-ProtectedEntry $target
            if ($protectedEntry) {
                Write-Warning "Skipping $relative because it contains a filesystem link or publish directory: $protectedEntry"
                $skipped++
                continue
            }
        }
        $eligible++
        if ($PSCmdlet.ShouldProcess($target, 'Remove generated build output')) {
            Write-Host "Removing $relative"
            Remove-Item -LiteralPath $target -Force -Recurse:$isDirectory
            $removed++
        }
    }
    catch [IO.FileNotFoundException], [IO.DirectoryNotFoundException], [System.Management.Automation.ItemNotFoundException] {
        if (-not $WhatIfPreference) { throw }
        Write-Warning "Skipping $relative because it changed during the preview."
        $skipped++
    }
}

if ($WhatIfPreference) {
    Write-Host "Preview complete. Would remove $eligible, skipped $skipped, already absent $missing."
}
else {
    Write-Host "Cleanup complete. Removed $removed, left in place $($eligible - $removed), skipped $skipped, already absent $missing."
}
}
finally {
    if ($null -ne $repositoryBuildLock) { $repositoryBuildLock.Dispose() }
}
