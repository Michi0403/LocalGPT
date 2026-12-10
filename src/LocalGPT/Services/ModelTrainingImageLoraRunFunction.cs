using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Submits reviewed image training inputs to the managed and approval-gated GRAFT adapter.</summary>
public sealed class ModelTrainingImageLoraRunFunction(IModelTrainingService training, IChatUploadWorkspaceService uploads,
    IDxAiFunctionJsonService json, ILogger<ModelTrainingImageLoraRunFunction> logger) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.image-lora.run", "POST", "/api/dxai/functions/localgpt.training.image-lora.run/invoke",
        "Train and independently reload an offline Stable Diffusion conditional UNet LoRA adapter from reviewed image and caption pairs.",
        "Provide the registered checkpoint installation ID and exact Hugging Face commit, the upload workspace name, and each relative image path with its exact SHA-256, caption, family, and evaluation split.",
        "A fresh human approval is required. This job uses local PyTorch and writes derived weights and held-out verification images. The job does not activate or replace the original model.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "required": ["checkpointInstallationId", "checkpointRevision", "workspaceName", "samples"],
          "properties": {
            "checkpointInstallationId": {"type": "string", "minLength": 1, "maxLength": 120},
            "checkpointRevision": {"type": "string", "minLength": 40, "maxLength": 40},
            "workspaceName": {"type": "string", "minLength": 1, "maxLength": 160},
            "samples": {
              "type": "array", "minItems": 3, "maxItems": 128,
              "items": {
                "type": "object", "additionalProperties": false,
                "required": ["relativePath", "imageSha256", "caption", "family", "evaluation"],
                "properties": {
                  "relativePath": {"type": "string", "minLength": 1, "maxLength": 512},
                  "imageSha256": {"type": "string", "minLength": 64, "maxLength": 64},
                  "caption": {"type": "string", "minLength": 1, "maxLength": 500},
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
            var binding = json.Bind<ModelTrainingImageLoraRequest>(request.Parameters);
            if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
            var outcome = await training.TrainImageLoraAsync(binding.Value, uploads, request.UserConfirmed, cancellationToken)
                .ConfigureAwait(false);
            return json.Success(JsonNode.Parse(outcome));
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidOperationException failure)
        {
            logger.LogWarning("Image LoRA training was refused or failed.");
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = failure.Message };
        }
        catch (Exception failure)
        {
            logger.LogWarning("Image LoRA training failed ({ErrorType}).", failure.GetType().Name);
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = "Image LoRA training failed. Review LocalGPT diagnostics." };
        }
    }
}
