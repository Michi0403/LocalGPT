using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Builds a draft-only, text-only Council assignment for a local llama.cpp-compatible host.</summary>
public sealed class LocalAdvisorPreset(ILogger<LocalAdvisorPreset> diagnosticLogger)
{
    public bool Eligible(MultiModelCouncilModelCandidate? model)
    {
        try
        {
            return model is { IsInstalled: true, IsLocal: true, ProviderKind: ProviderModelKinds.OpenAICompatible }
        && !string.IsNullOrWhiteSpace(model.ModelName) && !string.IsNullOrWhiteSpace(model.Endpoint);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalAdvisorPreset.Eligible failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public bool TryAdd(OrganicCouncilTeamDefinition team, MultiModelCouncilModelCandidate? model)
    {
        try
        {
            // Adding a step to a built-in pipeline would implicitly switch the entire team to custom execution.
            if (!Eligible(model) || team.WorkflowSteps.Any(s => s.IsEnabled && s.UseBuiltInBehavior)) return false;
            var binding = model!.SelectionKey;
            var number = 1;
            string role;
            do { role = $"Setup adviser {number++}"; }
            while (team.Roles.Any(r => string.Equals(r.Role, role, StringComparison.OrdinalIgnoreCase)) ||
                   team.WorkflowSteps.Any(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase)));

            var step = new CouncilWorkflowStepDefinition
            {
                Key = $"setup-adviser-{Guid.NewGuid():N}", Role = role, DisplayName = role,
                Phase = "Discussion", ExecutionMode = "AssignedModelSingle", AssignedModelName = binding,
                PromptTemplate = "Give one brief installation or configuration suggestion for the request below. " +
                    "State what is unknown. Do not claim to run commands or authorize actions.\n\n{{UserPrompt}}",
                IncludePriorTranscript = false, ProducesFinalAnswer = false, CanUseOrganicFunctions = false,
                AutomaticFunctionPolicyMode = CouncilAutomaticFunctionPolicyMode.Disabled,
                ToolResultContinuationMode = CouncilToolResultContinuationMode.Disabled,
                ToolResultContinuationRounds = 0, RoleComplianceRetryCount = 0,
                MemberFailureRecoveryMode = CouncilMemberFailureRecoveryMode.Disabled, MemberFailureRecoveryAttempts = 0
            };
            team.Roles.Add(new OrganicCouncilRoleDefinition
            {
                Role = role, Expertise = "Local setup", Responsibility = "Offer one suggestion for review",
                AiSelectionMode = CouncilRoleAiSelectionMode.AssignedModels, AssignedModelKeys = [binding],
                McpServers = new() { Mode = McpAccessMode.None }
            });
            var final = team.WorkflowSteps.FindIndex(s => s.ProducesFinalAnswer);
            team.WorkflowSteps.Insert(final < 0 ? team.WorkflowSteps.Count : final, step);
            for (var index = 0; index < team.WorkflowSteps.Count; index++)
                team.WorkflowSteps[index].SortOrder = (index + 1) * 10;
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalAdvisorPreset.TryAdd failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
