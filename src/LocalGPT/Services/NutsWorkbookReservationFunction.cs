using System.Text.Json;
using System.Text.Json.Schema;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Operator-only reservation of independently reviewed workbook families through Human Collaboration.</summary>
public sealed class NutsWorkbookReservationFunction(NutsNeuralPolicyService policies, IDxAiFunctionJsonService json)
    : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new("localgpt.nuts.reserve_workbook", "POST",
        "/api/dxai/functions/localgpt.nuts.reserve_workbook/invoke",
        "Reserve independently reviewed stock comparison families before any assignment.",
        "Supply the original workbook qualification request as check, the reviewed planSha256 and the trialId and frozenAtUtc from the exact retained plan. Use only opaque labels and digests.",
        "Permanently excludes these families, prompts and stock movements from later NUTS training in this profile. Does not dispatch tasks or activate a policy.",
        IsReadOnly: false, AvailableToAi: false, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true,
        Source: "DIHandler", ParameterSchemaJson: JsonSerializerOptions.Web
            .GetJsonSchemaAsNode(typeof(NutsWorkbookReservationRequest)).ToJsonString()) { WorkbenchOnly = true };

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!request.UserConfirmed || request.OperationId is not Guid operation || operation == Guid.Empty)
            return json.InvalidParameters("This operation requires an exact Human Collaboration approval.");
        try
        {
            var input = request.Parameters.Deserialize<NutsWorkbookReservationRequest>(new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            }) ?? throw new JsonException();
            return json.Success(await policies.ReserveWorkbookAsync(operation, input, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            return json.InvalidParameters("Supply the original prospective comparison, trial ID, UTC time and reviewed plan digest.");
        }
        catch (NutsDatasetValidationException ex) { return json.InvalidParameters(ex.Message); }
        catch (InvalidOperationException)
        {
            return json.InvalidParameters("Check Council learning, the exact approval and the retained plan. Recheck the family set before another reservation.");
        }
    }
}
