$ErrorActionPreference='Stop'
$runtime=(dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft.AspNetCore.App 10[.]' } | Select-Object -Last 1)
if($runtime -notmatch '^Microsoft.AspNetCore.App ([^ ]+) \[(.*)\]$'){throw 'ASP.NET 10 runtime unavailable'}
$folder=Join-Path $Matches[2] $Matches[1]
$logs=[Reflection.Assembly]::LoadFrom((Join-Path $folder 'Microsoft.Extensions.Logging.Abstractions.dll'))
$lib=[Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $PSScriptRoot '../src/LocalGPT/bin/Debug/net10.0/LocalGPT.dll')))
$service=$lib.GetType('LocalGPT.Services.OrganicCouncilBlueprintSeedDataService',$true)
$logger=$logs.GetType('Microsoft.Extensions.Logging.Abstractions.NullLogger`1',$true).MakeGenericType($service).GetField('Instance').GetValue($null)
$templates=[activator]::CreateInstance($service,@($logger)).CreateDefaultTeams()
Write-Output "Compiled templates: $($templates.Count)"
$arts=@($templates|Where-Object Key -eq 'art-school')
if($arts.Count -ne 1){throw 'Expected one Art School'}
$team=$arts[0]
$workflow=@($team.WorkflowSteps|Sort-Object SortOrder)
if($team.Roles.Count -ne 4 -or ($workflow.Key -join ',') -ne 'art-sketch,art-critique,art-edit,art-produce,art-edition'){throw 'Unexpected team structure'}
foreach($step in $workflow) {
 if($team.Roles.Role -notcontains $step.Role -or !$step.IsEnabled -or $step.MaximumLoopIterations -ne 1 -or $step.RepeatCount -ne 1){throw "Unbound or looping step $($step.Key)"}
 if($step.Key -ne 'art-sketch' -and (!$step.IncludePriorTranscript -or $step.TranscriptVisibility -ne 'FullCouncil' -or !$step.PromptTemplate.Contains('{{Transcript}}'))){throw 'Lost shared work'}
 if($step.ProducesFinalAnswer -ne ($step.Key -eq 'art-edition')){throw 'Wrong closing step'}
 if($step.Key -eq 'art-produce'){
  if(!$step.CanUseOrganicFunctions -or !$step.WaitForDeferredApprovalsBeforeNextStep -or $step.AutomaticFunctionPolicyMode -ne 'ExactAllowList'){throw 'Invalid production policy'}
  if(($step.AllowedAutomaticFunctions -join ',') -ne 'dxai.tools.discover,localai.models.installed,organic.plugin.work.read'){throw 'Unexpected automatic functions'}
 }elseif($step.CanUseOrganicFunctions -or $step.AutomaticFunctionPolicyMode -ne 'Disabled'){throw 'Unexpected tools'}
}
foreach($fn in 'localai.image.generate','localai.video.generate','localai.audio.generate','publisher.document.create','localai.gallery.create'){
 if($team.PreferredCapabilities -notcontains $fn -or !$workflow[3].PromptTemplate.Contains($fn)){throw "Missing $fn"}
}
Write-Output 'Art School: 4 roles, shared handoffs, one producer, exact read controls and one final answer passed.'
