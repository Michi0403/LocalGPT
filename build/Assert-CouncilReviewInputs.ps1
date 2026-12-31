[CmdletBinding()]
param([ValidateSet("Debug", "Release")][string]$Configuration = "Debug")

# Exercise the compiled business objects only. No host, file writes, database or provider.
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$assemblyPath = Join-Path $root "src/LocalGPT/bin/$Configuration/net10.0/LocalGPT.dll"
$runtimeRoots = @(& dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft[.]AspNetCore[.]App 10[.]0[.]\d+ ' } |
    ForEach-Object { ($_ -split '\[', 2)[1].TrimEnd(']') } | Sort-Object -Unique)
if ($runtimeRoots.Count -ne 1) { throw "Expected one ASP.NET Core 10 runtime folder. Found $($runtimeRoots.Count)." }
$framework = @(Get-ChildItem -LiteralPath $runtimeRoots[0] -Directory | Where-Object Name -Match '^10[.]0[.]\d+$' |
    Sort-Object { [version]$_.Name } -Descending)
if (!$framework.Count) { throw 'ASP.NET Core 10 is required for the compiled Council checks.' }
$null = [Reflection.Assembly]::LoadFrom((Join-Path $framework[0].FullName 'Microsoft.Extensions.Logging.Abstractions.dll'))
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $assemblyPath).Path)
$internal = [Reflection.BindingFlags]'NonPublic,Instance'

$question = [LocalGPT.BusinessObjects.HumanCollaborationRequest]::new()
$parameters = [LocalGPT.BusinessObjects.HumanCollaborationRequestParameters]::new()
$encode = $parameters.GetType().GetMethod('EncodeLabel', $internal)
$decode = $question.GetType().GetMethod('ReadChecklist', $internal)
$choices = [string[]]@('English', 'German')
foreach ($test in @(
    @('text', 'Hallo', ('x' * 501)), @('memo', "one`ntwo", ''),
    @('date', '2024-02-29', '2023-02-29'), @('yesno', 'No', 'maybe'),
    @('number', '-1.25', 'NaN'), @('choice', 'German', 'unknown')
)) {
    $parameters.InputType = $test[0]
    $parameters.ResponsePrompt = 'Requested value'
    $question.ResponsePrompt = $encode.Invoke($parameters, [object[]]@(,$choices))
    $question.OperationKey = 'human.collaboration.request'
    $field = $decode.Invoke($question, $null)
    if ($field.Kind -ne $test[0] -or $field.Caption -ne $parameters.ResponsePrompt -or
        $field.Error($test[1], $choices) -or !$field.Error($test[2], $choices)) {
        throw "Checklist validation failed for $($test[0])."
    }
    $question.OperationKey = 'other'
    if ($decode.Invoke($question, $null)) { throw 'Checklist escaped the question boundary.' }
}
$parameters.InputType = 'unknown'
try {
    $null = $encode.Invoke($parameters, [object[]]@(,$choices))
    throw 'Unexpected question type accepted.'
} catch [System.Management.Automation.MethodInvocationException] {
    if ($_.Exception.GetBaseException() -isnot [System.Text.Json.JsonException]) { throw }
}

$status = [LocalGPT.BusinessObjects.FirstRunOnboardingStatus]::new()
if ($null -ne $status.ObservedModelCount) { throw 'An unobserved model inventory must stay unknown.' }
$status.LocalAiReachable = $true
if ($status.ObservedModelCount -ne 0) { throw 'A measured empty inventory must report zero.' }
$status.InstalledModels.Add('sample')
if ($status.ObservedModelCount -ne 1) { throw 'Measured count incorrect.' }

$stepType = $assembly.GetType("LocalGPT.BusinessObjects.CouncilWorkflowStepDefinition", $true)
$settings = [System.Text.Json.JsonSerializerOptions]::Web
$step = [System.Text.Json.JsonSerializer]::Deserialize('{}', $stepType, $settings)
if (!$step.CuratorCanReadIndependently) { throw 'Existing curator settings changed.' }
$step.CuratorCanReadIndependently = $false
$roundTrip = [System.Text.Json.JsonSerializer]::Serialize($step, $stepType, $settings)
if ([System.Text.Json.JsonSerializer]::Deserialize($roundTrip, $stepType, $settings).CuratorCanReadIndependently) {
    throw 'Investigator-only setting did not survive a round trip.'
}

$run = [Guid]::NewGuid()
$entry = [LocalGPT.BusinessObjects.DxAiFunctionInvocationAuditEntry]::new()
$matchesRun = $entry.GetType().GetMethod('IsReadFor', $internal)
$entry.OperationId = [Guid]::NewGuid()
$entry.FunctionName = 'localgpt.onboarding.status'
$entry.CouncilRunId = $run
$entry.ChatRunId = [Guid]::NewGuid()
$entry.Succeeded = $true
foreach ($readOnly in @($null, $false, $true)) {
    foreach ($dispatched in @($null, $false, $true)) {
        $entry.DescriptorReadOnly = $readOnly
        $entry.HandlerDispatched = $dispatched
        if ($matchesRun.Invoke($entry, @($run)) -ne ($readOnly -and $dispatched)) { throw 'Invalid read attribution.' }
    }
}
if ($matchesRun.Invoke($entry, @($entry.ChatRunId))) { throw 'Chat identity must never replace run identity.' }
$entry.OperationId = [Guid]::Empty
if ($matchesRun.Invoke($entry, @($run))) { throw 'Missing invocation identity accepted.' }
$reviewLogger = [Microsoft.Extensions.Logging.Abstractions.NullLogger[LocalGPT.Services.CouncilReadReviewService]]::Instance
$review = [LocalGPT.Services.CouncilReadReviewService]::new($reviewLogger)
$begin = $review.GetType().GetMethod('Begin', $internal)
$observe = $review.GetType().GetMethod('ObserveSetup', $internal)
$lookup = $review.GetType().GetMethod('ForReviewer', $internal)
$receipt = [LocalGPT.BusinessObjects.GoalExecutionEvidence]::new()
$receipt.CouncilRunId = $run
$receipt.Source = 'localgpt.onboarding.status'
$receipt.Kind = 'DispatchedRead'
$receipt.Succeeded = $true
$id = [Guid]::NewGuid()
$receipt.ReadOperationId = $id
$scope = $begin.Invoke($review, @($run))
try {
    $observe.Invoke($review, @($run, $id, $false, $status))
    $facts = $lookup.Invoke($review, @($true, $run, $receipt))
    if ($facts.DocumentationRoute -ne $status.DocumentationRoute -or $null -ne $facts.ObservedModelCount) {
        throw 'Skipped discovery was projected incorrectly.'
    }
    if ($lookup.Invoke($review, @($false, $run, $receipt)) -or $lookup.Invoke($review, @($true, [Guid]::NewGuid(), $receipt))) {
        throw 'Observation escaped the local execution.'
    }
    $receipt.ReadOperationId = [Guid]::NewGuid()
    if ($lookup.Invoke($review, @($true, $run, $receipt))) { throw 'Observation escaped the operation.' }
    $receipt.ReadOperationId = $id
    $receipt.Succeeded = $false
    if ($lookup.Invoke($review, @($true, $run, $receipt))) { throw 'Failed read exposed facts.' }
    $receipt.Succeeded = $true
} finally {
    $scope.Dispose()
}
if ($lookup.Invoke($review, @($true, $run, $receipt))) { throw 'Finished scope retained observations.' }

$type = $assembly.GetType("LocalGPT.BusinessObjects.CouncilLiveParticipantActivityState", $true)
$lane = [Activator]::CreateInstance($type, [object[]]@("activity","model","phase","role","route"))
if ($lane.Progress().State -ne "Queued") { throw "Queued work must stay closed." }
$lane.AdmittedAtUtc = [DateTime]::UtcNow
if ($lane.Progress().State -ne "Running") { throw "Admission must expand the task." }
$lane.FinalContent = "partial"
$lane.CompletedAtUtc = [DateTime]::UtcNow
$lane.IsRunning = $false
if ($lane.Progress().State -ne "Unverified") { throw "Final text alone cannot mark work as successful." }
foreach ($state in 'Cancelled', 'Skipped', 'Failed', 'Succeeded') {
    $lane.Outcome = $state
    $snapshot = $lane.Progress()
    if ($snapshot.State -ne $state -or $snapshot.CompletedAtUtc -ne $lane.CompletedAtUtc) {
        throw "Task outcome or timing lost for $state."
    }
}
$states = [LocalGPT.BusinessObjects.CouncilTaskState[]]@('Running','Running','Queued','Succeeded','Failed','Skipped','Cancelled','Unverified')
$totals = [LocalGPT.BusinessObjects.CouncilTaskTotals]::new($states)
if ($totals.Total -ne 8 -or $totals.Finished -ne 5 -or $totals.Succeeded -ne 1 -or $totals.Running -ne 2 -or
    $totals.Queued -ne 1 -or $totals.Skipped -ne 1 -or $totals.Cancelled -ne 1 -or $totals.Failed -ne 1 -or $totals.Unverified -ne 1) {
    throw 'Task totals conflated success with a closed lane.'
}
Write-Host 'PASS task transitions and totals, checklist fields, inventory semantics and Council read attribution.'
