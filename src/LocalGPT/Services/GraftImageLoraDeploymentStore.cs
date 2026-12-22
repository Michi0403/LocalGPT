using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Owns opt-in image adapter serving and verifies the exact trained files before use.</summary>
public sealed class GraftImageLoraDeploymentStore(ILogger<GraftImageLoraDeploymentStore> diagnosticLogger, ILocalGptApplicationPathService paths,
    ILocalGptRuntimePolicyDataService policy, IPlatformRuntimeService platform)
{
    internal sealed record FileDigest(string FileName, string Sha256);
    internal sealed record EditRenderPolicy(int Resolution, int Steps, double GuidanceScale, double ImageGuidanceScale);
    internal sealed record ServingAdapter(Guid DeploymentId, string AdapterPath, string AdapterSha256, string CheckpointSha256,
        string? SourceSha256 = null, string? InstructionSha256 = null, string? ApprovalPath = null, string? ApprovalSha256 = null,
        IReadOnlyList<FileDigest>? CheckpointFiles = null, EditRenderPolicy? EditPolicy = null, int? EditSeed = null);
    private sealed record Deployment(Guid AttemptId, string CheckpointInstallationId, string CheckpointRevision,
        string AdapterSha256, string CheckpointSha256, bool Active, DateTimeOffset UpdatedAtUtc,
        string? SourceSha256 = null, string? InstructionSha256 = null, EditRenderPolicy? EditPolicy = null, int? EditSeed = null);

    private readonly SemaphoreSlim mutations = new(1, 1);

    /// <summary>Applies an approved change to the optional adapter route associated with one training attempt.</summary>
    public Task ChangeAsync(GraftImageLoraDeploymentRequest request, LocalAiModelInstallation? model,
        bool userConfirmed, CancellationToken cancellationToken)
    {
        try
        {
            return ChangeCoreAsync(request, model, userConfirmed,
            editing: false, null, null, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ChangeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Approves or revokes the exact verified original and instruction for an opt-in edit test.</summary>
    public Task ChangeEditTestAsync(GraftImageEditLoraTestRequest request, LocalAiModelInstallation? model,
        bool userConfirmed, CancellationToken cancellationToken)
    {
        try
        {
            return ChangeCoreAsync(new()
        {
            AttemptId = request.AttemptId, CheckpointInstallationId = request.CheckpointInstallationId,
            CheckpointRevision = request.CheckpointRevision, AdapterSha256 = request.AdapterSha256, Active = request.Active
        }, model, userConfirmed, editing: true, request.HeldOutSourceSha256, request.InstructionSha256, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ChangeEditTestAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task ChangeCoreAsync(GraftImageLoraDeploymentRequest request, LocalAiModelInstallation? model,
        bool userConfirmed, bool editing, string? sourceSha, string? instructionSha, CancellationToken cancellationToken)
    {
        try
        {
            if (!userConfirmed)
                throw new InvalidOperationException("Deploying or rolling back an image adapter requires human approval.");
            if (request.AttemptId == Guid.Empty || request.AdapterSha256 is not { Length: 64 } || !request.AdapterSha256.All(Uri.IsHexDigit))
                throw new InvalidOperationException("Specify the completed training attempt and exact adapter SHA-256.");
            if (editing && (!IsDigest(sourceSha) || !IsDigest(instructionSha)))
                throw new InvalidOperationException("Provide the exact held-out source and instruction SHA-256 for the edit test.");
            sourceSha = sourceSha?.ToUpperInvariant();
            instructionSha = instructionSha?.ToUpperInvariant();
            var selectedSha = request.AdapterSha256.ToUpperInvariant();
            await mutations.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var directory = ResolveAttempt(request.AttemptId, RecipeFamily(editing));
                var activePath = Path.Combine(directory, "graft-deployment.json");
                var (existing, _) = await ReadOptionalDeploymentAsync(directory, activePath, cancellationToken).ConfigureAwait(false);
                Deployment record;
                if (request.Active)
                {
                    if (model is null || model.InstallationId != request.CheckpointInstallationId || model.Revision != request.CheckpointRevision)
                        throw new InvalidOperationException("The selected base installation and exact revision must still be registered.");
                    var approved = await VerifyAsync(request.AttemptId, model, selectedSha, editing, sourceSha, instructionSha, cancellationToken).ConfigureAwait(false);
                    record = new(request.AttemptId, model.InstallationId, model.Revision, selectedSha,
                        approved.CheckpointSha256, true, DateTimeOffset.UtcNow, sourceSha, instructionSha, approved.EditPolicy, approved.EditSeed);
                }
                else
                {
                    if (existing is null || existing.AttemptId != request.AttemptId || existing.AdapterSha256 != selectedSha ||
                        existing.CheckpointInstallationId != request.CheckpointInstallationId || existing.CheckpointRevision != request.CheckpointRevision
                        || existing.SourceSha256 != sourceSha || existing.InstructionSha256 != instructionSha)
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ChangeCoreAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<ServingAdapter> ResolveActiveAsync(Guid attemptId, LocalAiModelInstallation model, CancellationToken cancellationToken)
    {
        try
        {
            return ResolveAsync(attemptId, model, editing: false, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ResolveActiveAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<ServingAdapter> ResolveEditTestAsync(Guid attemptId, LocalAiModelInstallation model, CancellationToken cancellationToken)
    {
        try
        {
            return ResolveAsync(attemptId, model, editing: true, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ResolveEditTestAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ServingAdapter> ResolveAsync(Guid attemptId, LocalAiModelInstallation model, bool editing,
        CancellationToken cancellationToken)
    {
        try
        {
            var directory = ResolveAttempt(attemptId, RecipeFamily(editing));
            var approval = Path.Combine(directory, "graft-deployment.json");
            var (record, approvalSha) = await ReadOptionalDeploymentAsync(directory, approval, cancellationToken).ConfigureAwait(false);
            if (record is not { Active: true } || record.AttemptId != attemptId ||
                record.CheckpointInstallationId != model.InstallationId || record.CheckpointRevision != model.Revision)
                throw new InvalidOperationException("The selected image adapter deployment is unavailable for this model revision.");
            var serving = await VerifyAsync(attemptId, model, record.AdapterSha256, editing, record.SourceSha256,
                record.InstructionSha256, cancellationToken).ConfigureAwait(false);
            if (serving.CheckpointSha256 != record.CheckpointSha256 || serving.EditPolicy != record.EditPolicy || serving.EditSeed != record.EditSeed)
                throw new InvalidOperationException("The active image adapter checkpoint has changed since approval.");
            return editing ? serving with { ApprovalPath = approval, ApprovalSha256 = approvalSha } : serving;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ResolveAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task EnsureEditApprovalUnchangedAsync(ServingAdapter adapter, CancellationToken cancellationToken)
    {
        try
        {
            var directory = ResolveAttempt(adapter.DeploymentId, RecipeFamily(editing: true));
            var (record, digest) = await ReadOptionalDeploymentAsync(directory, adapter.ApprovalPath!, cancellationToken).ConfigureAwait(false);
            if (record is not { Active: true } || digest != adapter.ApprovalSha256)
                throw new InvalidOperationException("The exact held-out edit test was revoked or replaced while running.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.EnsureEditApprovalUnchangedAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ServingAdapter> VerifyAsync(Guid attemptId, LocalAiModelInstallation model, string selectedSha,
        bool editing, string? sourceSha, string? instructionSha, CancellationToken cancellationToken)
    {
        try
        {
            if (model.TrustRemoteCode || !model.Capabilities.Contains(editing ? LocalAiCapability.ImageEditing : LocalAiCapability.ImageGeneration))
                throw new InvalidOperationException("Use an existing verified image installation for this recipe with remote code disabled.");
            var directory = ResolveAttempt(attemptId, RecipeFamily(editing));
            var attemptState = await ReadRecordAsync(directory, "attempt.json", cancellationToken).ConfigureAwait(false);
            var receipt = await ReadRecordAsync(directory, "provenance.json", cancellationToken).ConfigureAwait(false);
            var output = Path.Combine(directory, "output");
            var adapter = Path.Combine(output, "pytorch_lora_weights.safetensors");
            EnsureRegular(directory, adapter, expectDirectory: false);
            if (attemptState["attemptId"]?.GetValue<Guid>() != attemptId || attemptState["status"]?.GetValue<string>() != "completed" ||
                receipt["AttemptId"]?.GetValue<Guid>() != attemptId || receipt["Recipe"]?.GetValue<string>() != (editing ? "instruct-pix2pix-unet-lora-v1" : "stable-diffusion-unet-lora-v1") ||
                receipt["InstallationId"]?.GetValue<string>() != model.InstallationId || receipt["Revision"]?.GetValue<string>() != model.Revision ||
                receipt["IndependentVerification"]?["status"]?.GetValue<string>() != (editing ? "media_adapter_edit_verified" : "media_adapter_render_verified") ||
                receipt["Adapter"]?["Sha256"]?.GetValue<string>() != selectedSha ||
                await HashAsync(adapter, cancellationToken).ConfigureAwait(false) != selectedSha)
                throw new InvalidOperationException("The selected adapter does not match a completed reload receipt and its exact bytes.");
            EditRenderPolicy? editPolicy = null;
            int? editSeed = null;
            if (editing)
            {
                var heldOut = (receipt["Inputs"] as JsonArray)?.Where(pair => pair?["Evaluation"]?.GetValue<bool>() == true).ToArray() ?? [];
                var index = Array.FindIndex(heldOut, pair => pair?["ImageSha256"]?.GetValue<string>() == sourceSha
                    && pair?["CaptionSha256"]?.GetValue<string>() == instructionSha);
                editPolicy = receipt["EditPolicy"]?.Deserialize<EditRenderPolicy>();
                if (!IsDigest(sourceSha) || !IsDigest(instructionSha) || index < 0 || receipt["Renders"] is not JsonArray renders
                    || renders.Count != heldOut.Length || editPolicy is not { Resolution: >= 64 and <= 1024, Steps: >= 1 and <= 60,
                        GuidanceScale: >= 1 and <= 20, ImageGuidanceScale: >= 1 and <= 3 })
                    throw new InvalidOperationException("The exact source and instruction must come from the same independently tested held-out pair.");
                editSeed = renders[index]?["Seed"]?.GetValue<int>()
                    ?? throw new InvalidOperationException("The held-out edit verification has no recorded seed.");
            }
            var expected = receipt["BaseFiles"]?.Deserialize<FileDigest[]>();
            var actual = await InspectCheckpointAsync(model.LocalPath, cancellationToken).ConfigureAwait(false);
            if (expected is null || !expected.SequenceEqual(actual))
                throw new InvalidOperationException("The selected image checkpoint differs from the base verified during training.");
            var checkpointSha = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(actual)));
            return new(attemptId, adapter, selectedSha, checkpointSha, sourceSha, instructionSha, CheckpointFiles: editing ? actual : null, EditPolicy: editPolicy, EditSeed: editSeed);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.VerifyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<IReadOnlyList<FileDigest>> InspectCheckpointAsync(string root, CancellationToken cancellationToken)
    {
        try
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.InspectCheckpointAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string RecipeFamily(bool editing)
    {
        try
        {
            return editing ? "image-edit-lora" : "image-lora";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.RecipeFamily failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsDigest(string? hash)
    {
        try
        {
            return hash is { Length: 64 } && hash.All(Uri.IsHexDigit);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.IsDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string ResolveAttempt(Guid attemptId, string family)
    {
        try
        {
            var userRoot = Path.GetFullPath(paths.GetLayout().UserDataRoot);
            var trainingRoot = Path.GetFullPath(Path.Combine(userRoot, policy.GetString("ModelTrainingRootFolderName")));
            if (!platform.IsSameOrDescendantPath(userRoot, trainingRoot) || platform.PathsEqual(userRoot, trainingRoot))
                throw new InvalidOperationException("The configured training root is outside the private application data folder.");
            var attempt = Path.Combine(trainingRoot, $"{family}-{attemptId:N}", "attempts", attemptId.ToString("N"));
            EnsureRegular(userRoot, attempt, expectDirectory: true);
            return attempt;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ResolveAttempt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<(Deployment? Record, string? Digest)> ReadOptionalDeploymentAsync(string directory, string path, CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(path)) return (null, null);
            EnsureRegular(directory, path, expectDirectory: false);
            if (new FileInfo(path).Length is <= 0 or > 16_384)
                throw new InvalidOperationException("The stored GRAFT deployment record is invalid.");
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (stream.Length is <= 0 or > 16_384)
                throw new InvalidOperationException("The stored GRAFT deployment record is invalid.");
            var bytes = new byte[stream.Length];
            await stream.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            return (JsonSerializer.Deserialize<Deployment>(bytes), Convert.ToHexString(SHA256.HashData(bytes)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ReadOptionalDeploymentAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<JsonObject> ReadRecordAsync(string directory, string name, CancellationToken cancellationToken)
    {
        try
        {
            var path = Path.Combine(directory, name);
            EnsureRegular(directory, path, expectDirectory: false);
            if (new FileInfo(path).Length is <= 0 or > 1_048_576)
                throw new InvalidOperationException("The stored media training evidence record is invalid.");
            return JsonNode.Parse(await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false)) as JsonObject
                ?? throw new InvalidOperationException("The media training evidence record is incomplete.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.ReadRecordAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void EnsureRegular(string root, string path, bool expectDirectory)
    {
        try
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.EnsureRegular failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<string> HashAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftImageLoraDeploymentStore.HashAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
