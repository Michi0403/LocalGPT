# Release publishes install the pinned SDK and compiler once, after assembling each payload.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SdkPackageDirectory,
    [Parameter(Mandatory)][string]$ClangPackageDirectory,
    [Parameter(Mandatory)][string]$ScratchRoot
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tokens = $null
$errors = $null
$script = [Management.Automation.Language.Parser]::ParseFile((Join-Path $root 'Build-Release.ps1'), [ref]$tokens, [ref]$errors)
if ($errors) { throw ($errors | Out-String) }
$functions = $script.FindAll({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] }, $true)
foreach ($name in 'Publish-Runtime', 'Publish-UnixRuntime') {
    $function = $functions | Where-Object Name -eq $name
    $commands = $function.Body.FindAll({ param($node) $node -is [Management.Automation.Language.CommandAst] }, $true)
    $publish = @($commands | Where-Object {
        $_.GetCommandName() -eq 'Invoke-DotNet' -and $_.Extent.Text -match '["'']publish["''],\s*\$appProject\b'
    })
    $install = @($commands | Where-Object { $_.GetCommandName() -eq 'Install-ReleaseBrowserCompiler' })
    if ($publish.Count -ne 1 -or $publish[0].Extent.Text -notmatch '["'']-p:EnableLocalGptBrowserCompilerProvisioning=false["'']' -or
        $install.Count -ne 1 -or $install[0].Extent.StartOffset -le $publish[0].Extent.EndOffset) {
        throw "$name must defer browser compiler installation to one release provisioning step after publish."
    }
}
. ([scriptblock]::Create(($functions | Where-Object Name -eq 'Install-ReleaseBrowserCompiler').Extent.Text))
$browserCompilerSdk = (Resolve-Path -LiteralPath $SdkPackageDirectory).Path
$browserCompilerClang = (Resolve-Path -LiteralPath $ClangPackageDirectory).Path
$payload = Join-Path ([IO.Path]::GetFullPath($ScratchRoot)) ('release-compiler-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($payload)
[IO.File]::WriteAllBytes((Join-Path $payload 'LocalGPT.dll'), [byte[]]@())
Install-ReleaseBrowserCompiler -PayloadDirectory $payload
$installedRoot = Join-Path $payload 'wwwroot/browser-compiler/toolchain'
$receipt = Get-Content -Raw -LiteralPath (Join-Path $installedRoot 'manifest.json') | ConvertFrom-Json
if (!$receipt.sdkFiles -or !$receipt.compilerFiles) { throw 'Installed compiler receipt is incomplete.' }
foreach ($asset in $receipt.sdkFiles) {
    $sourceHash = (Get-FileHash -LiteralPath (Join-Path (Join-Path $browserCompilerSdk 'dist') $asset.path)).Hash
    if ($asset.sha256 -ne $sourceHash -or (Get-FileHash -LiteralPath (Join-Path (Join-Path $installedRoot 'sdk') $asset.path)).Hash -ne $sourceHash) {
        throw "Installed SDK asset differs from the verified input: $($asset.path)"
    }
}
$descriptor = Get-Content -Raw -LiteralPath (Join-Path $root 'src/LocalGPT/wwwroot/browser-compiler/runtime.json') | ConvertFrom-Json
foreach ($asset in $descriptor.compilerFiles.PSObject.Properties) {
    if ((Get-FileHash -LiteralPath (Join-Path (Join-Path $installedRoot 'clang') $asset.Name)).Hash -ne $asset.Value) {
        throw "Installed compiler asset differs from the release descriptor: $($asset.Name)"
    }
}
Write-Output "PASS: Windows and Unix release publishes defer to one verified offline browser compiler installation. $payload"
