[CmdletBinding()]
param([switch]$Require)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'DevExpressLicense.Common.ps1')

function Resolve-LocalGptDevExpressKey {
    foreach ($name in @('DevExpress_License','DevExpress_LicensePath')) {
        foreach ($actual in [Environment]::GetEnvironmentVariables().Keys) {
            if ($actual -ieq $name -and $actual -cne $name) {
                Write-Warning "Use the exact casing $name on macOS and Linux."
            }
        }
    }
    if (-not [string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable('DevExpress_License'))) {
        return 'DevExpress_License'
    }

    $configured = [Environment]::GetEnvironmentVariable('DevExpress_LicensePath')
    if (-not [string]::IsNullOrWhiteSpace($configured)) {
        $folder = [Environment]::ExpandEnvironmentVariables($configured.Trim())
        if ([IO.Path]::GetFileName($folder) -ceq 'DevExpress_License.txt') {
            $folder = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($folder))
        }
        $folder = [IO.Path]::GetFullPath($folder)
        if (Test-LocalGptDevExpressFile ([IO.Path]::Combine($folder,'DevExpress_License.txt'))) {
            [Environment]::SetEnvironmentVariable('DevExpress_LicensePath', $folder, 'Process')
            return 'DevExpress_LicensePath'
        }
        Write-Warning 'DevExpress_LicensePath overrides local discovery. Fix or unset it to use a registered file.'
        return $null
    }

    foreach ($scope in @('User','Machine')) {
        $folder = Get-LocalGptDevExpressDirectory -Scope $scope
        if ($folder -and (Test-LocalGptDevExpressFile ([IO.Path]::Combine($folder,'DevExpress_License.txt')))) {
            [Environment]::SetEnvironmentVariable('DevExpress_LicensePath', $folder, 'Process')
            return "$scope file"
        }
    }
}

try { $found = Resolve-LocalGptDevExpressKey }
catch { $found = $null }
if ($found) {
    Write-Host "DevExpress .NET key source detected ($found). DevExpress verifies product and version coverage during compilation." -ForegroundColor DarkGreen
    return
}

$message = 'No readable DevExpress .NET key was detected. Installing NuGet packages outside your license can start a 30-day trial. Obtain a matching key at https://www.devexpress.com/DX1001.'
if ([IO.Path]::DirectorySeparatorChar -eq '\') {
    $message += ' Use the DevExpress Unified Installer on Windows or configure DevExpress_LicensePath.'
}
else {
    $message += @'

For copy assistance, run pwsh ./Setup-DevExpressLicense.ps1 from the LocalGPT repository.
For your account, run pwsh ./Setup-DevExpressLicense.ps1 -Scope User -LicenseFile "$HOME/Downloads/DevExpress_License.txt"
For a protected build host, choose Machine. Alternatively set DevExpress_LicensePath to the folder containing DevExpress_License.txt or supply DevExpress_License via a secret store.
Keep personal keys outside source control and packages. DevExpress may issue its own warnings or compilation errors.
'@
}
if ($Require) { throw $message }
Write-Warning $message
