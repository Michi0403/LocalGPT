[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Exercise the actual writer without invoking DocFX, a browser or the packaging build.
$tokens = $null
$errors = $null
$source = Join-Path $PSScriptRoot 'Build-Documentation.ps1'
$ast = [System.Management.Automation.Language.Parser]::ParseFile($source, [ref]$tokens, [ref]$errors)
if ($errors.Count) { throw "Cannot parse $source" }
$writers = @($ast.FindAll({
    param($node)
    $node -is [System.Management.Automation.Language.FunctionDefinitionAst] -and
        $node.Name -eq 'Set-Utf8TextFileIdempotent'
}, $true))
if ($writers.Count -ne 1) { throw 'Expected one documentation source writer.' }
$writer = $writers[0].Body.GetScriptBlock()

$fixture = [IO.Path]::GetTempFileName()
try {
    $utf8 = [Text.UTF8Encoding]::new($false)
    $text = "LocalGPT · 日本語`n`nVersion 9.0.0`n"
    $windows = $text.Replace("`n", "`r`n")
    $expected = [Convert]::ToBase64String($utf8.GetBytes($text))
    [IO.File]::WriteAllText($fixture, $windows, $utf8)
    & $writer -Path $fixture -Content ($windows + "`r`n")
    if ([Convert]::ToBase64String([IO.File]::ReadAllBytes($fixture)) -cne $expected) {
        throw 'Documentation source must be UTF-8 without a BOM, using LF and a single final newline.'
    }

    [IO.File]::SetLastWriteTimeUtc($fixture, [DateTime]::UtcNow.AddDays(-1))
    $stamp = [IO.File]::GetLastWriteTimeUtc($fixture)
    foreach ($value in @($text, $windows, $text.TrimEnd("`n"))) {
        & $writer -Path $fixture -Content $value
        if ([IO.File]::GetLastWriteTimeUtc($fixture) -ne $stamp) {
            throw 'The documentation build rewrote an unchanged checkout.'
        }
    }
    & $writer -Path $fixture -Content ($windows.Replace('9.0.0', '9.0.1'))
    if ([IO.File]::ReadAllText($fixture) -cne $text.Replace('9.0.0', '9.0.1')) {
        throw 'A real version change was lost or introduced non-LF line endings.'
    }

    $docs = Join-Path (Split-Path -Parent $PSScriptRoot) 'docs'
    foreach ($relative in @('docfx.json', 'index.md', 'pdf-cover.html', 'pdf/toc.yml')) {
        [IO.File]::Copy((Join-Path $docs $relative), $fixture, $true)
        [IO.File]::SetLastWriteTimeUtc($fixture, $stamp)
        & $writer -Path $fixture -Content ([IO.File]::ReadAllText($fixture))
        if ([IO.File]::GetLastWriteTimeUtc($fixture) -ne $stamp) {
            throw "A same-version write changed $relative. Check the LF checkout and final newline."
        }
    }
}
finally {
    [IO.File]::Delete($fixture)
}
Write-Host 'Documentation source write checks passed.'
