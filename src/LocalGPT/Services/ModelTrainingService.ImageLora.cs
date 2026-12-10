using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

public sealed partial class ModelTrainingService
{
    private sealed record ImageLoraOptions(int Resolution, int MaxSteps, int LoraRank, double LearningRate, int Seed,
        string Device, int VerificationSteps, double GuidanceScale, int MaximumSamples, long MaximumImageBytes,
        int MaximumDecodedPixels);

    private sealed record ImageInputReceipt(string ImageSha256, string CaptionSha256, string Family, bool Evaluation);
    private sealed record ImageRenderReceipt(int Seed, CheckpointFileReceipt Base, CheckpointFileReceipt Adapted);
    private string ImageLoraRecipe => "stable-diffusion-unet-lora-v1";

    /// <inheritdoc />
    public async Task<string> TrainImageLoraAsync(ModelTrainingImageLoraRequest request, IChatUploadWorkspaceService uploads,
        bool userConfirmed, CancellationToken cancellationToken = default)
    {
        if (!userConfirmed)
            throw new InvalidOperationException("Approval is required for the exact checkpoint revision and image training samples.");
        ArgumentNullException.ThrowIfNull(request);
        var options = runtimePolicy.GetJson<ImageLoraOptions>("ModelTrainingImageLoraOptionsJson");
        if (options is not { Resolution: >= 64 and <= 1024, MaxSteps: >= 1 and <= 1_000, LoraRank: >= 1 and <= 64,
                LearningRate: > 0 and <= 0.1, Seed: >= 0 and <= int.MaxValue - 32, Device: "auto" or "cpu" or "cuda" or "mps",
                VerificationSteps: >= 1 and <= 60, GuidanceScale: >= 1 and <= 20, MaximumSamples: >= 3 and <= 128,
                MaximumImageBytes: > 0 and <= 64 * 1024 * 1024, MaximumDecodedPixels: > 0 and <= 64 * 1024 * 1024 }
            || options.Resolution % 8 != 0)
            throw new InvalidOperationException("ModelTrainingImageLoraOptionsJson is outside the maintained image training bounds.");

        var model = runtime.GetInstalledModels().SingleOrDefault(item =>
            string.Equals(item.InstallationId, request.CheckpointInstallationId, StringComparison.OrdinalIgnoreCase));
        if (model is null || !string.Equals(model.Revision, request.CheckpointRevision, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The selected checkpoint installation or its exact revision is unavailable.");
        if (GetImageLoraCheckpointProblem(model) is { } problem)
            throw new InvalidOperationException(problem);

        var workspace = uploads.ResolveWorkspacePath(request.WorkspaceName)
            ?? throw new InvalidOperationException("The reviewed image upload workspace is unavailable.");
        var samples = request.Samples;
        if (samples is null || samples.Count < 3 || samples.Count > options.MaximumSamples ||
            samples.Any(sample => sample is null || string.IsNullOrWhiteSpace(sample.RelativePath)
                || sample.RelativePath.Length > 512 || !IsHexDigest(sample.ImageSha256, 64)
                || string.IsNullOrWhiteSpace(sample.Caption) || sample.Caption.Length > 500
                || string.IsNullOrWhiteSpace(sample.Family) || sample.Family.Length > 100)
            || samples.Count(sample => !sample.Evaluation) < 2 || samples.Count(sample => sample.Evaluation) is < 1 or > 16)
            throw new InvalidOperationException("Provide at least two training pairs and one to sixteen held-out image pairs within the configured limits.");

        if (samples.Count(sample => !sample.Evaluation) > options.MaxSteps)
            throw new InvalidOperationException("The optimizer step budget must cover every approved training pair.");
        var inputReceipts = samples.Select(sample => new ImageInputReceipt(sample.ImageSha256.ToUpperInvariant(),
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sample.Caption.Normalize().Trim().ToUpperInvariant()))),
            sample.Family.Normalize().Trim(), sample.Evaluation)).ToArray();
        if (inputReceipts.Select(sample => sample.ImageSha256).Distinct(StringComparer.Ordinal).Count() != samples.Count ||
            inputReceipts.GroupBy(sample => sample.CaptionSha256).Any(group => group.Select(sample => sample.Evaluation).Distinct().Count() > 1) ||
            inputReceipts.GroupBy(sample => sample.Family, StringComparer.OrdinalIgnoreCase).Any(group => group.Select(sample => sample.Evaluation).Distinct().Count() > 1))
            throw new InvalidOperationException("Images must be distinct, and image caption and family boundaries must keep training and held-out pairs separate.");

        var root = ResolveTrainingRoot();
        var userRoot = Path.GetFullPath(paths.GetLayout().UserDataRoot);
        if (!platform.IsSameOrDescendantPath(userRoot, root) || platform.PathsEqual(userRoot, root)
            || platform.IsSameOrDescendantPath(root, model.LocalPath) || platform.IsSameOrDescendantPath(model.LocalPath, root))
            throw new InvalidOperationException("Training requires a private job root separate from the model installation.");
        var attemptId = Guid.NewGuid();
        var attempt = Path.Combine(root, $"image-lora-{attemptId:N}", "attempts", attemptId.ToString("N"));
        Directory.CreateDirectory(root);
        EnsureRegularMediaPath(userRoot, root, expectDirectory: true);
        Directory.CreateDirectory(attempt);
        var ownerId = Guid.NewGuid();
        using var ownerLease = new FileStream(Path.Combine(attempt, $"owner-{ownerId:N}.lock"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None);
        var submittedAtUtc = DateTime.UtcNow;
        DateTime? startedAtUtc = null;
        int? trainerExitCode = null;
        var statePath = Path.Combine(attempt, "attempt.json");
        var output = Path.Combine(attempt, "output");
        var inputs = Path.Combine(attempt, "inputs");
        var configPath = Path.Combine(attempt, "image-lora-config.json");
        Directory.CreateDirectory(inputs);

        async Task WriteStateAsync(string status)
        {
            var temporary = statePath + ".tmp";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(new
            {
                attemptId, ownerId, status, submittedAtUtc, startedAtUtc, updatedAtUtc = DateTime.UtcNow,
                trainerExitCode, trainingKind = ImageLoraRecipe
            }), CancellationToken.None).ConfigureAwait(false);
            File.Move(temporary, statePath, overwrite: true);
        }

        await WriteStateAsync("queued").ConfigureAwait(false);
        try
        {
            var staged = new List<object>();
            for (var index = 0; index < samples.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sample = samples[index];
                var input = await StageImageInputAsync(workspace, sample, inputs, index, options.MaximumImageBytes,
                    cancellationToken).ConfigureAwait(false);
                staged.Add(new { image = input, caption = sample.Caption, evaluation = sample.Evaluation });
            }
            await File.WriteAllTextAsync(configPath, JsonSerializer.Serialize(new
            {
                resolution = options.Resolution, max_steps = options.MaxSteps, lora_rank = options.LoraRank,
                learning_rate = options.LearningRate, device = options.Device, seed = options.Seed,
                maximum_decoded_pixels = options.MaximumDecodedPixels, verification_steps = options.VerificationSteps,
                guidance_scale = options.GuidanceScale, base_model = model.LocalPath, output_dir = output, samples = staged
            }), cancellationToken).ConfigureAwait(false);
            return await pythonJobs.RunPackagedTrainingAsync(async (report, token) =>
            {
                startedAtUtc = DateTime.UtcNow;
                await WriteStateAsync("running").ConfigureAwait(false);
                var trainer = ResolveTrainerScript();
                var worker = Path.Combine(Path.GetDirectoryName(trainer)!, "localgpt_image_lora.py");
                var trainerHash = await HashTrainingFileAsync(trainer, token).ConfigureAwait(false);
                var workerHash = await HashTrainingFileAsync(worker, token).ConfigureAwait(false);
                var configHash = await HashTrainingFileAsync(configPath, token).ConfigureAwait(false);
                var baseFiles = await InspectImageCheckpointAsync(model.LocalPath, token).ConfigureAwait(false);
                var timeout = TimeSpan.FromSeconds(runtimePolicy.GetInt("ModelTrainingTrainTimeoutSeconds"));
                var training = await RunTrainerAsync(["train-image-lora", configPath], timeout,
                    "ModelTrainingTrainTimeoutSeconds", token, report, offline: true).ConfigureAwait(false);
                trainerExitCode = training.ExitCode;
                var trained = JsonNode.Parse(ParseTrainerResult("image LoRA training", training.ExitCode, training.LastLine))!.AsObject();
                if (trained["status"]?.GetValue<string>() != "media_adapter_saved" || trained["observed_steps"]?.GetValue<int>() != options.MaxSteps)
                    throw new InvalidOperationException("The trained image adapter and optimizer step count could not be verified.");

                var adapterFile = Path.Combine(output, "pytorch_lora_weights.safetensors");
                EnsureRegularMediaPath(output, adapterFile, expectDirectory: false);
                var adapterHash = await HashTrainingFileAsync(adapterFile, token).ConfigureAwait(false);
                report(new PythonTrainingProgress("Reloading the saved adapter against the pinned checkpoint", null, null));
                var verification = await RunTrainerAsync(["verify-image-lora", configPath], timeout,
                    "ModelTrainingTrainTimeoutSeconds", token, offline: true).ConfigureAwait(false);
                var verified = JsonNode.Parse(ParseTrainerResult("image LoRA reload", verification.ExitCode, verification.LastLine))!.AsObject();
                if (verified["status"]?.GetValue<string>() != "media_adapter_render_verified" ||
                    !string.Equals(verified["adapter_sha256"]?.GetValue<string>(), adapterHash, StringComparison.OrdinalIgnoreCase) ||
                    verified["comparisons"] is not JsonArray comparisons || comparisons.Count != inputReceipts.Count(item => item.Evaluation) ||
                    !JsonNode.DeepEquals(trained["runtime"], verified["runtime"]))
                    throw new InvalidOperationException("The independent Stable Diffusion reload did not return matching adapter and runtime verification.");

                var renders = new List<ImageRenderReceipt>();
                for (var index = 0; index < comparisons.Count; index++)
                {
                    var baseline = $"base-{index + 1}.png";
                    var adapted = $"adapted-{index + 1}.png";
                    var baselinePath = Path.Combine(output, baseline);
                    var adaptedPath = Path.Combine(output, adapted);
                    EnsureRegularMediaPath(output, baselinePath, expectDirectory: false);
                    EnsureRegularMediaPath(output, adaptedPath, expectDirectory: false);
                    renders.Add(new(options.Seed + index, new(baseline, await HashTrainingFileAsync(baselinePath, token).ConfigureAwait(false)),
                        new(adapted, await HashTrainingFileAsync(adaptedPath, token).ConfigureAwait(false))));
                }

                if (!baseFiles.SequenceEqual(await InspectImageCheckpointAsync(model.LocalPath, token).ConfigureAwait(false))
                    || adapterHash != await HashTrainingFileAsync(adapterFile, token).ConfigureAwait(false)
                    || configHash != await HashTrainingFileAsync(configPath, token).ConfigureAwait(false)
                    || trainerHash != await HashTrainingFileAsync(trainer, token).ConfigureAwait(false)
                    || workerHash != await HashTrainingFileAsync(worker, token).ConfigureAwait(false))
                    throw new InvalidOperationException("Training inputs, worker, or adapter changed during the attempt.");

                var receipt = JsonSerializer.Serialize(new
                {
                    AttemptId = attemptId, Recipe = ImageLoraRecipe, ApplicationRevision = typeof(ModelTrainingService).Assembly
                        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    Model = model.ModelId, model.InstallationId, model.Revision, BaseFiles = baseFiles, Inputs = inputReceipts,
                    ConfigurationSha256 = configHash, TrainerSha256 = trainerHash, WorkerSha256 = workerHash,
                    Adapter = new CheckpointFileReceipt(Path.GetFileName(adapterFile), adapterHash),
                    Renders = renders, Training = trained, IndependentVerification = verified, Assessment = "QualityUnqualified"
                });
                await File.WriteAllTextAsync(Path.Combine(attempt, "provenance.json"), receipt, token).ConfigureAwait(false);
                await WriteStateAsync("completed").ConfigureAwait(false);
                return JsonSerializer.Serialize(new
                {
                    attemptId, status = "media_adapter_render_verified", model.ModelId, model.Revision, adapterPath = adapterFile,
                    adapterSha256 = adapterHash, renders, evidenceFolder = attempt, quality = "unqualified"
                });
            }, cancellationToken, attemptId).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            try
            {
                await WriteStateAsync(exception is OperationCanceledException ? "cancelled" : "failed").ConfigureAwait(false);
            }
            catch (Exception stateException)
            {
                logger.LogWarning("Could not save terminal image training attempt {AttemptId} ({ErrorType}).",
                    attemptId, stateException.GetType().Name);
            }
            throw;
        }
        finally
        {
            // Approved captions and image copies are private worker inputs. Persist their digests and evidence.
            foreach (var path in new[] { inputs, configPath })
            {
                try
                {
                    if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                    else File.Delete(path);
                }
                catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning("Could not clear private training inputs for attempt {AttemptId}.", attemptId);
                }
            }
        }
    }

    private string? GetImageLoraCheckpointProblem(LocalAiModelInstallation model)
    {
        if (model.TrustRemoteCode || !string.Equals(model.SourceProvider, "Hugging Face Hub", StringComparison.Ordinal))
            return "Image LoRA currently requires a local Hugging Face snapshot with remote code disabled.";
        if (!IsHexDigest(model.Revision, 40))
            return "Install the exact Hugging Face commit revision to pin this image training checkpoint.";
        try
        {
            var manifest = Path.Combine(model.LocalPath, "model_index.json");
            EnsureRegularMediaPath(model.LocalPath, manifest, expectDirectory: false);
            var file = new FileInfo(manifest);
            if (file.Length is <= 0 or > 65_536) return "The pipeline manifest is outside the supported metadata bounds.";
            using var index = JsonDocument.Parse(File.ReadAllText(manifest));
            var declaration = index.RootElement;
            if (declaration.ValueKind != JsonValueKind.Object || !declaration.TryGetProperty("_class_name", out var pipeline) ||
                pipeline.ValueKind != JsonValueKind.String || pipeline.GetString() != "StableDiffusionPipeline" ||
                !ImageLoraComponent(declaration, "unet", "diffusers", "UNet2DConditionModel") ||
                !ImageLoraComponent(declaration, "vae", "diffusers", "AutoencoderKL") ||
                !ImageLoraComponent(declaration, "text_encoder", "transformers", "CLIPTextModel") ||
                !ImageLoraComponent(declaration, "tokenizer", "transformers", "CLIPTokenizer"))
                return "The installed pipeline is outside the supported Stable Diffusion conditional UNet image training architecture.";
            foreach (var name in new[] { "unet", "vae", "text_encoder" })
            {
                var folder = Path.Combine(model.LocalPath, name);
                EnsureRegularMediaPath(model.LocalPath, folder, expectDirectory: true);
                if (!Directory.EnumerateFiles(folder, "*.safetensors").Any())
                    return "The pipeline requires safe local weights for the UNet, VAE and text encoder.";
            }
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return "The required local pipeline metadata or safe weights could not be read.";
        }
    }

    private bool ImageLoraComponent(JsonElement declaration, string name, string library, string type) =>
        declaration.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Array && item.GetArrayLength() == 2 &&
        item[0].ValueKind == JsonValueKind.String && item[0].GetString() == library &&
        item[1].ValueKind == JsonValueKind.String && item[1].GetString() == type;

    private bool IsHexDigest(string? hash, int length) =>
        hash?.Length == length && hash.All(Uri.IsHexDigit);

    private void EnsureRegularMediaPath(string root, string path, bool expectDirectory)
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

    private async Task<string> StageImageInputAsync(string workspace, ModelTrainingImageLoraSample sample, string inputs,
        int index, long maximumBytes, CancellationToken cancellationToken)
    {
        if (Path.IsPathRooted(sample.RelativePath) || sample.RelativePath.Contains('\\') ||
            sample.RelativePath.Split('/').Any(piece => piece is "" or "." or ".."))
            throw new InvalidOperationException("Approved images require a workspace-relative file path.");
        var source = Path.GetFullPath(Path.Combine(workspace, sample.RelativePath));
        EnsureRegularMediaPath(workspace, source, expectDirectory: false);
        var length = new FileInfo(source).Length;
        if (length <= 0 || length > maximumBytes)
            throw new InvalidOperationException("An approved image falls outside the configured upload size.");
        var destination = Path.Combine(inputs, $"image-{index}");
        await using (var read = File.OpenRead(source))
        await using (var write = File.Create(destination))
        {
            var buffer = new byte[65536];
            var remaining = maximumBytes;
            while (await read.ReadAsync(buffer, cancellationToken).ConfigureAwait(false) is var count && count != 0)
            {
                remaining -= count;
                if (remaining < 0) throw new InvalidOperationException("An approved image grew beyond the configured upload size.");
                await write.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
            }
        }
        if (!string.Equals(await HashTrainingFileAsync(destination, cancellationToken).ConfigureAwait(false),
            sample.ImageSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The bytes of an approved image changed before training.");
        return destination;
    }

    private async Task<IReadOnlyList<CheckpointFileReceipt>> InspectImageCheckpointAsync(string root, CancellationToken cancellationToken)
    {
        var manifest = Path.Combine(root, "model_index.json");
        var candidates = new List<string> { manifest };
        foreach (var component in new[] { "unet", "vae", "text_encoder", "tokenizer", "scheduler", "feature_extractor", "safety_checker" })
        {
            var folder = Path.Combine(root, component);
            if (!Directory.Exists(folder)) continue;
            EnsureRegularMediaPath(root, folder, expectDirectory: true);
            candidates.AddRange(Directory.EnumerateFiles(folder).Where(file => Path.GetExtension(file) is ".json" or ".txt" or ".safetensors"));
        }
        var receipts = new List<CheckpointFileReceipt>();
        foreach (var file in candidates.OrderBy(file => file, StringComparer.Ordinal))
        {
            EnsureRegularMediaPath(root, file, expectDirectory: false);
            receipts.Add(new(Path.GetRelativePath(root, file).Replace('\\', '/'),
                await HashTrainingFileAsync(file, cancellationToken).ConfigureAwait(false)));
        }
        return receipts;
    }
}
