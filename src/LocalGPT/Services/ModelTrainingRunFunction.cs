using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Services;

/// <summary>Runs one LoRA training job on a prepared job folder after human approval, producing a new derived model folder.</summary>
/// <param name="training">Model training service that runs the packaged trainer and owns every tunable value.</param>
/// <param name="json">Devexpress ai function json service used to shape the invocation result.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class ModelTrainingRunFunction(IModelTrainingService training, IDxAiFunctionJsonService json, ILogger<ModelTrainingRunFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>
    /// Gets the descriptor value that forms part of the model training run function state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The descriptor value exposed by <see cref="ModelTrainingRunFunction"/>.</value>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.run", "POST", "/api/dxai/functions/localgpt.training.run/invoke",
        "Trains a LoRA adapter from a prepared job folder. Use localgpt.training.catalog to find checkpoints and exact served revisions. An Ollama manifest binds its exact GGUF layer to the served digest. The saved adapter is verified and provider import is a separate action.",
        "Supply jobFolder and exactly one of checkpointInstallationId (registered checkpoint), baseModelFolder (accessible original checkpoint) or ollamaManifestPath (accessible Ollama model-store manifest). A served model requires modelSelectionKey and providerRevision from localgpt.training.catalog.",
        "Long-running process that uses the GPU or CPU and writes a new output folder inside the job folder. Requires Human Collaboration approval. GGUF dequantization preserves the already-quantized weights and requires extra disk space.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true, SupportsAutomaticInvocation: false,
        SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """{"type":"object","required":["jobFolder"],"properties":{"jobFolder":{"type":"string","minLength":1},"baseModelFolder":{"type":"string","minLength":1},"checkpointInstallationId":{"type":"string","minLength":1},"ollamaManifestPath":{"type":"string","minLength":1},"modelSelectionKey":{"type":"string","minLength":1},"providerRevision":{"type":"string","minLength":1}},"additionalProperties":false}""");

    /// <summary>
    /// Performs invoke for <see cref="ModelTrainingRunFunction"/>, keeping the operation consistent with the state and invariants of the surrounding model training run function workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function invocation result produced by the operation.</returns>
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!request.UserConfirmed)
                return new DxAiFunctionInvocationResult
                {
                    Succeeded = false, Status = "Failed", Error = "Approval is required before starting adapter training."
                };
            string? ReadString(string name) => request.Parameters.ValueKind == JsonValueKind.Object
                && request.Parameters.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            var jobFolder = ReadString("jobFolder");
            if (string.IsNullOrWhiteSpace(jobFolder))
                return json.InvalidParameters("jobFolder is required.");
            var selection = new ModelTrainingBaseSelection(ReadString("baseModelFolder"), ReadString("checkpointInstallationId"),
                ReadString("modelSelectionKey"), ReadString("providerRevision"), ReadString("ollamaManifestPath"));
            var result = await training.TrainAsync(jobFolder, selection, cancellationToken).ConfigureAwait(false);
            return json.Success(JsonNode.Parse(result));
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "The model training run function was canceled.");
            throw;
        }
        catch (InvalidOperationException exception)
        {
            logger.LogWarning(exception, "The model training run function was refused or failed.");
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = exception.Message };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The model training run function failed with {ExceptionType}.", exception.GetType().Name);
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = "The model training run function failed. Review LocalGPT logs." };
        }
    }
}
