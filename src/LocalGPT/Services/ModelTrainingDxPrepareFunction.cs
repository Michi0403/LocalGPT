using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Prepares a DX LoRA dataset and held-out call verification after human approval.</summary>
public sealed class ModelTrainingDxPrepareFunction(ILogger<ModelTrainingDxPrepareFunction> diagnosticLogger, IModelTrainingService training, IDxAiFunctionJsonService json) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.dx.prepare", "POST", "/api/dxai/functions/localgpt.training.dx.prepare/invoke",
        "Prepares reviewed DX call examples for LoRA. Held-out cases score exact function names and typed arguments; approved-result fixtures also check real automatic-safe handler results.",
        "Supply modelKey and cases with label, prompt, reviewed family, function, arguments and evaluation. Assign equivalent tasks to one family and split. Evaluation cases can specify expectedResult fields for automatic-safe read-only calls.",
        "Requires Human Collaboration approval and writes a new job folder. Preparation only previews the listed function calls.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
          {"type":"object","required":["modelKey","cases"],"additionalProperties":false,"properties":{
            "modelKey":{"type":"string","minLength":1},
            "cases":{"type":"array","minItems":3,"maxItems":256,"items":{"type":"object","additionalProperties":false,
              "required":["label","prompt","family","function","arguments","evaluation"],"properties":{
                "label":{"type":"string","minLength":1,"maxLength":120},"prompt":{"type":"string","minLength":1,"maxLength":8000},
                "family":{"type":"string","minLength":1,"maxLength":120},
                "function":{"type":"string","minLength":1},"arguments":{"type":"object"},
                "evaluation":{"type":"boolean"},"expectedResult":{"type":"object","minProperties":1}
              }}}
          }}
          """);

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            try
            {
                var modelKey = request.Parameters.GetProperty("modelKey").GetString()!;
                var cases = request.Parameters.GetProperty("cases").Deserialize<ModelTrainingDxCase[]>(options) ?? [];
                var prepared = await training.BuildDxDatasetAsync(modelKey, cases, cancellationToken).ConfigureAwait(false);
                return json.Success(new { prepared.JobFolder, prepared.TrainSamples, prepared.EvalSamples });
            }
            catch (InvalidOperationException exception)
            {
                return json.InvalidParameters(exception.Message);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ModelTrainingDxPrepareFunction.InvokeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
