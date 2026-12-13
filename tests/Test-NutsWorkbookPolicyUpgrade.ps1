# Run against trusted local Release builds. No application profile or service host is opened.
param(
    [Parameter(Mandatory)][string]$PreviousAssembly,
    [Parameter(Mandatory)][string]$CandidateAssembly
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$flags = [Reflection.BindingFlags]'Instance,NonPublic'
$json = [Text.Json.JsonSerializerOptions]::Default
function Read-NutsAssembly([string]$Location, [string]$ExpectedVersion) {
    $context = [Runtime.Loader.AssemblyLoadContext]::new("NUTS-$ExpectedVersion")
    $assembly = $context.LoadFromAssemblyPath((Resolve-Path -LiteralPath $Location).Path)
    if ($assembly.GetName().Name -cne 'LocalGPT' -or $assembly.GetName().Version.ToString() -cne $ExpectedVersion) {
        throw "Expected LocalGPT $ExpectedVersion."
    }
    return $assembly
}

function Get-NutsRevision($Ranker, $Policy) {
    $method = $Ranker.GetType().GetMethod('Hash', $flags).MakeGenericMethod($Policy.GetType())
    return $method.Invoke($Ranker, @($Policy))
}

$before = Read-NutsAssembly $PreviousAssembly '8.5.0.0'
$after = Read-NutsAssembly $CandidateAssembly '8.5.1.0'
$trainer = [Activator]::CreateInstance($before.GetType('LocalGPT.Services.NutsNeuralRanker', $true))
$reader = [Activator]::CreateInstance($after.GetType('LocalGPT.Services.NutsNeuralRanker', $true))
$scope = [Text.Json.JsonSerializer]::Deserialize(
    '{"TeamKey":"Synthetic","Role":"Writer","Evaluator":"acorn.workbook.typed-cells","EvaluatorRevision":"1"}',
    $before.GetType('LocalGPT.BusinessObjects.NutsPolicyScope', $true), $json)
$recipe = [Text.Json.JsonSerializer]::Deserialize(
    '{"HiddenUnits":3,"Epochs":5,"LearningRate":0.1,"Seed":25}',
    $before.GetType('LocalGPT.BusinessObjects.NutsTrainingRecipe', $true), $json)
$examples = foreach ($index in 1..3) {
    $model = if ($index -eq 2) { 'B' } else { 'A' }
    [ordered]@{
        EvidenceId = "fixture-$index"
        RunId = "00000000-0000-0000-0000-00000000000$index"
        Family = "synthetic-$index"
        Validation = $index -eq 3
        Route = @{ RouteKey = $model; ModelRevision = "fixture-$model" }
        PromptSha256 = "$index" * 64
        SourceSha256 = "$($index + 3)" * 64
        Passed = $index -ne 2
        EvidenceKind = 'StructuredResponse'
    }
}
$rows = [Text.Json.JsonSerializer]::Deserialize(($examples | ConvertTo-Json -Depth 4),
    $before.GetType('LocalGPT.BusinessObjects.NutsTrainingExample', $true).MakeArrayType(), $json)
$legacy = $trainer.GetType().GetMethod('Train', $flags).Invoke($trainer,
    @($scope, $rows, $recipe, [Threading.CancellationToken]::None))
$revision = Get-NutsRevision $trainer $legacy
$saved = [Text.Json.JsonSerializer]::Serialize($legacy, $legacy.GetType(), $json)
$restored = [Text.Json.JsonSerializer]::Deserialize($saved, $after.GetType('LocalGPT.BusinessObjects.NutsTrainedPolicy', $true), $json)
if ($saved.Contains('WorkbookMovementsSha256') -or
    $saved -cne [Text.Json.JsonSerializer]::Serialize($restored, $restored.GetType(), $json) -or
    $revision -cne (Get-NutsRevision $reader $restored)) {
    throw 'The previously trained candidate changed during reload.'
}
$restored.Examples[0].WorkbookMovementsSha256 = 'A' * 64
if ($revision -ceq (Get-NutsRevision $reader $restored)) {
    throw 'The new movement digest did not affect the candidate revision.'
}
Write-Output "PASS 8.5.0 training, byte-identical 8.5.1 reload and movement-sensitive revision. Original SHA-256 $revision"
