using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Validates mode-specific CogVideoX checkpoints, evidence and opt-in deployment.</summary>
public sealed class GraftVideoLoraDeploymentStore(ILogger<GraftVideoLoraDeploymentStore> diagnosticLogger, GraftImageLoraDeploymentStore files)
{
    internal const string Recipe = "cogvideox-v1-video-lora";
    internal const string Text = "text-to-video";
    internal const string Image = "image-to-video";
    internal sealed record ServingAdapter(Guid DeploymentId, string AdapterPath, string AdapterSha256, string CheckpointSha256, string Mode);
    private sealed record Deployment(Guid AttemptId, string Mode, string InstallationId, string BaseRevision,
        string AdapterSha256, string CheckpointSha256, bool Active, DateTimeOffset UpdatedAtUtc);

    private readonly SemaphoreSlim mutations = new(1, 1);

    internal LocalAiCapability Capability(string mode)
    {
        try
        {
            return mode switch
    {
        Text => LocalAiCapability.TextToVideo,
        Image => LocalAiCapability.ImageToVideo,
        _ => throw new InvalidOperationException("Choose text-to-video or image-to-video.")
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.Capability failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string? InspectMode(LocalAiModelInstallation model)
    {
        try
        {
            try
            {
                var path = Path.Combine(model.LocalPath, "model_index.json");
                if (!File.Exists(path) || new FileInfo(path).Length is <= 0 or > 65_536) return null;
                files.EnsureRegular(model.LocalPath, path, expectDirectory: false);
                using var index = JsonDocument.Parse(File.ReadAllText(path));
                return index.RootElement.ValueKind == JsonValueKind.Object &&
                    index.RootElement.TryGetProperty("_class_name", out var pipeline) && pipeline.ValueKind == JsonValueKind.String
                    ? pipeline.GetString() switch
                    {
                        "CogVideoXPipeline" => Text,
                        "CogVideoXImageToVideoPipeline" => Image,
                        _ => null
                    } : null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException)
            {
                return null;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.InspectMode failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string? CheckpointProblem(LocalAiModelInstallation model, string mode)
    {
        try
        {
            _ = Capability(mode);
            if (model.TrustRemoteCode || model.SourceProvider != "Hugging Face Hub" || model.Revision.Length != 40 ||
                !model.Revision.All(Uri.IsHexDigit))
                return "Pin and register the exact Hugging Face commit without remote code before training a video adapter.";
            if (InspectMode(model) != mode)
                return "The installed CogVideoX pipeline matches a different mode or unsupported architecture.";
            try
            {
                using var denoiser = ReadConfiguration(model.LocalPath, "transformer", "config.json");
                using var vae = ReadConfiguration(model.LocalPath, "vae", "config.json");
                using var scheduler = ReadConfiguration(model.LocalPath, "scheduler", "scheduler_config.json");
                var transformer = denoiser.RootElement;
                var channels = vae.RootElement.GetProperty("latent_channels").GetInt32();
                if (channels <= 0 || channels > 64 ||
                    transformer.GetProperty("in_channels").GetInt32() != channels * (mode == Image ? 2 : 1) ||
                    transformer.GetProperty("out_channels").GetInt32() != channels ||
                    (transformer.TryGetProperty("patch_size_t", out var temporalPatch) && temporalPatch.ValueKind != JsonValueKind.Null) ||
                    scheduler.RootElement.GetProperty("prediction_type").GetString() != "v_prediction")
                    return "This recipe requires the CogVideoX v1 velocity scheduler and the exact channel layout for the selected mode.";
                foreach (var component in new[] { "transformer", "vae", "text_encoder" })
                {
                    var folder = Path.Combine(model.LocalPath, component);
                    files.EnsureRegular(model.LocalPath, folder, expectDirectory: true);
                    if (!Directory.EnumerateFiles(folder, "*.safetensors").Any())
                        return "The local CogVideoX transformer, VAE and T5 encoder require safetensors weights.";
                }
                return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException
                or JsonException or KeyNotFoundException or FormatException)
            {
                return "The CogVideoX checkpoint metadata or safetensors could not be read.";
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.CheckpointProblem failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private JsonDocument ReadConfiguration(string root, string component, string fileName)
    {
        try
        {
            var path = Path.Combine(root, component, fileName);
            files.EnsureRegular(root, path, expectDirectory: false);
            if (new FileInfo(path).Length is <= 0 or > 65_536) throw new InvalidOperationException("Checkpoint configuration exceeds its metadata bounds.");
            return JsonDocument.Parse(File.ReadAllText(path));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.ReadConfiguration failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<IReadOnlyList<GraftImageLoraDeploymentStore.FileDigest>> InspectCheckpointAsync(
        string root, CancellationToken cancellationToken)
    {
        try
        {
            var entries = new List<string> { Path.Combine(root, "model_index.json") };
            foreach (var name in new[] { "transformer", "vae", "text_encoder", "tokenizer", "scheduler" })
            {
                var folder = Path.Combine(root, name);
                files.EnsureRegular(root, folder, expectDirectory: true);
                entries.AddRange(Directory.EnumerateFiles(folder)
                    .Where(path => Path.GetExtension(path) is ".json" or ".txt" or ".model" or ".safetensors"));
            }
            var result = new List<GraftImageLoraDeploymentStore.FileDigest>();
            foreach (var entry in entries.OrderBy(path => path, StringComparer.Ordinal))
            {
                files.EnsureRegular(root, entry, expectDirectory: false);
                result.Add(new(Path.GetRelativePath(root, entry).Replace('\\', '/'), await files.HashAsync(entry, cancellationToken).ConfigureAwait(false)));
            }
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.InspectCheckpointAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task ChangeAsync(GraftVideoLoraDeploymentRequest request, LocalAiModelInstallation? model,
        bool confirmed, CancellationToken cancellationToken)
    {
        try
        {
            if (!confirmed) throw new InvalidOperationException("Deploying or rolling back a video adapter requires approval.");
            _ = Capability(request.Mode);
            if (request.AttemptId == Guid.Empty || request.AdapterSha256 is not { Length: 64 } || !request.AdapterSha256.All(Uri.IsHexDigit))
                throw new InvalidOperationException("Specify the completed attempt and its exact adapter SHA-256.");
            var digest = request.AdapterSha256.ToUpperInvariant();
            await mutations.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var dir = Attempt(request.AttemptId, request.Mode);
                Deployment record;
                if (request.Active)
                {
                    if (model is null || model.InstallationId != request.CheckpointInstallationId || model.Revision != request.CheckpointRevision)
                        throw new InvalidOperationException("The selected video installation and revision must still be registered.");
                    var verified = await VerifyAsync(request.AttemptId, request.Mode, model, digest, cancellationToken).ConfigureAwait(false);
                    record = new(request.AttemptId, request.Mode, model.InstallationId, model.Revision, digest,
                        verified.CheckpointSha256, true, DateTimeOffset.UtcNow);
                }
                else
                {
                    var saved = await ReadDeploymentAsync(dir, cancellationToken).ConfigureAwait(false);
                    if (saved is null || saved.AttemptId != request.AttemptId || saved.Mode != request.Mode ||
                        saved.InstallationId != request.CheckpointInstallationId || saved.BaseRevision != request.CheckpointRevision ||
                        saved.AdapterSha256 != digest)
                        throw new InvalidOperationException("The rollback request does not match the deployed video adapter.");
                    record = saved with { Active = false, UpdatedAtUtc = DateTimeOffset.UtcNow };
                }
                var temporary = Path.Combine(dir, $"deployment-{Guid.NewGuid():N}.tmp");
                try
                {
                    await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(record), cancellationToken).ConfigureAwait(false);
                    File.Move(temporary, Path.Combine(dir, "graft-deployment.json"), overwrite: true);
                }
                finally { File.Delete(temporary); }
            }
            finally { mutations.Release(); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.ChangeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<ServingAdapter> ResolveActiveAsync(Guid id, string mode, LocalAiModelInstallation model, CancellationToken cancellationToken)
    {
        try
        {
            var saved = await ReadDeploymentAsync(Attempt(id, mode), cancellationToken).ConfigureAwait(false);
            if (saved is not { Active: true } || saved.AttemptId != id || saved.Mode != mode ||
                saved.InstallationId != model.InstallationId || saved.BaseRevision != model.Revision)
                throw new InvalidOperationException("The approved adapter is unavailable for this video mode and checkpoint revision.");
            var verified = await VerifyAsync(id, mode, model, saved.AdapterSha256, cancellationToken).ConfigureAwait(false);
            if (verified.CheckpointSha256 != saved.CheckpointSha256)
                throw new InvalidOperationException("The deployed CogVideoX checkpoint changed after approval.");
            return verified;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.ResolveActiveAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ServingAdapter> VerifyAsync(Guid id, string mode, LocalAiModelInstallation model,
        string adapterSha256, CancellationToken cancellationToken)
    {
        try
        {
            if (!model.Capabilities.Contains(Capability(mode)) || CheckpointProblem(model, mode) is not null)
                throw new InvalidOperationException("Select a verified installation of the pinned CogVideoX checkpoint for this mode.");
            var dir = Attempt(id, mode);
            var state = await files.ReadRecordAsync(dir, "attempt.json", cancellationToken).ConfigureAwait(false);
            var proof = await files.ReadRecordAsync(dir, "provenance.json", cancellationToken).ConfigureAwait(false);
            var adapter = Path.Combine(dir, "output", "pytorch_lora_weights.safetensors");
            files.EnsureRegular(dir, adapter, expectDirectory: false);
            if (state["attemptId"]?.GetValue<Guid>() != id || state["status"]?.GetValue<string>() != "completed" ||
                proof["AttemptId"]?.GetValue<Guid>() != id || proof["Recipe"]?.GetValue<string>() != Recipe ||
                proof["Mode"]?.GetValue<string>() != mode || proof["InstallationId"]?.GetValue<string>() != model.InstallationId ||
                proof["Revision"]?.GetValue<string>() != model.Revision ||
                proof["IndependentVerification"]?["status"]?.GetValue<string>() != "media_adapter_render_verified" ||
                proof["IndependentVerification"]?["mode"]?.GetValue<string>() != mode ||
                proof["AdapterSha256"]?.GetValue<string>() != adapterSha256 || await files.HashAsync(adapter, cancellationToken).ConfigureAwait(false) != adapterSha256)
                throw new InvalidOperationException("The selected video adapter does not match its saved reload receipt and exact bytes.");
            var expected = proof["BaseFiles"]?.Deserialize<GraftImageLoraDeploymentStore.FileDigest[]>();
            var actual = await InspectCheckpointAsync(model.LocalPath, cancellationToken).ConfigureAwait(false);
            if (expected is null || !expected.SequenceEqual(actual))
                throw new InvalidOperationException("The video checkpoint differs from the original verified training base.");
            var checkpointSha = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(actual)));
            return new(id, adapter, adapterSha256, checkpointSha, mode);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.VerifyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Attempt(Guid id, string mode)
    {
        try
        {
            _ = Capability(mode);
            return files.ResolveAttempt(id, $"video-lora-{mode}");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.Attempt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<Deployment?> ReadDeploymentAsync(string dir, CancellationToken cancellationToken)
    {
        try
        {
            return File.Exists(Path.Combine(dir, "graft-deployment.json"))
            ? (await files.ReadRecordAsync(dir, "graft-deployment.json", cancellationToken).ConfigureAwait(false)).Deserialize<Deployment>() : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftVideoLoraDeploymentStore.ReadDeploymentAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
