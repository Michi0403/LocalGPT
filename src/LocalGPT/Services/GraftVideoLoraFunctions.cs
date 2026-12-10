using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Requests a local CogVideoX training run with the exact approved media inputs.</summary>
public sealed class GraftVideoLoraRunFunction(IModelTrainingService training, IChatUploadWorkspaceService uploads,
    IDxAiFunctionJsonService json, ILogger<GraftVideoLoraRunFunction> logger) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.video-lora.run", "POST", "/api/dxai/functions/localgpt.training.video-lora.run/invoke",
        "Train and independently verify a pinned CogVideoX video LoRA adapter in the selected mode.",
        "Provide the mode, registered checkpoint and commit, upload workspace, and exact clip paths, digests, captions and split families. Image-to-video additionally requires conditioning images and their digests.",
        "Human approval is required. The managed job writes a separate adapter and frozen held-out MP4 evidence.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type":"object","additionalProperties":false,
          "required":["mode","checkpointInstallationId","checkpointRevision","workspaceName","samples"],
          "properties":{
            "mode":{"type":"string","enum":["text-to-video","image-to-video"]},
            "checkpointInstallationId":{"type":"string","minLength":1,"maxLength":120},
            "checkpointRevision":{"type":"string","minLength":40,"maxLength":40},
            "workspaceName":{"type":"string","minLength":1,"maxLength":160},
            "samples":{"type":"array","minItems":3,"maxItems":32,"items":{
              "type":"object","additionalProperties":false,"required":["clipPath","clipSha256","caption","family","evaluation"],
              "properties":{
                "clipPath":{"type":"string","minLength":1,"maxLength":512},
                "clipSha256":{"type":"string","minLength":64,"maxLength":64},
                "conditionPath":{"type":["string","null"],"minLength":1,"maxLength":512},
                "conditionSha256":{"type":["string","null"],"minLength":64,"maxLength":64},
                "caption":{"type":"string","minLength":1,"maxLength":800},
                "family":{"type":"string","minLength":1,"maxLength":100},
                "evaluation":{"type":"boolean"}
              }
            }}
          }
        }
        """);

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var bound = json.Bind<GraftVideoLoraTrainingRequest>(request.Parameters);
            if (!bound.Succeeded) return json.InvalidParameters(bound.Error);
            var outcome = await training.TrainVideoLoraAsync(bound.Value, uploads, request.UserConfirmed, cancellationToken)
                .ConfigureAwait(false);
            return json.Success(JsonNode.Parse(outcome));
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidOperationException failure) { return new() { Status = "Failed", Error = failure.Message }; }
        catch (Exception failure)
        {
            logger.LogWarning("CogVideoX training failed ({ErrorType}).", failure.GetType().Name);
            return new() { Status = "Failed", Error = "CogVideoX training failed. Review LocalGPT diagnostics." };
        }
    }
}

/// <summary>Requests an opt-in video adapter deployment or rollback.</summary>
public sealed class GraftVideoLoraDeployFunction(ILocalAiRuntimeService runtime, GraftVideoLoraDeploymentStore deployments,
    IDxAiFunctionJsonService json, ILogger<GraftVideoLoraDeployFunction> logger) : IDxAiFunctionHandler
{
    /// <inheritdoc />
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "localgpt.training.video-lora.deploy", "POST", "/api/dxai/functions/localgpt.training.video-lora.deploy/invoke",
        "Deploy or roll back an exact verified CogVideoX adapter for its original video mode.",
        "Provide the mode, attempt ID, original checkpoint installation and commit, and trained adapter SHA-256. Set active to false for rollback.",
        "Human approval is required. Use the resulting deployment ID on the matching video generation function.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {
          "type":"object","additionalProperties":false,
          "required":["mode","attemptId","checkpointInstallationId","checkpointRevision","adapterSha256","active"],
          "properties":{
            "mode":{"type":"string","enum":["text-to-video","image-to-video"]},
            "attemptId":{"type":"string","format":"uuid"},
            "checkpointInstallationId":{"type":"string","minLength":1,"maxLength":120},
            "checkpointRevision":{"type":"string","minLength":40,"maxLength":40},
            "adapterSha256":{"type":"string","minLength":64,"maxLength":64},
            "active":{"type":"boolean"}
          }
        }
        """);

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var bound = json.Bind<GraftVideoLoraDeploymentRequest>(request.Parameters);
            if (!bound.Succeeded) return json.InvalidParameters(bound.Error);
            var change = bound.Value;
            var model = change.Active ? runtime.GetInstalledModels().SingleOrDefault(item =>
                item.InstallationId == change.CheckpointInstallationId) : null;
            await deployments.ChangeAsync(change, model, request.UserConfirmed, cancellationToken).ConfigureAwait(false);
            return json.Success(new { deploymentId = change.AttemptId, change.Mode, change.AdapterSha256, change.Active });
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidOperationException failure) { return new() { Status = "Failed", Error = failure.Message }; }
        catch (Exception failure)
        {
            logger.LogWarning("CogVideoX deployment failed ({ErrorType}).", failure.GetType().Name);
            return new() { Status = "Failed", Error = "CogVideoX deployment failed. Review LocalGPT diagnostics." };
        }
    }
}
