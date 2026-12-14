[CmdletBinding()]
param([string]$Scratch = [IO.Directory]::CreateTempSubdirectory('localgpt-stock-').FullName)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$suite = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'NutsCaseAccounting/bin/Release/net10.0/NutsCaseAccounting.dll')).Path
$output = Join-Path (Resolve-Path -LiteralPath $Scratch).Path 'review-families.json'
# Independent Python computation over the ordered typed cells, normalized prompts and movement tuples.
$reference = '334B813C4F62F7DCD39B0F7607FC67010FB1FF23E4E64A020A9C88F7D1949E62'

function New-StockFixture {
    $cases = foreach ($i in 0..50) {
        $other = if ($i -eq 50) { "Port $i" } else { "Tray $i" }
        @{
            prompt = "  Review  Ｌocal fixture $i "
            rule = if ($i -eq 50) { 'refuse-duplicate-item' } else { 'deliver' }
            ledger = @{
                family = "stock-$i"; sheetName = "Fixture $i"; headers = @('Part', 'Available'); totalLabel = 'Total'
                items = @(
                    @{ item = "Port $i"; opening = $i + 7; received = 3; issued = 4 }
                    @{ item = $other; opening = 5; received = 4; issued = 3 }
                )
            }
        }
    }
    return @{ format = 'stock-reference-v1'; families = $cases }
}

function Test-StockFixture([scriptblock]$Change, [switch]$BadPin, [switch]$Valid, [switch]$Existing) {
    $plan = New-StockFixture
    & $Change $plan.families
    $path = Join-Path $Scratch ('fixture-' + [Guid]::NewGuid().ToString('N') + '.json')
    [IO.File]::WriteAllText($path, (ConvertTo-Json -InputObject $plan -Depth 10 -Compress))
    $pin = if ($BadPin) { '0' * 64 } else { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
    $messages = & dotnet $suite --prepare-stock-families $path --sha256 $pin --output $output 2>&1
    $wanted = if ($Valid) { 0 } else { 2 }
    if ($LASTEXITCODE -ne $wanted -or ($messages -join ' ') -match 'Local fixture|Ｌocal fixture|Port 0|Fixture 0') {
        throw "Unexpected exit or leaked task details in stock preparation case $Change."
    }
    if ($Valid -or $Existing) {
        if ((Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash -cne $reference) {
            throw 'Stock family contracts differ from the independently computed digest.'
        }
    } elseif (Test-Path -LiteralPath $output) { throw 'Rejected stock inputs produced an output file.' }
}

Push-Location -LiteralPath $root
try {
    Test-StockFixture {} -BadPin
    Test-StockFixture { param($c) $c[0].rule = 'refuse-duplicate-item' }
    Test-StockFixture { param($c) $c[50].rule = 'deliver' }
    Test-StockFixture { param($c) $c[1].rule = 'unchecked' }
    Test-StockFixture { param($c) $c[0].ledger.family = 'incoming-stock' }
    Test-StockFixture { param($c) $c[0].ledger.sheetName = 'not/a/sheet' }
    Test-StockFixture { param($c) $c[1].prompt = 'REVIEW LOCAL FIXTURE 0' }
    Test-StockFixture { param($c) $c[1].ledger.items = $c[0].ledger.items[1,0] }
    Test-StockFixture { param($c) $c[1].ledger.sheetName = 'Fixture 0'; $c[1].ledger.items = @(
        @{ item = 'Port 0'; opening = 8; received = 2; issued = 4 }
        $c[0].ledger.items[1]) }
    Test-StockFixture { param($c) $c[1].ledger.items = (Get-Content 'tests/NutsCaseAccounting/StockLedger.json' -Raw | ConvertFrom-Json).cases[0].items }
    Test-StockFixture { param($c) $c[1].prompt = (Get-Content 'NUTS-DEFAULT-TEAMS-SCENARIO.json' -Raw | ConvertFrom-Json).cases[0].prompt }
    Test-StockFixture { param($c) $c[0].approval = $true }
    Test-StockFixture {} -Valid
    Test-StockFixture {} -Existing
    Write-Output 'Passed independent stock reference digest, calibration exclusions, refusal rules and overwrite protection.'
}
finally { Pop-Location }
