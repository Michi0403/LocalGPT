using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

public sealed partial class MultiModelCouncilService
{
    internal const string InitialSetupChoiceOperation = "initial.setup.intake.choice";

    /// <summary>Persists the setup starter's open-ended question before the workflow reaches its human gate.</summary>
    private async Task QueueInitialSetupChoiceAsync(
        Guid runId,
        MultiModelCouncilRequest request,
        OrganicCouncilTeamDefinition team,
        CouncilWorkflowStepDefinition definition,
        int round,
        CancellationToken cancellationToken)
    {
        try
        {
            var goal = string.IsNullOrWhiteSpace(request.GoalText) ? request.Prompt : request.GoalText;
            var starter = catalog.GetSuggestion().FirstOrDefault(suggestion => suggestion.Key == "initial-setup-council-start");
            if (starter is null || !string.Equals(goal.Trim(), starter.PromptMessage, StringComparison.Ordinal))
                return;

            var spec = new HumanApprovalRequestSpec(
                CorrelationId: $"initial-setup:intake:{runId:N}",
                OperationKey: InitialSetupChoiceOperation,
                Title: "What would you like the Setup Council to help with?",
                Description: "Choose a starting point or describe what you need. This answer guides the Council. Installation, execution, and imports have their own approval steps.",
                RiskLevel: "Low",
                Source: nameof(MultiModelCouncilService),
                RequestedBy: team.DisplayName,
                RequestedRole: definition.Role,
                CouncilRunId: runId,
                EarliestCouncilRound: round,
                IsSensitive: false,
                RequestKind: vocabulary.Get().HumanRequestGuidance,
                SuggestedResponsesText: "Check Python and Node.js\nGet ASCII terminal and Hyperlight help\nPlan a WebAssembly setup helper\nImport GitHub sources into Learnbase\nSkip setup changes",
                ResponsePrompt: "You can include your target OS, whether to reuse or install missing tools, and a list of public GitHub URLs with optional branches, tags, or Council roles and topics.",
                AllowFreeText: true,
                QuestionScope: "Council",
                GateMode: "NextPhase",
                RequestedCouncilRound: round,
                RequestedCouncilPhase: "Setup intake");

            var choice = await humanCollaboration.AuthorizeOrEnqueueAsync(spec, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (choice.RequestId is null && !choice.IsAuthorized && !choice.IsDeclined)
                throw new InvalidOperationException(choice.Message);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MultiModelCouncilService.QueueInitialSetupChoiceAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string> IncludeInitialSetupChoiceAsync(
        Guid runId,
        string previousStep,
        CancellationToken cancellationToken)
    {
        try
        {
        var decisions = await humanCollaboration.GetSourcePlanningDecisionsAsync(runId, cancellationToken).ConfigureAwait(false);
        var choice = decisions.LastOrDefault(decision => decision.OperationKey == InitialSetupChoiceOperation);
        if (choice is null)
            return previousStep;

        return $"""
            Confirmed setup request from this run:
            The user already answered the setup question. Address this choice and note. Ask only for a specific missing prerequisite.
            The choice does not grant approval to install, execute or import.
            Selected task: {choice.Answer}
            User note: {choice.Reason}

            Earlier Council work:
            {previousStep}
            """;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MultiModelCouncilService.IncludeInitialSetupChoiceAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
