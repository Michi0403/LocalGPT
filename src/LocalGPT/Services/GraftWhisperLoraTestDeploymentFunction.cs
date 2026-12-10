using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Requests a human decision for a single verified Whisper adapter and held-out audio test.</summary>
public sealed class GraftWhisperLoraTestDeploymentFunction(ILocalAiRuntimeService runtime, GraftWhisperLoraTestDeploymentStore deployments,
    IDxAiFunctionJsonService json, ILogger<GraftWhisperLoraTestDeploymentFunction> logger) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.whisper-lora.deploy-test", "POST", "/api/dxai/functions/localgpt.training.whisper-lora.deploy-test/invoke",
        "Approve a verified Whisper LoRA adapter for one explicit held-out transcription test, or revoke that test.",
        "Provide the training attempt ID, exact adapter and held-out audio SHA-256, base installation and revision. Set active to false to revoke.",
        "Human approval is required. Explicitly select this test with graftWhisperLoraTestDeploymentId in localai.audio.transcribe.workspace. Approval applies only to the exact held-out recording and does not change the default transcription model.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type": "object",
          "required": ["attemptId", "checkpointInstallationId", "checkpointRevision", "adapterSha256", "heldOutAudioSha256", "active"],
          "properties": {
            "attemptId": {"type": "string", "format": "uuid"},
            "checkpointInstallationId": {"type": "string", "minLength": 1, "maxLength": 120},
            "checkpointRevision": {"type": "string", "minLength": 40, "maxLength": 40},
            "adapterSha256": {"type": "string", "minLength": 64, "maxLength": 64},
            "heldOutAudioSha256": {"type": "string", "minLength": 64, "maxLength": 64},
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
            var binding = json.Bind<GraftWhisperLoraTestDeploymentRequest>(request.Parameters);
            if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
            var operation = binding.Value;
            var model = operation.Active ? runtime.GetInstalledModels().SingleOrDefault(item =>
                item.InstallationId == operation.CheckpointInstallationId) : null;
            await deployments.ChangeAsync(operation, model, request.UserConfirmed, cancellationToken).ConfigureAwait(false);
            return json.Success(new { testDeploymentId = operation.AttemptId, operation.AdapterSha256, operation.HeldOutAudioSha256, operation.Active });
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidOperationException failure)
        {
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = failure.Message };
        }
        catch (Exception failure)
        {
            logger.LogWarning("Whisper serving test could not be updated ({ErrorType}).", failure.GetType().Name);
            return new DxAiFunctionInvocationResult { Succeeded = false, Status = "Failed", Error = "Whisper serving test update failed. Review LocalGPT diagnostics." };
        }
    }
}
