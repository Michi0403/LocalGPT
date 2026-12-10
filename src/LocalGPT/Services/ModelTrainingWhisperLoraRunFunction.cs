using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Submits reviewed speech training inputs to the managed and approval-gated GRAFT adapter.</summary>
public sealed class ModelTrainingWhisperLoraRunFunction(IModelTrainingService training, IChatUploadWorkspaceService uploads,
    IDxAiFunctionJsonService json, ILogger<ModelTrainingWhisperLoraRunFunction> logger) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.whisper-lora.run", "POST", "/api/dxai/functions/localgpt.training.whisper-lora.run/invoke",
        "Train and independently reload an offline multilingual Whisper Tiny LoRA adapter from reviewed WAV and transcript pairs.",
        "Provide the registered checkpoint installation ID and exact Hugging Face commit, the upload workspace and transcription language, and each relative WAV path with its exact SHA-256, transcript, family, and evaluation split.",
        "A fresh human approval is required. This CPU job writes derived weights and aggregate base versus adapter held-out metrics. Activation requires its own compatible serving path.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "required": ["checkpointInstallationId", "checkpointRevision", "workspaceName", "language", "samples"],
          "properties": {
            "checkpointInstallationId": {"type": "string", "minLength": 1, "maxLength": 120},
            "checkpointRevision": {"type": "string", "minLength": 40, "maxLength": 40},
            "workspaceName": {"type": "string", "minLength": 1, "maxLength": 160},
            "language": {"type": "string", "minLength": 1, "maxLength": 40},
            "samples": {
              "type": "array", "minItems": 3, "maxItems": 64,
              "items": {
                "type": "object", "additionalProperties": false,
                "required": ["relativePath", "audioSha256", "transcript", "family", "evaluation"],
                "properties": {
                  "relativePath": {"type": "string", "minLength": 1, "maxLength": 512},
                  "audioSha256": {"type": "string", "minLength": 64, "maxLength": 64},
                  "transcript": {"type": "string", "minLength": 1, "maxLength": 1000},
                  "family": {"type": "string", "minLength": 1, "maxLength": 100},
                  "evaluation": {"type": "boolean"}
                }
              }
            }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var binding = json.Bind<ModelTrainingWhisperLoraRequest>(request.Parameters);
            if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
            var outcome = await training.TrainWhisperLoraAsync(binding.Value, uploads, request.UserConfirmed, cancellationToken)
                .ConfigureAwait(false);
            return json.Success(JsonNode.Parse(outcome));
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidOperationException failure)
        {
            logger.LogWarning("Whisper LoRA training was refused or failed.");
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = failure.Message };
        }
        catch (Exception failure)
        {
            logger.LogWarning("Whisper LoRA training failed ({ErrorType}).", failure.GetType().Name);
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = "Whisper LoRA training failed. Review LocalGPT diagnostics." };
        }
    }
}
