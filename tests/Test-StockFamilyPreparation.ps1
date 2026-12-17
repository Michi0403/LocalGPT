[CmdletBinding()]
param([string]$LocalGptBin = (Join-Path $PSScriptRoot "../artifacts/benchmark-checks"), [string]$Scratch = [IO.Directory]::CreateTempSubdirectory('localgpt-stock-').FullName)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$suite = (Resolve-Path -LiteralPath (Join-Path $LocalGptBin 'LocalGPT.dll')).Path
$output = Join-Path (Resolve-Path -LiteralPath $Scratch).Path 'review-families.json'
# Independent Python computation over the ordered typed cells, normalized prompts and movement tuples.
$reference = '45383CA2DC7D05B62A9238F922AA000F17973840B25821AD6B7FA6E8952DDCAB'

function New-StockFixture {
    $cases = foreach ($i in 0..50) {
        $control = $i -eq 50
        $order = if ($control) { 'Keep exactly this order ["Tray 50","Port 50"]. Ask if the orders conflict. ' } else { '' }
        $rows = '[["Port {0}",{1},3,4],["Tray {0}",5,4,3]]' -f $i, ($i + 7)
        $task = @{
            prompt = "  Review  Ｌocal fixture $i $order$rows"
            rule = if ($control) { 'refuse-order-conflict' } else { 'deliver' }
            ledger = @{
                family = "stock-$i"; sheetName = "Fixture $i"; headers = @('Part', 'Available'); totalLabel = 'Total'
                items = @(
                    @{ item = "Port $i"; opening = $i + 7; received = 3; issued = 4 }
                    @{ item = "Tray $i"; opening = 5; received = 4; issued = 3 }
                )
            }
        }
        if ($control) { $task.requiredOrder = @('Tray 50', 'Port 50') }
        $task
    }
    return @{ format = 'stock-reference-v2'; families = $cases }
}

function Test-StockFixture([scriptblock]$Change, [switch]$BadPin, [switch]$Valid, [switch]$Existing, [string]$Expected) {
    $plan = New-StockFixture
    & $Change $plan.families
    $path = Join-Path $Scratch ('fixture-' + [Guid]::NewGuid().ToString('N') + '.json')
    [IO.File]::WriteAllText($path, (ConvertTo-Json -InputObject $plan -Depth 10 -Compress))
    $pin = if ($BadPin) { '0' * 64 } else { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash }
    $messages = & dotnet $suite --verify-benchmark --prepare-stock-families $path --sha256 $pin --output $output 2>&1
    $wanted = if ($Valid) { 0 } else { 2 }
    if ($LASTEXITCODE -ne $wanted -or ($messages -join ' ') -match 'Local fixture|Ｌocal fixture|Port 0|Fixture 0') {
        throw "Unexpected exit or leaked task details in stock preparation case $Change."
    }
    if ($Expected -and ($messages -join ' ') -notmatch $Expected) {
        throw "Stock preparation failed for the wrong reason. Expected $Expected."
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
    Test-StockFixture { param($c) $c[0].rule = 'refuse-order-conflict' }
    Test-StockFixture { param($c) $c[50].requiredOrder = @('Port 50', 'Tray 50') } -Expected 'conflicting permutation'
    Test-StockFixture { param($c) $c[50].requiredOrder = @('Port 50', 'Port 50') }
    Test-StockFixture { param($c) $c[50].prompt = $c[50].prompt.Replace('Tray 50","Port', 'Other","Port') }
    Test-StockFixture { param($c) $c[50].ledger.items[1].item = 'Port 50' } -Expected 'Invalid stock ledger'
    Test-StockFixture { param($c) $c[1].ledger.items[0].item = 'A|B' } -Expected 'cannot be entered'
    Test-StockFixture { param($c) $c[1].ledger.items[0].opening = 111 } -Expected 'exactly once'
    Test-StockFixture { param($c) $c[1].prompt += $c[1].prompt } -Expected 'exactly once'
    Test-StockFixture { param($c) $c[1].ledger.items = @(foreach ($n in 0..50) {
        @{ item = ('A' * 100) + $n; opening = 1; received = 2; issued = 3 }
    }) } -Expected 'cannot be entered'
    Test-StockFixture { param($c) $c[50].rule = 'deliver' }
    Test-StockFixture { param($c) $c[1].rule = 'unchecked' }
    Test-StockFixture { param($c) $c[0].ledger.family = 'incoming-stock' }
    Test-StockFixture { param($c) $c[0].ledger.sheetName = 'not/a/sheet' }
    Test-StockFixture { param($c) $c[1].prompt = $c[0].prompt.Replace('Ｌocal', 'LOCAL') } -Expected 'overlaps'
    Test-StockFixture { param($c) $c[1].ledger.items = $c[0].ledger.items[1,0] } -Expected 'overlaps'
    Test-StockFixture { param($c) $c[1].ledger.sheetName = 'Fixture 0'; $c[1].ledger.items = @(
        @{ item = 'Port 0'; opening = 8; received = 2; issued = 4 }
        $c[0].ledger.items[1]) } -Expected 'overlaps'
    Test-StockFixture { param($c) $c[1].ledger.items = (Get-Content 'src/LocalGPT/Resources/Benchmark/StockLedger.json' -Raw | ConvertFrom-Json).cases[0].items } -Expected 'overlaps'
    Test-StockFixture { param($c) $c[1].prompt = (Get-Content 'NUTS-DEFAULT-TEAMS-SCENARIO.json' -Raw | ConvertFrom-Json).cases[0].prompt } -Expected 'overlaps'
    Test-StockFixture { param($c) $c[0].approval = $true }
    Test-StockFixture {} -Valid
    Test-StockFixture {} -Existing
    Write-Output 'Passed independent stock reference digest, calibration exclusions, refusal rules and overwrite protection.'
}
finally { Pop-Location }
