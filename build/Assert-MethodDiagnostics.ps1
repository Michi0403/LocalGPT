Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# Check the full source inventory and retain the extra checks for policy-sensitive methods.
& (Join-Path $PSScriptRoot 'Invoke-ArchitectureAudit.ps1') -Mode methods
foreach ($guard in 'Assert-ServiceArchitecture.ps1', 'Assert-XmlDocumentationCoverage.ps1', 'Assert-ArchitectureTasks.ps1', 'Assert-DatabaseMigrationBootstrap.ps1') {
    & (Join-Path $PSScriptRoot $guard)
    if (-not $?) { throw "Required architecture check failed in $guard." }
}
Write-Host 'PowerShell service diagnostics architecture validation completed.'
