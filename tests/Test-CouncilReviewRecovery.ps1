[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$suite = Join-Path $PSScriptRoot 'OneWireInteraction/bin/Release/net10.0'
$app = Join-Path $root 'src/LocalGPT/bin/Release/net10.0/LocalGPT.dll'
if ((Get-FileHash -LiteralPath (Join-Path $suite 'LocalGPT.dll')).Hash -ne (Get-FileHash -LiteralPath $app).Hash) {
    throw 'Rebuild the Release fixture against the current candidate.'
}
& dotnet (Join-Path $suite 'OneWireInteraction.dll') --handoff-suite (Join-Path $root 'artifacts/validation')
if ($LASTEXITCODE -ne 0) { throw 'Council review recovery check failed.' }
