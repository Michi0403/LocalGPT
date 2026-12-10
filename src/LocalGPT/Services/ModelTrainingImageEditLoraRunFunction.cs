using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Submits reviewed paired image-edit training inputs to the managed and approval-gated GRAFT adapter.</summary>
public sealed class ModelTrainingImageEditLoraRunFunction(IModelTrainingService training, IChatUploadWorkspaceService uploads,
    IDxAiFunctionJsonService json, ILogger<ModelTrainingImageEditLoraRunFunction> logger) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.image-edit-lora.run", "POST", "/api/dxai/functions/localgpt.training.image-edit-lora.run/invoke",
        "Train and independently reload an offline InstructPix2Pix UNet LoRA adapter from reviewed original, instruction, and edited-target pairs.",
        "Provide the registered checkpoint installation ID and exact Hugging Face commit, the upload workspace name, and each relative original and edited target with separate exact SHA-256, edit instruction, family, and evaluation split.",
        "A fresh human approval is required. This job uses local PyTorch and writes derived weights and separate held-out base and adapted edit images. The job does not activate or replace the original model.",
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
                "required": ["sourceRelativePath", "sourceSha256", "instruction", "targetRelativePath", "targetSha256", "family", "evaluation"],
                "properties": {
                  "sourceRelativePath": {"type": "string", "minLength": 1, "maxLength": 512},
                  "sourceSha256": {"type": "string", "minLength": 64, "maxLength": 64},
                  "instruction": {"type": "string", "minLength": 1, "maxLength": 500},
                  "targetRelativePath": {"type": "string", "minLength": 1, "maxLength": 512},
                  "targetSha256": {"type": "string", "minLength": 64, "maxLength": 64},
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
            var binding = json.Bind<ModelTrainingImageEditLoraRequest>(request.Parameters);
            if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
            var outcome = await training.TrainImageEditLoraAsync(binding.Value, uploads, request.UserConfirmed, cancellationToken)
                .ConfigureAwait(false);
            return json.Success(JsonNode.Parse(outcome));
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidOperationException failure)
        {
            logger.LogWarning("Image edit LoRA training was refused or failed.");
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = failure.Message };
        }
        catch (Exception failure)
        {
            logger.LogWarning("Image edit LoRA training failed ({ErrorType}).", failure.GetType().Name);
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = "Image edit LoRA training failed. Review LocalGPT diagnostics." };
        }
    }
}
