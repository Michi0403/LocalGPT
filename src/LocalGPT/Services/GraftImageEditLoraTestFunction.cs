using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Requests explicit approval or revocation for one exact held-out paired edit.</summary>
public sealed class GraftImageEditLoraTestFunction(ILocalAiRuntimeService runtime, GraftImageLoraDeploymentStore deployments,
    IDxAiFunctionJsonService json, ILogger<GraftImageEditLoraTestFunction> logger) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.image-edit-lora.deploy-test", "POST", "/api/dxai/functions/localgpt.training.image-edit-lora.deploy-test/invoke",
        "Approve a verified InstructPix2Pix edit adapter for one explicit held-out test, or revoke it.",
        "Provide the attempt, base installation and revision, adapter SHA-256, and the original image and instruction SHA-256 from the same held-out pair. Set active to false to revoke.",
        "Separate human approval is required. Select the approved test with graftImageEditLoraTestDeploymentId in localai.image.edit.workspace. The normal edit route keeps its selected base model.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "required": ["attemptId", "checkpointInstallationId", "checkpointRevision", "adapterSha256", "heldOutSourceSha256", "instructionSha256", "active"],
          "properties": {
            "attemptId": {"type": "string", "format": "uuid"},
            "checkpointInstallationId": {"type": "string", "minLength": 1, "maxLength": 120},
            "checkpointRevision": {"type": "string", "minLength": 40, "maxLength": 40},
            "adapterSha256": {"type": "string", "minLength": 64, "maxLength": 64},
            "heldOutSourceSha256": {"type": "string", "minLength": 64, "maxLength": 64},
            "instructionSha256": {"type": "string", "minLength": 64, "maxLength": 64},
            "active": {"type": "boolean"}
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
            var binding = json.Bind<GraftImageEditLoraTestRequest>(request.Parameters);
            if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
            var operation = binding.Value;
            var model = operation.Active ? runtime.GetInstalledModels().SingleOrDefault(item =>
                item.InstallationId == operation.CheckpointInstallationId) : null;
            await deployments.ChangeEditTestAsync(operation, model, request.UserConfirmed, cancellationToken).ConfigureAwait(false);
            return json.Success(new { deploymentId = operation.AttemptId, operation.AdapterSha256, operation.Active });
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidOperationException failure)
        {
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = failure.Message };
        }
        catch (Exception failure)
        {
            logger.LogWarning("Image edit test approval could not be updated ({ErrorType}).", failure.GetType().Name);
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = "Image edit test approval failed. Review LocalGPT diagnostics." };
        }
    }
}
