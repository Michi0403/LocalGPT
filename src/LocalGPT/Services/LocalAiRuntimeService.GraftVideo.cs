using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Coordinates video generation with the configured GRAFT runtime.</summary>
public sealed partial class LocalAiRuntimeService
{
    private async Task<LocalAiRuntimeJobResult> RunVideoGenerationAsync(LocalAiModelInstallation model, string mode,
        Guid? deploymentId, LocalAiRuntimeJobRequest job, CancellationToken cancellationToken)
    {
        try
        {
            GraftVideoLoraDeploymentStore.ServingAdapter? adapter = null;
            if (deploymentId is Guid id)
            {
                var store = videoDeployments ?? throw new InvalidOperationException("The GRAFT video deployment service is not configured.");
                adapter = await store.ResolveActiveAsync(id, mode, model, cancellationToken).ConfigureAwait(false);
                job.Parameters["graft_video_lora"] = new Dictionary<string, string>
                {
                    ["mode"] = adapter.Mode,
                    ["deployment_id"] = adapter.DeploymentId.ToString("N"),
                    ["adapter_path"] = adapter.AdapterPath,
                    ["adapter_sha256"] = adapter.AdapterSha256,
                    ["checkpoint_sha256"] = adapter.CheckpointSha256
                };
            }

            var result = await python.ExecuteAsync(job, cancellationToken).ConfigureAwait(false);
            if (result.Succeeded && adapter is not null &&
                (!string.Equals(result.Metadata.GetValueOrDefault("graft_adapter_sha256"), adapter.AdapterSha256, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(result.Metadata.GetValueOrDefault("graft_checkpoint_sha256"), adapter.CheckpointSha256, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(result.Metadata.GetValueOrDefault("graft_deployment_id"), adapter.DeploymentId.ToString("N"), StringComparison.Ordinal) ||
                 !string.Equals(result.Metadata.GetValueOrDefault("graft_video_mode"), mode, StringComparison.Ordinal)))
            {
                var stage = LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "Staging", result.JobId.ToString("N"));
                if (result.Metadata.GetValueOrDefault("artifactPath") is { } path && platform.IsSameOrDescendantPath(stage, path))
                    TryDeleteDirectory(stage);
                throw new InvalidOperationException("The rendered video did not return the approved CogVideoX deployment identity.");
            }
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.RunVideoGenerationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
