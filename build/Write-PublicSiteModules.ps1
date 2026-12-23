[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)

# Some front-end web servers serve .mjs as a download. Keep a single source
# for LocalGPT and the website, including the module worker and its engine.
$ErrorActionPreference = 'Stop'
$source = Join-Path $PSScriptRoot '../src/LocalGPT/wwwroot/taco-model'
$modules = @('peanut-panel','peanut-plan','setup-tools','model-budget','browser-council','library','expert-mixture','model-worker','meowreal-llama')
$encoding = [Text.UTF8Encoding]::new($false,$true)
if (!(Test-Path -LiteralPath $Destination -PathType Container)) { throw 'Missing website module output.' }
foreach ($module in $modules) {
    $text = [IO.File]::ReadAllText((Join-Path $source "$module.mjs"),$encoding)
    foreach ($dependency in $modules) {
        $text = $text.Replace("'./$dependency.mjs'","'./$dependency.js'").Replace("'./$dependency.mjs?","'./$dependency.js?")
    }
    # The practice module is only loaded by the application. Its control is absent on the public site.
    if (!$text.Length -or $text.Replace("'./peanut-practice.mjs'",'').Contains('.mjs')) {
        throw "Unmapped public module dependency in $module."
    }
    $target = Join-Path $Destination "$module.js"
    if (Test-Path -LiteralPath $target) {
        if ((Get-Item -LiteralPath $target).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Invalid module destination.' }
        if ([IO.File]::ReadAllText($target,$encoding) -ceq $text) { continue }
    }
    [IO.File]::WriteAllText($target,$text,$encoding)
}
