# Council route defaults must have one persisted owner. This guard is source-only and
# intentionally validates architecture, not provider hardware or model performance.
[CmdletBinding()]
param(
    [string]$RepositoryRoot = (Split-Path -Parent $PSScriptRoot)
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-SourceContract {
    param(
        [string]$RelativePath,
        [string]$RequiredPattern,
        [string]$ForbiddenPattern,
        [string]$Explanation
    )

    $sourcePath = Join-Path $RepositoryRoot $RelativePath
    if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) {
        throw ("{0}(1,1): error LOCALGPT_COUNCIL_POLICY: Missing required policy source. Restore {1} and delegate budgets to the Council configuration service." -f $sourcePath, $RelativePath)
    }
    $source = [System.IO.File]::ReadAllText($sourcePath)
    if (-not [string]::IsNullOrEmpty($RequiredPattern) -and $source -notmatch $RequiredPattern) {
        throw ("{0}(1,1): error LOCALGPT_COUNCIL_POLICY: {1}. Restore the runtime-policy/service delegation; do not replace it with compiled token constants." -f $sourcePath, $Explanation)
    }
    if (-not [string]::IsNullOrEmpty($ForbiddenPattern) -and $source -match $ForbiddenPattern) {
        $line = ($source.Substring(0, $source.IndexOf($Matches[0], [System.StringComparison]::Ordinal)) -split "`n").Count
        throw ("{0}({1},1): error LOCALGPT_COUNCIL_POLICY: {2}. Use persisted Council limits, provider facts or explicit user roads, never an implicit compiled ceiling." -f $sourcePath, $line, $Explanation)
    }
}

Assert-SourceContract 'src/LocalGPT/Components/Shared/ProviderModelBenchmarkCouncilPanel.razor' `
    'Max="@Catalog.MaxContextTokens"' `
    'Label="Maximum context" Min="2048" Max="262144"' `
    'Benchmark Council editor must expose the current persisted provider benchmark context maximum'
Assert-SourceContract 'src/LocalGPT/Components/Shared/ProviderModelPanel.razor' `
    'Max="@Catalog.MaxContextTokens"' `
    'Label="Maximum context" Min="2048" Max="262144"' `
    'Individual provider benchmark editor must follow the runtime model catalog maximum'
Assert-SourceContract 'src/LocalGPT/Components/Shared/ProviderRuntimeManagementPanel.razor' `
    'Max="@Catalog.MaxContextTokens"' `
    '@bind-Value="management.DefaultContextTokens" Min="128" Max="1048576"' `
    'Provider runtime default context editor must follow the persisted catalog'
Assert-SourceContract 'src/LocalGPT/Services/Persistence/DatabaseInitializationService.SeedCore.cs' `
    '262144 may be a deliberate user setting' `
    'row\.ValueString\s*==\s*"262144"' `
    'Startup may not rewrite a user-selected Council token budget merely because it matches an old seed'
foreach ($editor in @('Pages/Chat.razor','Shared/ActivityModelPicker.razor')) {
    Assert-SourceContract "src/LocalGPT/Components/$editor" `
        '<ChatExecutionSettings\b' '(Council answer tokens|Council context tokens)[\s\S]{0,175}Max="262144"' `
        'Chat and the scheduler must use the shared runtime editor'
}
Assert-SourceContract 'src/LocalGPT/Components/Shared/ChatExecutionSettings.razor' `
    'Max="@Catalog.MaxCouncilOutputTokens"[\s\S]*Max="@Catalog.MaxCouncilContextTokens"' `
    '(Council answer tokens|Council context tokens)[\s\S]{0,175}Max="262144"' `
    'Chat token editors must follow the Council persisted limits, not fixed UI ceilings'
Assert-SourceContract 'src/LocalGPT/Components/Pages/Chat.razor' `
    '<ConfigurationWorkbenchPanel SectionKey="council"[^>]*>(?:(?!</ConfigurationWorkbenchPanel>)[\s\S])*?<ProviderModelBenchmarkCouncilPanel Models="SelectedCouncilProviderModels"' `
    '' `
    'Council benchmarks must use the model selection in Chat Configuration'
Assert-SourceContract 'src/LocalGPT/Components/Shared/BoundedNumberEditor.razor' `
    'var offset = \(long\)normalized - Min;' '' `
    'Large runtime-policy maxima must not overflow step arithmetic in the number editor'
Assert-SourceContract 'src/LocalGPT/Components/Pages/Chat.CouncilRunControlsAndBenchmarks.razor.cs' `
    'ResolveCouncilOutputTokens\(\), ResolveCouncilContextTokens\(\)' '' `
    'Chat model selection must create automatic roads using the operator''s run budgets'
Assert-SourceContract 'src/LocalGPT/Components/Pages/Chat.PresetsAndCouncilConfiguration.razor.cs' `
    'CouncilHardwareRoads\.TryRefreshAutomaticRoadBudget' '' `
    'Changing run ceilings must update only unmodified generated automatic roads'
Assert-SourceContract 'src/LocalGPT/Services/Council/Scheduling/CouncilHardwareRoadConfigurationService.cs' `
    'route\.MaxContextTokens == previous\.MaxContextTokens' '' `
    'Custom road token ranges must survive an automatic budget refresh'
Assert-SourceContract 'src/LocalGPT/Services/MultiModelCouncilService.ParticipantSelection.cs' `
    'hardwareRoadConfiguration\.CreateDefaultRoute\(' `
    '(?m)^\s*(Min|Max)(Context|Output)Tokens\s*=\s*\d+' `
    'New provider-qualified participants must inherit the run budgets from the configuration service'
Assert-SourceContract 'src/LocalGPT/Services/Council/Scheduling/CouncilHardwareRoadPlanner.cs' `
    'configuration\.CreateDefaultRoute\(' `
    '(?m)^\s*(Min|Max)(Context|Output)Tokens\s*=\s*\d+' `
    'Missing participant roads must be generated by the Council configuration owner'
Assert-SourceContract 'src/LocalGPT/Services/Council/Scheduling/CouncilHardwareRoadConfigurationService.cs' `
    'CreateDefaultRoute\(' `
    'Max(Context|Output)Tokens\s*=\s*(32768|4096)' `
    'Council hardware configuration must use persisted min/max defaults and limits'
Assert-SourceContract 'src/LocalGPT/Services/Council/Scheduling/CouncilHardwareRoadConfigurationService.cs' `
    'runtimePolicy\.GetInt\("MaxCouncilContextTokens"\)' `
    'MaxContextTokens\s*>\s*1048576|MaxOutputTokens\s*>\s*262144' `
    'Normalizing user routes must not apply a second source-coded ceiling'
Assert-SourceContract 'src/LocalGPT/Services/MultiModelCouncilService.RunOrchestration.cs' `
    'request\.MaxOutputTokens, maxContextTokens\)' '' `
    'Participant qualification must receive the effective run budget'
Assert-SourceContract 'src/LocalGPT/Components/Shared/CouncilHardwareRoadEditor.razor' `
    'RoadConfiguration\.MaximumRoadContextTokens' `
    'MaxValue="(262144|1048576)"' `
    'Editable road limits must use the persisted maximums used by the normalizer'
Assert-SourceContract 'src/LocalGPT/Services/Persistence/DatabaseInitializationService.SeedPresets.cs' `
    'CreateDefaultCouncilModelPresets\(bounded: true\)' '' `
    'Old bounded templates may be recognized for migration but new seeds must keep their authored roads'
Assert-SourceContract 'src/LocalGPT/Services/OneWire/OneWireExecutionServices.cs' `
    'councilPolicy\.GetInt\("DefaultCouncilContextTokens"\)' '' `
    'OneWire Council callers may not supply an unrelated fixed context ceiling'
Assert-SourceContract 'src/LocalGPT/Services/OllamaThinkingChatClient.Conversation.cs' `
    'OllamaThinkingChatClientDefaultOutputTokens' `
    'options\?\.MaxOutputTokens\s*\?\?\s*2048' `
    'Native Ollama fallback output must use the database policy'

# Provider estimates guide diagnostics and safe compaction, but they are not
# Ollama rejections. Keep both the request builder and transport honest.
Assert-SourceContract 'src/LocalGPT/Services/CouncilRuntimeService.OllamaRequestBudget.cs' `
    'return new OllamaRequestBudget\(numPredict, configuredContext' `
    'configuredContextTokens\s*=\s*Math\.Min\(|current\s*=\s*Math\.Min\(current,\s*modelLimit' `
    'Base budget calculations preserve operator-selected num_ctx and output; model_info context is advisory'
Assert-SourceContract 'src/LocalGPT/Services/CouncilRuntimeService.OllamaRequestBudget.cs' `
    '(?s)FitOllamaRequestOutput\(.*?budget\.NumCtx\.GetValueOrDefault\(\) - budget\.EstimatedPromptTokens - margin.*?policy\.MinimumFittedOutputTokens.*?Math\.Clamp\(availableOutput, minimumVisible, budget\.NumPredict\).*?fittedOutput - visible.*?NumPredict = visible \+ thinking' '' `
    'Output fitting must honor the configured visible floor within the requested answer budget before assigning thinking tokens'
Assert-SourceContract 'src/LocalGPT/Services/OllamaThinkingChatClient.Conversation.cs' `
    '(?s)fitContextToRequest && budget\.PromptExceedsMaximum.*?FitOllamaRequestOutput.*?ContextCeiling = budget\.NumCtx' '' `
    'Inference may fit output inside its existing context ceiling while exact benchmark profiles retain their requested allocation'
Assert-SourceContract 'src/LocalGPT/Services/MultiModelCouncilService.RunOrchestration.cs' `
    '(?s)InspectSelectedModelCapabilitiesAsync.*?!model\.CanParticipateInChat.*?ApplyApprovedOneRunModelExclusionsAsync\(chatParticipants' '' `
    'Provider-confirmed specialists must be excluded before scheduling Council turns'
Assert-SourceContract 'src/LocalGPT/Services/MultiModelCouncilService.WorkflowPrompting.cs' `
    '(?s)IReadOnlyList<MultiModelCouncilStep> BuildConfiguredWorkflowTranscript.*?GetCouncilPromptEvidenceBudget\(contextTokens\).*?BuildCouncilPromptTranscript\(transcript, evidenceBudget, logger\).*?Replace\("\{\{UserPrompt\}\}", request\.Prompt' '' `
    'Configured workflows must retain the original task and bound the typed evidence visible to each route'
Assert-SourceContract 'src/LocalGPT/Services/CouncilTextService.CouncilTranscriptText.cs' `
    '(?s)BuildCouncilPromptTranscript.*?DistinctBy\(step => step\.ModelName.*?step\.Phase\} - \{step\.ModelName.*?OrderBy\(excerpt => excerpt\.Order\)' '' `
    'Bounded Council evidence must retain speaker attribution and chronological presentation'
Assert-SourceContract 'src/LocalGPT/Services/OllamaThinkingChatClient.Conversation.cs' `
    'Ollama owns the actual fit decision' `
    'OllamaContextBudgetExceeded;|return \(null, diagnostic\)' `
    'A character/byte estimate may not reject an Ollama request before it reaches the provider'
Assert-SourceContract 'src/LocalGPT/Services/OllamaThinkingChatClient.Transport.cs' `
    'await http\.SendAsync\(httpRequest, completionOption, cancellationToken\)' `
    'OllamaContextBudgetExceeded;|return \(null, diagnostic\)' `
    'Transport preparation must send approximate-overflow requests and preserve actual provider error responses'
Assert-SourceContract 'src/LocalGPT/Services/OllamaThinkingChatClient.Transport.cs' `
    'IsTerminalOllamaChatRejectionAsync\(response, cancellationToken\)' '' `
    'A genuine provider context rejection must not trigger repeated thinking/tool compatibility probes'
Assert-SourceContract 'src/LocalGPT/Services/MultiModelCouncilService.ParticipantExecution.cs' `
    'retryFailedMember\s*=[^\r\n]*!contextOverflow\s*&&\s*!chatUnsupported' '' `
    'Definitive Ollama context and chat capability errors must bypass safe-limit retries'
Assert-SourceContract 'src/LocalGPT/Services/MultiModelCouncilService.RoundRecovery.cs' `
    '(?s)rejectedRoutes\s*=.*?step\.IsChatUnsupported.*?step\.IsContextBudgetFailure.*?new HashSet<string>\(rejectedRoutes,.*?if \(rejectedRoutes\.Contains\(recoveryModel\)\)' '' `
    'Round recovery must exclude chat-incompatible routes and same-round context rejections from substitution'
Assert-SourceContract 'src/LocalGPT/Services/OllamaThinkingChatClient.Transport.cs' `
    'fitContextToRequest\s*&&\s*councilRuntime\.OllamaThinkingChatClientUseEstimatedContextFitting\(logger\)' '' `
    'A heuristic context estimate must only reduce context when an explicit database policy opts in'
Assert-SourceContract 'src/LocalGPT/BusinessObjects/OllamaRequestBudgetPolicy.cs' `
    'public bool UseEstimatedContextFitting \{ get; set; \} = false;' '' `
    'Existing saved policy rows must default to full configured context on deserialization'
Assert-SourceContract 'src/LocalGPT/Services/Persistence/LocalGptRuntimePolicySeedDataService.GoalDeliveryAndSteward.cs' `
    '"useEstimatedContextFitting": false' '' `
    'Fresh installations must seed opt-out of heuristic context shrinking'

Assert-SourceContract 'src/LocalGPT/Services/MultiModelCouncilService.RecoveryAndPersistence.cs' `
    '(?s)originalMessages\.ToList\(\).*?phase, string\.Empty, partialSection.*?PreferVisibleAnswerOption.*?trimmed\.Length < 80 \|\| MultiModelCouncilServiceIsThinkingOnlyCouncilContent' `
    'MultiModelCouncilServiceBuildRecoveryTaskExcerpt\(' `
    'Final recovery must retain the original task once and exclude provider status from substantive output'
Assert-SourceContract 'src/LocalGPT/Services/OllamaThinkingChatClient.Conversation.cs' `
    '(?s)Capabilities\.Contains\("thinking".*?TryGetValue\(PreferVisibleAnswerOption.*?think = false;' '' `
    'Final-answer recovery may request disabled thinking from a route that advertises it'

Assert-SourceContract 'src/LocalGPT/Services/MultiModelCouncilService.RunOrchestration.cs' `
    '(?s)BuildMemberReadinessPrompt\(.*?modelRoutes\.GetValueOrDefault\(modelName\)\?\.EffectiveMaxContextTokens \?\? maxContextTokens' '' `
    'Readiness must use the context of the exact selected route'
Assert-SourceContract 'src/LocalGPT/Services/Council/CouncilPreflightService.cs' `
    '(?s)contextTokens is > 0 and <= 8192.*?Take\(6\).*?permitted discovery.*?else.*?report\.CapabilityTeachings\.Select.*?lines\.Add\(instructions\).*?member\.MissingCapabilities.*?report\.MissingRequirements' '' `
    'Compact readiness must preserve instructions and gaps without sending the full passive capability directory'

Write-Host 'Council runtime road policy source contracts: PASS'
