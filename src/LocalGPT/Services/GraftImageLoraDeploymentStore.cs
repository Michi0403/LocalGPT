using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Owns opt-in image adapter serving and verifies the exact trained files before use.</summary>
public sealed class GraftImageLoraDeploymentStore(ILocalGptApplicationPathService paths,
    ILocalGptRuntimePolicyDataService policy, IPlatformRuntimeService platform)
{
    internal sealed record FileDigest(string FileName, string Sha256);
    internal sealed record ServingAdapter(Guid DeploymentId, string AdapterPath, string AdapterSha256, string CheckpointSha256);
    private sealed record Deployment(Guid AttemptId, string CheckpointInstallationId, string CheckpointRevision,
        string AdapterSha256, string CheckpointSha256, bool Active, DateTimeOffset UpdatedAtUtc);

    private readonly SemaphoreSlim mutations = new(1, 1);

    /// <summary>Applies an approved change to the optional adapter route associated with one training attempt.</summary>
    public async Task ChangeAsync(GraftImageLoraDeploymentRequest request, LocalAiModelInstallation? model,
        bool userConfirmed, CancellationToken cancellationToken)
    {
        if (!userConfirmed)
            throw new InvalidOperationException("Deploying or rolling back an image adapter requires human approval.");
        if (request.AttemptId == Guid.Empty || request.AdapterSha256 is not { Length: 64 } || !request.AdapterSha256.All(Uri.IsHexDigit))
            throw new InvalidOperationException("Specify the completed training attempt and exact adapter SHA-256.");
        var selectedSha = request.AdapterSha256.ToUpperInvariant();
        await mutations.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = ResolveAttempt(request.AttemptId);
            var activePath = Path.Combine(directory, "graft-deployment.json");
            var existing = await ReadOptionalDeploymentAsync(directory, activePath, cancellationToken).ConfigureAwait(false);
            Deployment record;
            if (request.Active)
            {
                if (model is null || model.InstallationId != request.CheckpointInstallationId || model.Revision != request.CheckpointRevision)
                    throw new InvalidOperationException("The selected base installation and exact revision must still be registered.");
                var approved = await VerifyAsync(request.AttemptId, model, selectedSha, cancellationToken).ConfigureAwait(false);
                record = new(request.AttemptId, model.InstallationId, model.Revision, selectedSha,
                    approved.CheckpointSha256, true, DateTimeOffset.UtcNow);
            }
            else
            {
                if (existing is null || existing.AttemptId != request.AttemptId || existing.AdapterSha256 != selectedSha ||
                    existing.CheckpointInstallationId != request.CheckpointInstallationId || existing.CheckpointRevision != request.CheckpointRevision)
                    throw new InvalidOperationException("The deployment identity does not match the rollback request.");
                record = existing with { Active = false, UpdatedAtUtc = DateTimeOffset.UtcNow };
            }

            var temporary = Path.Combine(directory, $"graft-deployment-{Guid.NewGuid():N}.tmp");
            try
            {
                await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(record), cancellationToken).ConfigureAwait(false);
                File.Move(temporary, activePath, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
        finally
        {
            mutations.Release();
        }
    }

    internal async Task<ServingAdapter> ResolveActiveAsync(Guid attemptId, LocalAiModelInstallation model, CancellationToken cancellationToken)
    {
        var directory = ResolveAttempt(attemptId);
        var record = await ReadOptionalDeploymentAsync(directory, Path.Combine(directory, "graft-deployment.json"), cancellationToken)
            .ConfigureAwait(false);
        if (record is not { Active: true } || record.AttemptId != attemptId ||
            record.CheckpointInstallationId != model.InstallationId || record.CheckpointRevision != model.Revision)
            throw new InvalidOperationException("The selected image adapter deployment is unavailable for this model revision.");
        var serving = await VerifyAsync(attemptId, model, record.AdapterSha256, cancellationToken).ConfigureAwait(false);
        if (serving.CheckpointSha256 != record.CheckpointSha256)
            throw new InvalidOperationException("The active image adapter checkpoint has changed since approval.");
        return serving;
    }

    private async Task<ServingAdapter> VerifyAsync(Guid attemptId, LocalAiModelInstallation model, string selectedSha,
        CancellationToken cancellationToken)
    {
        if (model.TrustRemoteCode || !model.Capabilities.Contains(LocalAiCapability.ImageGeneration))
            throw new InvalidOperationException("Use an existing verified Stable Diffusion image installation with remote code disabled.");
        var directory = ResolveAttempt(attemptId);
        var attemptState = await ReadRecordAsync(directory, "attempt.json", cancellationToken).ConfigureAwait(false);
        var receipt = await ReadRecordAsync(directory, "provenance.json", cancellationToken).ConfigureAwait(false);
        var output = Path.Combine(directory, "output");
        var adapter = Path.Combine(output, "pytorch_lora_weights.safetensors");
        EnsureRegular(directory, adapter, expectDirectory: false);
        if (attemptState["attemptId"]?.GetValue<Guid>() != attemptId || attemptState["status"]?.GetValue<string>() != "completed" ||
            receipt["AttemptId"]?.GetValue<Guid>() != attemptId || receipt["Recipe"]?.GetValue<string>() != "stable-diffusion-unet-lora-v1" ||
            receipt["InstallationId"]?.GetValue<string>() != model.InstallationId || receipt["Revision"]?.GetValue<string>() != model.Revision ||
            receipt["IndependentVerification"]?["status"]?.GetValue<string>() != "media_adapter_render_verified" ||
            receipt["Adapter"]?["Sha256"]?.GetValue<string>() != selectedSha ||
            await HashAsync(adapter, cancellationToken).ConfigureAwait(false) != selectedSha)
            throw new InvalidOperationException("The selected adapter does not match a completed reload receipt and its exact bytes.");
        var expected = receipt["BaseFiles"]?.Deserialize<FileDigest[]>();
        var actual = await InspectCheckpointAsync(model.LocalPath, cancellationToken).ConfigureAwait(false);
        if (expected is null || !expected.SequenceEqual(actual))
            throw new InvalidOperationException("The selected image checkpoint differs from the base verified during training.");
        var checkpointSha = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(actual)));
        return new(attemptId, adapter, selectedSha, checkpointSha);
    }

    internal async Task<IReadOnlyList<FileDigest>> InspectCheckpointAsync(string root, CancellationToken cancellationToken)
    {
        var candidates = new List<string> { Path.Combine(root, "model_index.json") };
        foreach (var component in new[] { "unet", "vae", "text_encoder", "tokenizer", "scheduler", "feature_extractor", "safety_checker" })
        {
            var folder = Path.Combine(root, component);
            if (!Directory.Exists(folder)) continue;
            EnsureRegular(root, folder, expectDirectory: true);
            candidates.AddRange(Directory.EnumerateFiles(folder).Where(file => Path.GetExtension(file) is ".json" or ".txt" or ".safetensors"));
        }
        var receipts = new List<FileDigest>();
        foreach (var file in candidates.OrderBy(file => file, StringComparer.Ordinal))
        {
            EnsureRegular(root, file, expectDirectory: false);
            receipts.Add(new(Path.GetRelativePath(root, file).Replace('\\', '/'), await HashAsync(file, cancellationToken).ConfigureAwait(false)));
        }
        return receipts;
    }

    private string ResolveAttempt(Guid attemptId) => ResolveAttempt(attemptId, "image-lora");

    internal string ResolveAttempt(Guid attemptId, string family)
    {
        var userRoot = Path.GetFullPath(paths.GetLayout().UserDataRoot);
        var trainingRoot = Path.GetFullPath(Path.Combine(userRoot, policy.GetString("ModelTrainingRootFolderName")));
        if (!platform.IsSameOrDescendantPath(userRoot, trainingRoot) || platform.PathsEqual(userRoot, trainingRoot))
            throw new InvalidOperationException("The configured training root is outside the private application data folder.");
        var attempt = Path.Combine(trainingRoot, $"{family}-{attemptId:N}", "attempts", attemptId.ToString("N"));
        EnsureRegular(userRoot, attempt, expectDirectory: true);
        return attempt;
    }

    private async Task<Deployment?> ReadOptionalDeploymentAsync(string directory, string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path)) return null;
        EnsureRegular(directory, path, expectDirectory: false);
        if (new FileInfo(path).Length is <= 0 or > 16_384)
            throw new InvalidOperationException("The stored GRAFT deployment record is invalid.");
        return JsonSerializer.Deserialize<Deployment>(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false));
    }

    internal async Task<JsonObject> ReadRecordAsync(string directory, string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, name);
        EnsureRegular(directory, path, expectDirectory: false);
        if (new FileInfo(path).Length is <= 0 or > 1_048_576)
            throw new InvalidOperationException("The stored media training evidence record is invalid.");
        return JsonNode.Parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)) as JsonObject
            ?? throw new InvalidOperationException("The media training evidence record is incomplete.");
    }

    internal void EnsureRegular(string root, string path, bool expectDirectory)
    {
        if (!platform.IsSameOrDescendantPath(root, path) || !(expectDirectory ? Directory.Exists(path) : File.Exists(path)))
            throw new InvalidOperationException("An approved media file or directory is outside its expected workspace.");
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            if (File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Image training paths cannot traverse filesystem links.");
            if (platform.PathsEqual(root, current)) return;
        }
        throw new InvalidOperationException("An approved media path left its workspace.");
    }

    internal async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
    }
}
