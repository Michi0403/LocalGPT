using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Lists the served model revisions and locally registered training checkpoints.</summary>
public sealed class ModelTrainingCatalogFunction(ILogger<ModelTrainingCatalogFunction> diagnosticLogger, IModelTrainingService training, IDxAiFunctionJsonService json) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.catalog", "POST", "/api/dxai/functions/localgpt.training.catalog/invoke",
        "Lists served model revisions and original checkpoints registered on this host. Shows which entries need a checkpoint or a different training objective.",
        "No parameters.", "Read-only provider and local checkpoint discovery. Does not load weights or start training.",
        IsReadOnly: true, AvailableToAi: true, RequiresHumanConfirmation: false, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: true, Source: "DIHandler",
        ParameterSchemaJson: """{"type":"object","additionalProperties":false}""");

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            return json.Success(await training.GetCatalogAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ModelTrainingCatalogFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
