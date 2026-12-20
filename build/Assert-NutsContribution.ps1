[CmdletBinding()]
param([string[]]$Path, [switch]$SelfTest)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Split-Path $PSScriptRoot -Parent
# Definition fingerprints are produced by NutsBenchmarkAssessment.Freeze, not by hashing formatted JSON.
$catalog = @{
    DefaultTeamsScenario = @('NUTS-DEFAULT-TEAMS-SCENARIO.json', '820810EF24A449F601EEECF7AE86B51B5C2617F2FEEA3CC485BDB87459250CD9')
    StockV1 = @('maintenance/validation/NUTS-ACORN-WORKBOOK-STOCK-V1.json', '5F27CF2BAAE71DD6BFDCE606540D4D7D5BE385B92B928CE81235B54A9FF94643')
    StockV2 = @('maintenance/validation/NUTS-ACORN-WORKBOOK-STOCK-V2.json', 'A560BE6E68603EDF438DE73F0B81B82C19DB843AB102B31B3A97D66BC0AA3EF3')
}

function Assert-ContributionFields([System.Text.Json.JsonElement]$Item, [string[]]$Keys) {
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($field in $Item.EnumerateObject()) {
        if ($Keys -cnotcontains $field.Name -or !$seen.Add($field.Name)) { throw 'Unexpected or duplicate property.' }
    }
    if ($seen.Count -ne $Keys.Count) { throw 'Missing contribution field.' }
}

function Read-NutsContribution([string]$Json) {
    $document = [System.Text.Json.JsonDocument]::Parse($Json, [System.Text.Json.JsonDocumentOptions]@{MaxDepth=5})
    try {
        $data = $document.RootElement
        Assert-ContributionFields $data @('schema','scenario','definition','model','device','memoryGiB','profiles')
        $name = $data.GetProperty('scenario').GetString()
        $model = $data.GetProperty('model').GetString()
        $device = $data.GetProperty('device').GetString()
        $memory = $data.GetProperty('memoryGiB').GetInt32()
        $profiles = $data.GetProperty('profiles')
        if ($data.GetProperty('schema').GetInt32() -ne 1 -or $catalog.Keys -cnotcontains $name -or
            $data.GetProperty('definition').GetString() -cne $catalog[$name][1] -or
            $model -cnotmatch '\A[A-Za-z0-9][A-Za-z0-9.:_/-]{0,95}\z' -or $model -match '\.\.|//' -or
            $device -cnotmatch '\A[A-Za-z0-9][ A-Za-z0-9._+-]{1,63}\z' -or $memory -lt 1 -or $memory -gt 65536 -or
            $profiles.GetArrayLength() -notin (1..128)) { throw 'Unknown definition or invalid public metadata.' }
        $cases = (Get-Content -Raw -LiteralPath (Join-Path $root $catalog[$name][0]) | ConvertFrom-Json).cases
        $settings = [Collections.Generic.HashSet[string]]::new()
        foreach ($profile in $profiles.EnumerateArray()) {
            Assert-ContributionFields $profile @('context','output','thinking','outcomes','retryCalls')
            $context = $profile.GetProperty('context').GetInt32()
            $output = $profile.GetProperty('output').GetInt32()
            $thinking = $profile.GetProperty('thinking').GetString()
            $marks = $profile.GetProperty('outcomes').GetString()
            $retries = $profile.GetProperty('retryCalls').GetInt32()
            if ($context -lt 1 -or $output -lt 1 -or $output -gt $context -or
                $thinking -cnotin @('unrecorded','low','medium','high','on','off') -or
                !$settings.Add("$context/$output/$thinking") -or $marks.Length -ne $cases.Count -or
                $marks -cnotmatch '\A[0-4]+\z' -or $retries -lt ($marks -replace '[^1]','').Length) {
                throw 'Invalid, incomplete or duplicate public profile.'
            }
            for ($i = 0; $i -lt $cases.Count; $i++) {
                [pscustomobject]@{ Scenario=$name; Model=$model; Device=$device; GiB=$memory; Context=$context
                    Output=$output; Thinking=$thinking; Team=$cases[$i].teamKey; Role=$cases[$i].role
                    Task=$cases[$i].name; Outcome=@('First','Retry','Format','Wrong','Ungraded')[[int]::Parse($marks[$i])] }
            }
        }
    }
    finally { $document.Dispose() }
}

if ($SelfTest) {
    $good = '{"schema":1,"scenario":"StockV1","definition":"' + $catalog.StockV1[1] +
        '","device":"Example CPU","memoryGiB":16,"model":"example:1b","profiles":[{"context":2048,"output":128,"thinking":"off","outcomes":"01","retryCalls":1}]}'
    $test = @(Read-NutsContribution $good)
    if ($test.Count -ne 2 -or $test[0].Outcome -ne 'First' -or $test[1].Outcome -ne 'Retry') { throw 'Projection failed.' }
    foreach ($bad in @($good.Replace('"01"', '"0"'), $good.Replace('"01"', '"09"'), $good.Replace('"schema"', '"prompt":"private","schema"'),
        $good.Replace('"schema"', '"schema":1,"schema"'), $good.Replace('StockV1','StockV2'), $good.Replace('Calls":1','Calls":0'))) {
        $rejected = $false
        try { $null = Read-NutsContribution $bad } catch { $rejected = $true }
        if (!$rejected) { throw 'Malformed contribution passed.' }
    }
    Write-Host 'NUTS contribution checks passed.'
}
if (!$Path -and !$SelfTest) { throw 'Supply -Path with a public projection or -SelfTest.' }
foreach ($file in $Path) {
    $item = Get-Item -LiteralPath $file
    if ($item.PSIsContainer -or $item.LinkType -or $item.Length -gt 131072) { throw 'Expected a small regular JSON file.' }
    $bytes = [IO.File]::ReadAllBytes($item.FullName)
    $digest = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)).ToLowerInvariant()
    if ($item.Name -cne "nuts-$digest.json") { throw 'Contribution filename does not match the downloaded bytes.' }
    $rows = @(Read-NutsContribution ([Text.UTF8Encoding]::new($false,$true).GetString($bytes)))
    $rows
}
