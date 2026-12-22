Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
& (Join-Path $PSScriptRoot 'Assert-ServiceMethodResilience.ps1') -IteratorsOnly
