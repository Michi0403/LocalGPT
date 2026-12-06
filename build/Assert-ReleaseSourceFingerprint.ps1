Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'ReleaseSourceFingerprint.Common.ps1')

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('LocalGptReleaseFingerprint-' + [guid]::NewGuid().ToString('N'))
$outputs = @(
    'docs/architecture/.DS_Store'
    'docs/architecture/._diagram.md'
    'docs/input/generated.md'
    'docs/api/LocalGPT.yml'
    'docs/_site/article.html'
    'docs/.tools/browser'
    'docs/.print-book/render/browser-chunks/front-matter.html'
    'docs/LocalGPT-7.9.3.pdf'
    'src/LocalGPT/wwwroot/help-docs/index.html'
    'src/LocalGPT/obj/build.asset'
    '.github/pages/localgpt-kawaii-docs.zip'
    'artifacts/release/LocalGPT.zip'
)
$source = Join-Path $fixture 'docs/architecture/diagram.md'
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($source))
try {
    [IO.File]::WriteAllText($source, 'Authored documentation')
    $expected = Get-ReleaseSourceFingerprint -RepositoryRoot $fixture
    $revisionOne = Get-ReleaseSourceFingerprint -RepositoryRoot $fixture -HyperlightPackageVersion '0.19.1'
    $revisionTwo = Get-ReleaseSourceFingerprint -RepositoryRoot $fixture -HyperlightPackageVersion '0.19.2'
    if ($revisionOne -ceq $revisionTwo) { throw 'Changing the supplied Hyperlight NuGet version did not invalidate the release.' }
    foreach ($relative in $outputs) {
        $file = Join-Path $fixture $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($file))
        [IO.File]::WriteAllText($file, 'Generated build output')
    }
    $chunk = Join-Path $fixture 'docs/.print-book/render/browser-chunks/front-matter.html'
    $openChunk = [IO.File]::Open($chunk, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
    try {
        if ((Get-ReleaseSourceFingerprint -RepositoryRoot $fixture) -cne $expected) {
            throw 'Generated build output changed the release source fingerprint.'
        }
    }
    finally {
        $openChunk.Dispose()
    }
    Remove-Item -LiteralPath $chunk
    if ((Get-ReleaseSourceFingerprint -RepositoryRoot $fixture) -cne $expected) {
        throw 'Removal of a rendered documentation chunk changed the release source fingerprint.'
    }
    [IO.File]::AppendAllText($source, ' changed')
    if ((Get-ReleaseSourceFingerprint -RepositoryRoot $fixture) -ceq $expected) {
        throw 'An authored documentation change did not invalidate the release source fingerprint.'
    }
}
finally {
    Remove-Item -LiteralPath $fixture -Recurse -Force
}
Write-Host 'Release source fingerprint passed generated-output exclusion and authored-source change checks.' -ForegroundColor Green
