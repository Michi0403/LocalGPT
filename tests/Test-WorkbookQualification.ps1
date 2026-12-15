[CmdletBinding()]
param([Parameter(Mandatory)][string]$PublisherRoot, [switch]$IncludeStockReferences)

# Use the two trusted Release harnesses. The receiver writes one XLSX. Each sender owns a separate database.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$receiver = (Resolve-Path -LiteralPath (Join-Path $PublisherRoot 'tests/NativeDelivery/bin/Release/net10.0/NativeDelivery.dll')).Path
$sender = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'OneWireInteraction/bin/Release/net10.0/OneWireInteraction.dll')).Path
$scratch = Join-Path $root ('artifacts/validation/workbook-check-' + [Guid]::NewGuid().ToString('N'))
$native = Join-Path $scratch 'receiver'

function Invoke-WorkbookFixture([string]$Directory, [string]$Assembly, [string[]]$Arguments) {
    [void][IO.Directory]::CreateDirectory($Directory)
    $settings = @{
        CFFIXED_USER_HOME = $Directory
        HOME = $Directory
        LOCALAPPDATA = $Directory
        APPDATA = $Directory
        USERPROFILE = $Directory
        XDG_DATA_HOME = $Directory
        LocalGptDatabase__Path = (Join-Path $Directory 'qa.db')
        DOTNET_USE_POLLING_FILE_WATCHER = '1'
        DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE = 'false'
    }
    $previous = @{}
    try {
        foreach ($name in $settings.Keys) {
            $previous[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
            [Environment]::SetEnvironmentVariable($name, $settings[$name], 'Process')
        }
        $workingRoot = if ($Assembly -eq $receiver) { $PublisherRoot } else { $root }
        Push-Location -LiteralPath $workingRoot
        try {
            & dotnet $Assembly @Arguments
            if ($LASTEXITCODE -ne 0) { throw "Workbook fixture failed in $Directory." }
        }
        finally { Pop-Location }
    }
    finally {
        foreach ($name in $previous.Keys) {
            [Environment]::SetEnvironmentVariable($name, $previous[$name], 'Process')
        }
    }
}

foreach ($phase in @('create', 'replay')) {
    Invoke-WorkbookFixture (Join-Path $native 'profile') $receiver @("--goal-workbook-$phase", $native)
}
if ($IncludeStockReferences) {
    & (Join-Path $PSScriptRoot 'Test-StockFamilyPreparation.ps1') -Scratch $scratch
}
foreach ($mode in @('memory', 'no-memory')) {
    foreach ($variant in @('balance-match', 'balance-revise')) {
        $profile = Join-Path $scratch "workbook-audit-$mode-$variant"
        if ($IncludeStockReferences) {
            [void][IO.Directory]::CreateDirectory($profile)
            Copy-Item -LiteralPath (Join-Path $scratch 'review-families.json') -Destination $profile
        }
        Invoke-WorkbookFixture $profile $sender @('--paired-workbook-audit', $profile, $native, $mode, $variant)
        if ($IncludeStockReferences) {
            Invoke-WorkbookFixture $profile $sender @('--inspect-stock-schedule', $profile)
        }
    }
}
Write-Output "Passed four workbook qualification profiles in $scratch."
