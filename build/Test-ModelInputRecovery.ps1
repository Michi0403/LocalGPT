# Exercise the compiled application boundaries without resolving database services or authorizing a tool.
[CmdletBinding()]
param([string]$Assembly = (Join-Path $PSScriptRoot '../src/LocalGPT/bin/Debug/net10.0/LocalGPT.dll'))
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$runtime = dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft.AspNetCore.App 10[.]' } | Select-Object -Last 1
if ($runtime -notmatch '^Microsoft.AspNetCore.App ([^ ]+) \[(.*)\]$') { throw 'ASP.NET 10 runtime unavailable' }
$logs = [Reflection.Assembly]::LoadFrom((Join-Path (Join-Path $Matches[2] $Matches[1]) 'Microsoft.Extensions.Logging.Abstractions.dll'))
$lib = [Reflection.Assembly]::LoadFrom((Resolve-Path $Assembly))
$nurse = [Activator]::CreateInstance($lib.GetType('LocalGPT.Services.ModelInputNurse', $true),
    @([Microsoft.Extensions.Logging.Abstractions.NullLogger]::Instance))
$propose = $nurse.GetType().GetMethod('Propose', [Reflection.BindingFlags]'Instance,NonPublic')
$orders = $nurse.GetType().GetMethod('WorkOrders', [Reflection.BindingFlags]'Instance,NonPublic')
$schema = '{"type":"object","properties":{"take":{"type":"integer"},"dim":{"type":"boolean"},"id":{"type":"integer"},"approved":{"type":"boolean"},"path":{"type":"string"}}}'
function Read-ModelProposal([string]$body) {
    $payload = [Text.Json.JsonDocument]::Parse($body,[Text.Json.JsonDocumentOptions]::new())
    try { return $propose.Invoke($nurse, @($schema, $payload.RootElement)) }
    finally { $payload.Dispose() }
}
$fixed = Read-ModelProposal '{"take":"2","dim":"false","path":"003"}'
if ($fixed.Item1.GetProperty('take').GetInt32() -ne 2 -or $fixed.Item1.GetProperty('dim').GetBoolean() -or
    $fixed.Item1.GetProperty('path').GetString() -cne '003' -or ($fixed.Item2 -join ',') -cne 'QuotedBoolean,QuotedInteger') {
    throw 'The correction changed meaning or lost evidence.'
}
foreach ($body in '{"take":2}', '{"take":"02"}', '{"take":"-2"}', '{"take":"2.0"}', '{"take":"1e3"}',
    '{"take":" 2"}', '{"take":"9999999999999"}', '{"id":"1"}', '{"approved":"true"}', '{"dim":"yes"}',
    '{"take":"1","take":"2"}', '{"take":"1","Take":"2"}', '{"take":"1","unknown":1}', '{"take":[1]}', '[]') {
    if ($null -ne (Read-ModelProposal $body)) { throw 'An ambiguous or privileged argument was converted.' }
}
$dictionary = [Collections.Generic.Dictionary[string,Text.Json.JsonElement]]
foreach ($example in '{"a.cs":"Fix type"}','{"repairs":{"a.cs":"Fix type"}}','{"CompletedFiles":{"a.cs":"digest"}}',
    '{"BuildEvidence":"Build failed"}','{"a.cs":null}','{"a.cs":" "}','{"a.cs":"x","A.cs":"y"}','{}',
    ('{"a.cs":"' + ('f' * 64) + '"}')) {
    $argsForCall = [object[]]@([Text.Json.JsonSerializer]::Deserialize($example, $dictionary, [Text.Json.JsonSerializerOptions]::Default), $false)
    $accepted = $example.Contains('Fix type')
    try {
        $map = $orders.Invoke($nurse, $argsForCall)
        if (!$accepted -or $map.Count -ne 1 -or $map['a.cs'] -cne 'Fix type' -or $argsForCall[1] -ne $example.Contains('repairs')) {
            throw 'Unexpected work order or envelope handling.'
        }
    } catch {
        if ($accepted -or $_.Exception.GetBaseException().GetType().Name -ne 'ModelInputException') { throw }
    }
}
Write-Output 'Verified paging, presentation, protected fields, duplicate names, work orders and manifest rejection.'

# Exercise the compiled policy without opening a profile or requesting a work order.
$policy = [Activator]::CreateInstance($lib.GetType('LocalGPT.Services.OneWire.AcornWorkbookPolicy', $true),
    @([Microsoft.Extensions.Logging.Abstractions.NullLogger]::Instance))
$prepare = $policy.GetType().GetMethod('TryPrepareChatWorkbook', [Reflection.BindingFlags]'Instance,NonPublic')
$answer = [Activator]::CreateInstance($lib.GetType('LocalGPT.BusinessObjects.MultiModelCouncilResult', $true))
$answer.FinalAnswer = 'The user wants an Excel file. Here is how to build it.'
$inputs = [object[]]@("Create a supply workbook with columns Item and Count. Enter Clips 2, Pens 7 and Pins 4. Add a total. Deliver the result as a .xlsx file.", $answer, $null)
if (-not $prepare.Invoke($policy, $inputs)) { throw 'Explicit workbook data was lost in the Council commentary.' }
$rows = $inputs[2].GetProperty('rows')
if ($rows.GetArrayLength() -ne 5 -or $rows[2][1].GetInt32() -ne 7 -or $rows[4][1].GetProperty('sum').GetString() -ne 'B2:B4') {
    throw 'The verified worksheet lost numeric types or used the wrong sum range.'
}
$inputs[0] = 'Make a workbook from my report.'
if ($prepare.Invoke($policy, $inputs)) { throw 'Unstructured Council prose was treated as workbook cells.' }
$answer.FinalAnswer = '{"sheetName":"Inventory","rows":[["X","Y"],["A",3],["Total",{"sum":"B1:B2"}]]}'
if ($prepare.Invoke($policy, $inputs)) { throw 'A formula including the header was accepted.' }
$answer.FinalAnswer = '{"sheetName":"Inventory","rows":[["X","Y"],["A",3],["Total",{"sum":"B2:B2"}]]}'
if (-not $prepare.Invoke($policy, $inputs)) { throw 'The valid structured model proposal was rejected.' }
$answer.FailureCode = 'Failure'
if ($prepare.Invoke($policy, $inputs)) { throw 'A failed Council offered a workbook.' }
Write-Output 'Chat workbook review preserves numeric cells and totals and rejects prose, failed runs and invalid SUM ranges.'
