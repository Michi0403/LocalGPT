using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Exposes the shared maintenance coordinator to the initiating Council.</summary>
/// <param name="meetings">Orchestrates locally authorized assignments.</param>
/// <param name="context">Supplies project scope and the human decision.</param>
/// <param name="vocabulary">Resolves local authority types.</param>
/// <param name="json">Binds typed parameters and returns bounded evidence.</param>
/// <param name="logger">Reports failures without meeting payloads.</param>
public sealed class OneWireMaintenanceMeetingFunction(MaintenanceMeetingService meetings, IAmbientLocalGptContext context,
    ILocalGptVocabularyService vocabulary, IDxAiFunctionJsonService json, ILogger<OneWireMaintenanceMeetingFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>All phases require explicit human approval, including the first contact with participating hosts.</summary>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "onewire.maintenance.meeting", "POST", "/api/dxai/functions/onewire.maintenance.meeting/invoke",
        "Coordinate the selected Git project across enrolled computers. Plan, dispatch one job per idle host, then collect matching receipts.",
        "Plan with action plan, projectId, revisionId, mode test or release, optional targets, documentation and checkOrigin. Use only action and meetingId for dispatch or collect. Show the plan, scan refreshes and Git updates before dispatch. Collect after local reviews, then dispatch remaining ready tasks.",
        "Approval can contact peers. Dispatch can fast-forward and rescan the approved project and run local build or release recipes. Each receiving computer reviews its own job. No publishing or restart.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {"type":"object","additionalProperties":false,"required":["action"],"properties":{
          "action":{"enum":["plan","dispatch","collect"]},"meetingId":{"type":"string","format":"uuid"},
          "projectId":{"type":"string","format":"uuid"},"revisionId":{"type":"string","format":"uuid"},
          "mode":{"enum":["test","release"]},"checkOrigin":{"type":"boolean"},"documentation":{"type":"boolean"},
          "targets":{"type":"array","minItems":1,"maxItems":32,"uniqueItems":true,
            "items":{"type":"string","maxLength":48,"pattern":"^[a-z0-9]+(-[a-z0-9]+)+$"}}}}
        """);

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!request.UserConfirmed || request.PreviewOnly || request.AutomaticInvocation ||
                !context.Current.HasHumanApproval(vocabulary.Get()))
                return json.InvalidParameters("Approve this meeting phase in LocalGPT.");
            var bound = json.Bind<MaintenanceMeetingInput>(request.Parameters);
            if (!bound.Succeeded) return json.InvalidParameters(bound.Error);
            var identity = context.Current.ExecutionIdentity;
            return json.Success(await meetings.ExecuteAsync(bound.Value, identity?.ProjectId, identity?.ProjectRevisionId,
                request.UserConfirmed, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Maintenance meeting unavailable ({Type}).", ex.GetType().Name);
            return json.InvalidParameters("Check the meeting, selected Git project, clean branch, local sync policy and target list. Collect outstanding results before requesting more work.");
        }
    }
}
