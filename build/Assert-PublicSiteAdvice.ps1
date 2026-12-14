Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$site = Join-Path $PSScriptRoot '../src/LocalGPT.Public/wwwroot'
$data = Get-Content -Raw -LiteralPath (Join-Path $site 'council-results.json') | ConvertFrom-Json

# Exercise the actual browser module without a DOM, a network connection or npm packages.
$driver = @'
import {readFileSync} from "node:fs";
const source = readFileSync("peanut.js").toString("base64");
const {advice, suggestedField} = await import("data:text/javascript;base64," + source);
const {models, roles} = JSON.parse(readFileSync("council-results.json", "utf8"));
const fields = roles.map((role, index) => ({...role, index}));
const row = {model:"example", platform:"Mac", scores:[null,[10,10,9,0],[10,0,0,2],[10,4,4,0]]};
const columns = row.scores.map((_, index) => ({index, planned:10}));
console.log(JSON.stringify({
    tips: fields.map(field => models.map(model => advice(models, model, field))),
    samples: columns.map(column => advice([row], row, column)),
    weakest: suggestedField(row, columns).index,
    filtered: suggestedField(row, columns.slice(0,3)).index
}));
'@
Push-Location -LiteralPath $site
try {
    $result = $driver | & node --input-type=module -
    if ($LASTEXITCODE -ne 0) { throw 'Could not evaluate the public Council advice module.' }
    $report = $result | ConvertFrom-Json
}
finally { Pop-Location }

if ($report.weakest -ne 3 -or $report.filtered -ne 1 -or
    $report.samples[0] -notmatch 'remaining tests' -or $report.samples[1] -notmatch 'retry' -or
    $report.samples[2] -notmatch 'ungraded' -or $report.samples[3] -notmatch '4 of 10 passed' -or
    @($report.samples | Where-Object { $_ -notmatch 'No other model' }).Count) {
    throw 'Advice must respect filtered roles, distinguish missing data and handle an empty comparison set.'
}
for ($column = 0; $column -lt $data.roles.Count; $column++) {
    $planned = $data.roles[$column].planned
    $green = @($data.models | Where-Object { $_.scores[$column] -and $_.scores[$column][2] -eq $planned })
    for ($i = 0; $i -lt $data.models.Count; $i++) {
        $row = $data.models[$i]
        $tip = $report.tips[$column][$i]
        $options = @($green | Where-Object { $_.model -ne $row.model })
        if ($green -contains $row -or !$options.Count) {
            if ($tip -match 'It passed') { throw "Unfounded alternative at row $i, column $column." }
            continue
        }
        $local = @($options | Where-Object { $_.platform -eq $row.platform })
        if ($local.Count) { $options = $local }
        $matched = $false
        foreach ($other in $options) {
            if ($tip.Contains("Try $($other.model) on $($other.platform). It passed $planned/$planned first try.")) {
                $matched = $true
                break
            }
        }
        if (!$matched) { throw "Unverified Council model or platform at row $i, column $column." }
    }
}
Write-Host "Verified Council recommendations for $($data.models.Count) configurations and $($data.roles.Count) roles."
