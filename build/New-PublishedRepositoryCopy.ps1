[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Repository,
    [Parameter(Mandatory)][string]$Destination
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path -LiteralPath $Repository).Path
$out = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $out) { throw 'Choose a new private destination for the independent repository.' }
if ($out.StartsWith($repositoryRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Keep recovery copies outside the original checkout.'
}

# Limit backups and subsequent mirror pushes to the published refs. Never include a stash, an unpublished topic or a worktree.
$published = @(git -C $repositoryRoot ls-remote --refs --heads --tags origin)
if ($LASTEXITCODE -ne 0 -or !($published -match "\srefs/heads/main$")) { throw 'Could not pin origin main.' }
$specs = foreach ($line in $published) {
    if ($line -cnotmatch '^([0-9a-f]{40,64})\t(refs/(heads|tags)/.+)$') { throw 'Invalid published reference.' }
    '{0}:{1}' -f $Matches[1], $Matches[2]
}
git init --quiet --bare --initial-branch=main $out
if ($LASTEXITCODE -ne 0) { throw 'Could not create an empty bare repository.' }
# Explicit object IDs make an incomplete local source fail closed. No alternates, credential storage, pruning or forced updates.
$specs | git -C $out -c fetch.fsckObjects=true -c fetch.parallel=1 fetch --quiet --atomic --no-write-fetch-head --no-tags --no-recurse-submodules --stdin $repositoryRoot
if ($LASTEXITCODE -ne 0) { throw 'The local repository does not have a complete verified copy. Fetch origin and tags, then use a fresh destination.' }
$actual = @(git -C $out for-each-ref '--format=%(objectname)%09%(refname)' refs/heads refs/tags)
if ($LASTEXITCODE -ne 0 -or !$actual -or (Compare-Object -ReferenceObject $published -DifferenceObject $actual -CaseSensitive)) {
    throw 'Recovery refs differ from the original publication.'
}
if (Test-Path -LiteralPath (Join-Path $out 'objects/info/alternates')) { throw 'An independent copy cannot borrow objects.' }
git -C $out fsck --full --no-dangling
if ($LASTEXITCODE -ne 0) { throw 'Object verification failed. Do not rely on this backup.' }
[pscustomobject]@{
    Directory = $out
    Main = ($actual -match "\srefs/heads/main$")[0].Split([char]9)[0]
    Branches = @($actual -match "\srefs/heads/").Count
    Tags = @($actual -match "\srefs/tags/").Count
}
