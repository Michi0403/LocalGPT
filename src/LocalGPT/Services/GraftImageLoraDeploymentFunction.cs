using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Requests a human decision for one exact trained adapter's opt-in deployment or rollback.</summary>
public sealed class GraftImageLoraDeploymentFunction(ILocalAiRuntimeService runtime, GraftImageLoraDeploymentStore deployments,
    IDxAiFunctionJsonService json, ILogger<GraftImageLoraDeploymentFunction> logger) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.image-lora.deploy", "POST", "/api/dxai/functions/localgpt.training.image-lora.deploy/invoke",
        "Deploy a verified image LoRA adapter for opt-in generation, or roll back its deployment.",
        "Provide the training attempt ID, exact adapter SHA-256, base installation and revision. Set active to false for rollback.",
        "Human approval is required. Deployment makes this exact adapter selectable with graftImageLoraDeploymentId in localai.image.generate. The normal image route keeps its selected base model.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "required": ["attemptId", "checkpointInstallationId", "checkpointRevision", "adapterSha256", "active"],
          "properties": {
            "attemptId": {"type": "string", "format": "uuid"},
            "checkpointInstallationId": {"type": "string", "minLength": 1, "maxLength": 120},
            "checkpointRevision": {"type": "string", "minLength": 40, "maxLength": 40},
            "adapterSha256": {"type": "string", "minLength": 64, "maxLength": 64},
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
            var binding = json.Bind<GraftImageLoraDeploymentRequest>(request.Parameters);
            if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
            var operation = binding.Value;
            var model = operation.Active ? runtime.GetInstalledModels().SingleOrDefault(item =>
                item.InstallationId == operation.CheckpointInstallationId) : null;
            await deployments.ChangeAsync(operation, model, request.UserConfirmed, cancellationToken).ConfigureAwait(false);
            return json.Success(new { deploymentId = operation.AttemptId, operation.AdapterSha256, operation.Active });
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidOperationException failure)
        {
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = failure.Message };
        }
        catch (Exception failure)
        {
            logger.LogWarning("Image adapter deployment could not be updated ({ErrorType}).", failure.GetType().Name);
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = "Image adapter deployment failed. Review LocalGPT diagnostics." };
        }
    }
}
