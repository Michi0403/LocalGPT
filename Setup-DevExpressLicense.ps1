<#
.SYNOPSIS
Set up a downloaded DevExpress .NET key on a Mac or Linux build host.
.DESCRIPTION
Run this helper separately from the unattended builds. Supply a path, never a key value.
User uses the standard DevExpress location. Machine uses LocalGPT's protected
build directory for an existing, dedicated group. Do not share personal keys.
.EXAMPLE
pwsh ./Setup-DevExpressLicense.ps1 -Scope User -LicenseFile "$HOME/Downloads/DevExpress_License.txt"
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$LicenseFile,
    [ValidateSet('User','Machine')][string]$Scope,
    [string]$BuildGroup,
    [switch]$Replace
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([IO.Path]::DirectorySeparatorChar -eq '\') {
    Write-Host 'Use the DevExpress Unified Installer on Windows and sign in to register your license.'
    return
}
Write-Host 'Download your .NET license file from https://www.devexpress.com/DX1001 on the licensed account.'
Write-Host 'Installing uncovered NuGet packages can start a 30-day trial. This helper only copies an existing file.'
if (-not $Scope) {
    Write-Host 'User installs for your account. Machine installs for permitted LocalGPT builds on this host and needs administrator access.'
    $answer = Read-Host 'Choose User [default] or Machine'
    if ([string]::IsNullOrWhiteSpace($answer)) { $Scope = 'User' } else { $Scope = $answer.Trim() }
}
if ($Scope -eq 'Machine' -and [string]::IsNullOrWhiteSpace($BuildGroup)) {
    $BuildGroup = Read-Host 'Existing dedicated group for authorized builds only'
}
if ([string]::IsNullOrWhiteSpace($LicenseFile)) {
    $defaultFile = Join-Path $env:HOME 'Downloads/DevExpress_License.txt'
    $LicenseFile = Read-Host "Path to downloaded file [default $defaultFile]"
    if ([string]::IsNullOrWhiteSpace($LicenseFile)) { $LicenseFile = $defaultFile }
}
& (Join-Path $PSScriptRoot 'build/Register-DevExpressLicense.ps1') -LicenseFile $LicenseFile -Scope $Scope -BuildGroup $BuildGroup -Replace:$Replace -WhatIf:$WhatIfPreference
