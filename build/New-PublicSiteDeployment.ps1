[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$PublisherDocumentation,
    [string]$GalleryHtml
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$area = [IO.Path]::GetFullPath($Destination)
if ($area.StartsWith($root + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Keep public site deployment outputs outside the source checkout.'
}
if ($env:GIT_DIR -or $env:GIT_WORK_TREE -or $env:GIT_INDEX_FILE -or $env:GIT_OBJECT_DIRECTORY) {
    throw 'Use an ordinary shell without Git directory overrides.'
}
[void][IO.Directory]::CreateDirectory($area)
if ((Get-Item -LiteralPath $area).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Choose a regular output directory.' }
$candidate = Join-Path $area ([Guid]::NewGuid().ToString('N'))
$site = Join-Path $candidate 'webapp'
$tool = Join-Path $candidate 'operator'
$packages = Join-Path $candidate 'packages'
[void][IO.Directory]::CreateDirectory($packages)
foreach ($project in @('Public', 'SiteDeployment')) {
    $target = if ($project -eq 'Public') { $site } else { $tool }
    $source = Join-Path $root "src/LocalGPT.$project/LocalGPT.$project.csproj"
    & dotnet publish $source --no-restore -c Release -o $target -m:1 -p:UseSharedCompilation=false -p:DebugType=None
    if ($LASTEXITCODE -ne 0) { throw "Could not publish $project." }
}
if ($PublisherDocumentation) {
    $docs = Get-Item -LiteralPath $PublisherDocumentation
    if ($docs.PSIsContainer -or ($docs.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Supply a regular PublisherStudio DocFX archive.'
    }
    $copy = Join-Path $site 'publisherstudio-docfx.zip'
    [IO.File]::Copy($docs.FullName, $copy, $false)
    if ((Get-FileHash -LiteralPath $copy).Hash -ne '98742E9E2F883D62CFFE7EF0C38CDDF6CBFC033AE0929AF3D7125740DC7085A6') {
        throw 'Review and pin the PublisherStudio Pages snapshot before packaging.'
    }
}
if ($GalleryHtml) {
    $export = Get-Item -LiteralPath $GalleryHtml
    if ($export.PSIsContainer -or ($export.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $export.Length -ne 42356343) {
        throw 'Supply the reviewed single-file Council gallery.'
    }
    $folder = [IO.Directory]::CreateDirectory((Join-Path $site 'downloads'))
    [IO.File]::Copy($export.FullName, (Join-Path $folder.FullName 'CouncilGallery.html'), $false)
}
# The site checks the digest before the export can enter a package.
& dotnet (Join-Path $site 'LocalGPT.Public.dll') --verify
if ($LASTEXITCODE -ne 0) { throw 'Public site verification failed.' }
& dotnet (Join-Path $tool 'LocalGPT.SiteDeployment.dll') pack $site $packages
if ($LASTEXITCODE -ne 0) { throw 'Site package was rejected.' }
$zip = @(Get-ChildItem -LiteralPath $packages -Filter 'site-*.zip' -File)
if ($zip.Count -ne 1) { throw 'Expected one verified site bundle.' }
$hash = (Get-FileHash -LiteralPath $zip[0].FullName -Algorithm SHA256).Hash
if ($zip[0].Name -cne "site-$hash.zip") { throw 'Package identity changed.' }

# The deployment repository has its own history. It never inherits the source remote or the development index.
$repository = Join-Path $area 'public-site.git'
$branch = 'refs/heads/codex/public-site'
if (!(Test-Path -LiteralPath $repository)) {
    git init --quiet --bare --initial-branch=codex/public-site $repository
    if ($LASTEXITCODE -ne 0) { throw 'Failed to create the private deployment repository.' }
}
if (((Get-Item -LiteralPath $repository).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
    (git -C $repository rev-parse --is-bare-repository) -ne 'true' -or
    (git -C $repository symbolic-ref HEAD) -cne $branch) { throw 'Expected the dedicated bare deployment repository.' }
$parent = git -C $repository rev-parse --verify --quiet $branch
if ($LASTEXITCODE -notin @(0,1)) { throw 'Cannot read the previous deployment.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip[0].FullName)
try {
    $entries = foreach ($entry in $archive.Entries) {
        $name = $entry.FullName
        if ($name -cnotmatch '^[a-zA-Z0-9._/-]+$' -or $name -match '(^|/)\.' -or $name.StartsWith('/')) {
            throw 'Unexpected public site member.'
        }
        # The offline export is a deployable artifact with a runtime license. Keep it out of Git.
        if ($name -ceq 'downloads/CouncilGallery.html') { continue }
        $file = Join-Path $site $name
        $data = $entry.Open()
        try { $expected = (Get-FileHash -InputStream $data -Algorithm SHA256).Hash }
        finally { $data.Dispose() }
        $blob = git -C $repository hash-object -w --no-filters -- $file
        if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -cne $expected) {
            throw 'Published file diverged from the reviewed package.'
        }
        "100644 $blob" + [char]9 + $name
    }
}
finally { $archive.Dispose() }

$env:GIT_INDEX_FILE = Join-Path $candidate 'candidate.index'
try {
    $entries | git -C $repository update-index --index-info
    if ($LASTEXITCODE -ne 0) { throw 'Could not prepare the deployment index.' }
    $tree = git -C $repository write-tree
    if ($LASTEXITCODE -ne 0) { throw 'Could not write deployment tree.' }
}
finally { Remove-Item Env:GIT_INDEX_FILE }
$parents = @()
if ($parent) { $parents = @('-p', $parent) }
$commit = git -C $repository commit-tree $tree @parents -m "Stage verified LocalGPT public site $hash"
if ($LASTEXITCODE -ne 0) { throw 'Check the local Git author configuration.' }
$expectedParent = if ($parent) { $parent } else { '0' * $commit.Length }
git -C $repository update-ref $branch $commit $expectedParent
if ($LASTEXITCODE -ne 0) { throw 'Deployment history changed concurrently. Review before retrying.' }
Write-Output "Site folder $site"
Write-Output "Package $($zip[0].FullName)"
Write-Output "Local Git candidate $commit in $repository. No network push or activation performed."
