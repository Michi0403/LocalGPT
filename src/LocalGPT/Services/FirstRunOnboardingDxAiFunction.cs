using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>
/// Lets Chat and Council members inspect first-run readiness without changing installer or onboarding state.
/// </summary>
/// <param name="ambient">Current execution identity when called by a Council.</param>
/// <param name="review">Optional transient local review scope.</param>
/// <param name="onboarding">Builds the current bounded onboarding status.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
[DocumentationUpdated("2.1.20")]
public sealed class GetFirstRunOnboardingStatusFunction(ILogger<GetFirstRunOnboardingStatusFunction> diagnosticLogger, IFirstRunOnboardingService onboarding,
    IAmbientLocalGptContext? ambient = null, CouncilReadReviewService? review = null) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the get first run onboarding status function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="GetFirstRunOnboardingStatusFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.onboarding.status",
        "POST",
        "/api/dxai/functions/localgpt.onboarding.status/invoke",
        "Returns first-run readiness, installed local models, seeded Council teams, model presets, installer profiles, documentation route and safe Chat quick starts.",
        "Use compact=true for a short setup check. Model count is unknown unless refreshConnectivity=true and at least one local provider answers.",
        "Read-only. It never installs, downloads, starts, stops or removes models or repositories.",
        IsReadOnly: true,
        AvailableToAi: true,
        RequiresHumanConfirmation: false,
        SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true,
        Source: "FirstRunOnboardingDxAiFunction",
        ParameterSchemaJson: "{\"type\":\"object\",\"properties\":{\"refreshConnectivity\":{\"type\":\"boolean\"},\"compact\":{\"type\":\"boolean\"}},\"additionalProperties\":false}");

    /// <summary>
    /// Invokes the read-only onboarding status operation.
    /// </summary>
    /// <param name="request">Contains optional JSON parameters for the invocation.</param>
    /// <param name="cancellationToken">Cancels the asynchronous status operation.</param>
    /// <returns>A task that completes with a successful DXFunction result containing onboarding state.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(
        DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
    try
    {
            var refresh = request.Parameters.ValueKind == System.Text.Json.JsonValueKind.Object
                && request.Parameters.TryGetProperty("refreshConnectivity", out var value)
                && value.ValueKind is System.Text.Json.JsonValueKind.True;
            var compact = request.Parameters.ValueKind == System.Text.Json.JsonValueKind.Object
                && request.Parameters.TryGetProperty("compact", out var option)
                && option.ValueKind is System.Text.Json.JsonValueKind.True;
            var status = await onboarding.GetStatusAsync(refresh, cancellationToken).ConfigureAwait(false);
            object result = status;
            if (compact)
                result = new { status.Version, status.DocumentationRoute, status.ModelInventoryStatus, status.ObservedModelCount };
            else if (status.ObservedModelCount is null)
            {
                // Keep the full setup guide but suppress misleading default values for unobserved facts.
                var report = System.Text.Json.JsonSerializer.SerializeToNode(status, System.Text.Json.JsonSerializerOptions.Web)!.AsObject();
                report.Remove("installedModels");
                report.Remove("localAiReachable");
                result = report;
            }
            if (!request.PreviewOnly)
                review?.ObserveSetup(ambient?.Current.CouncilRunId, request.OperationId, refresh, status);
            return new DxAiFunctionInvocationResult
            {
                Succeeded = true,
                Status = "Completed",
                Value = result
            };
    
    }
    catch (Exception __serviceMethodException)
    {
        diagnosticLogger.LogError("GetFirstRunOnboardingStatusFunction.InvokeAsync failed ({FailureType}).", __serviceMethodException.GetType().Name);
        throw;
    }
}
}
