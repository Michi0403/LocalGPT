using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Configures and runs image adapter training.</summary>
public sealed partial class ModelTrainingService
{
    private sealed record ImageLoraOptions(int Resolution, int MaxSteps, int LoraRank, double LearningRate, int Seed,
        string Device, int VerificationSteps, double GuidanceScale, int MaximumSamples, long MaximumImageBytes,
        int MaximumDecodedPixels, double ImageGuidanceScale = 1.5, int EditCpuThreads = 1);

    private sealed record ImageRecipeSample(string RelativePath, string ImageSha256, string Caption, string Family,
        bool Evaluation, string? TargetPath = null, string? TargetSha256 = null);
    private sealed record ImageInputReceipt(string ImageSha256, string CaptionSha256, string Family, bool Evaluation,
        string? TargetSha256 = null);
    private sealed record ImageRenderReceipt(int Seed, CheckpointFileReceipt Base, CheckpointFileReceipt Adapted);
    private string ImageLoraRecipe => "stable-diffusion-unet-lora-v1";
    private string ImageEditLoraRecipe => "instruct-pix2pix-unet-lora-v1";

    /// <inheritdoc />
    public Task<string> TrainImageLoraAsync(ModelTrainingImageLoraRequest request, IChatUploadWorkspaceService uploads,
        bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!userConfirmed)
                throw new InvalidOperationException("Approval is required for the exact checkpoint revision and image training samples.");
            ArgumentNullException.ThrowIfNull(request);
            var samples = request.Samples?.Select(sample => sample is null ? null! : new ImageRecipeSample(sample.RelativePath,
                sample.ImageSha256, sample.Caption, sample.Family, sample.Evaluation)).ToArray();
            return TrainImageRecipeAsync(request.CheckpointInstallationId, request.CheckpointRevision, request.WorkspaceName,
                samples, uploads, editing: false, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.TrainImageLoraAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public Task<string> TrainImageEditLoraAsync(ModelTrainingImageEditLoraRequest request, IChatUploadWorkspaceService uploads,
        bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!userConfirmed)
                throw new InvalidOperationException("Approval is required for the exact checkpoint and paired edit training samples.");
            ArgumentNullException.ThrowIfNull(request);
            var samples = request.Samples?.Select(sample => sample is null ? null! : new ImageRecipeSample(sample.SourceRelativePath,
                sample.SourceSha256, sample.Instruction, sample.Family, sample.Evaluation, sample.TargetRelativePath, sample.TargetSha256)).ToArray();
            return TrainImageRecipeAsync(request.CheckpointInstallationId, request.CheckpointRevision, request.WorkspaceName,
                samples, uploads, editing: true, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.TrainImageEditLoraAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string> TrainImageRecipeAsync(string installationId, string revision, string workspaceName,
        IReadOnlyList<ImageRecipeSample>? samples, IChatUploadWorkspaceService uploads, bool editing, CancellationToken cancellationToken)
    {
        try
        {
            var options = runtimePolicy.GetJson<ImageLoraOptions>("ModelTrainingImageLoraOptionsJson");
            if (options is not { Resolution: >= 64 and <= 1024, MaxSteps: >= 1 and <= 1_000, LoraRank: >= 1 and <= 64,
                    LearningRate: > 0 and <= 0.1, Seed: >= 0 and <= int.MaxValue - 32, Device: "auto" or "cpu" or "cuda" or "mps",
                    VerificationSteps: >= 1 and <= 60, GuidanceScale: >= 1 and <= 20, MaximumSamples: >= 3 and <= 128,
                    MaximumImageBytes: > 0 and <= 64 * 1024 * 1024, MaximumDecodedPixels: > 0 and <= 64 * 1024 * 1024 }
                || options.Resolution % 8 != 0
                || (editing && (options.ImageGuidanceScale is < 1 or > 3 || options.EditCpuThreads is < 1 or > 8)))
                throw new InvalidOperationException("ModelTrainingImageLoraOptionsJson is outside the maintained image training bounds.");

            var model = runtime.GetInstalledModels().SingleOrDefault(item =>
                string.Equals(item.InstallationId, installationId, StringComparison.OrdinalIgnoreCase));
            if (model is null || !string.Equals(model.Revision, revision, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The selected checkpoint installation or its exact revision is unavailable.");
            if (GetImageLoraCheckpointProblem(model, editing) is { } problem)
                throw new InvalidOperationException(problem);

            var workspace = uploads.ResolveWorkspacePath(workspaceName)
                ?? throw new InvalidOperationException("The reviewed image upload workspace is unavailable.");
            if (samples is null || samples.Count < 3 || samples.Count > options.MaximumSamples ||
                samples.Any(sample => sample is null || string.IsNullOrWhiteSpace(sample.RelativePath)
                    || sample.RelativePath.Length > 512 || !IsHexDigest(sample.ImageSha256, 64)
                    || string.IsNullOrWhiteSpace(sample.Caption) || sample.Caption.Length > 500
                    || string.IsNullOrWhiteSpace(sample.Family) || sample.Family.Length > 100
                    || (editing && (string.IsNullOrWhiteSpace(sample.TargetPath) || sample.TargetPath.Length > 512
                        || !IsHexDigest(sample.TargetSha256, 64))))
                || samples.Count(sample => !sample.Evaluation) < 2 || samples.Count(sample => sample.Evaluation) is < 1 or > 16)
                throw new InvalidOperationException("Provide at least two training pairs and one to sixteen held-out image pairs within the configured limits.");

            if (samples.Count(sample => !sample.Evaluation) > options.MaxSteps)
                throw new InvalidOperationException("The optimizer step budget must cover every approved training pair.");
            string DigestInstruction(string instruction) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(instruction)));
            var inputReceipts = samples.Select(sample => new ImageInputReceipt(sample.ImageSha256.ToUpperInvariant(),
                DigestInstruction(editing ? sample.Caption.Trim() : sample.Caption.Normalize().Trim().ToUpperInvariant()),
                sample.Family.Normalize().Trim(), sample.Evaluation, sample.TargetSha256?.ToUpperInvariant())).ToArray();
            if (inputReceipts.SelectMany(sample => sample.TargetSha256 is null ? [sample.ImageSha256] : new[] { sample.ImageSha256, sample.TargetSha256 })
                    .Distinct(StringComparer.Ordinal).Count() != samples.Count * (editing ? 2 : 1)
                || samples.GroupBy(sample => sample.Caption.Normalize().Trim(), StringComparer.OrdinalIgnoreCase)
                    .Any(group => group.Select(sample => sample.Evaluation).Distinct().Count() > 1)
                || inputReceipts.GroupBy(sample => sample.Family, StringComparer.OrdinalIgnoreCase).Any(group => group.Select(sample => sample.Evaluation).Distinct().Count() > 1))
                throw new InvalidOperationException("Images must be distinct, and image instruction and family boundaries must keep training and held-out pairs separate.");
            var recipe = editing ? ImageEditLoraRecipe : ImageLoraRecipe;
            var resultStatus = editing ? "media_adapter_edit_verified" : "media_adapter_render_verified";

            return await RunManagedMediaTrainingAsync(recipe, editing ? "image-edit-lora" : "image-lora", model.LocalPath,
                async (job, token) =>
                {
                    var staged = new List<object>();
                    for (var index = 0; index < samples.Count; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        var sample = samples[index];
                        var input = await StageMediaInputAsync(workspace, sample.RelativePath, sample.ImageSha256,
                            Path.Combine(job.Inputs, $"image-{index}"), options.MaximumImageBytes, token).ConfigureAwait(false);
                        var target = editing ? await StageMediaInputAsync(workspace, sample.TargetPath!, sample.TargetSha256!,
                            Path.Combine(job.Inputs, $"target-{index}"), options.MaximumImageBytes, token).ConfigureAwait(false) : null;
                        staged.Add(new { image = input, target, caption = editing ? sample.Caption.Trim() : sample.Caption, evaluation = sample.Evaluation });
                    }
                    await File.WriteAllTextAsync(job.Configuration, JsonSerializer.Serialize(new
                    {
                        recipe, resolution = options.Resolution, max_steps = options.MaxSteps, lora_rank = options.LoraRank,
                        learning_rate = options.LearningRate, device = editing ? "cpu" : options.Device, seed = options.Seed,
                        maximum_decoded_pixels = options.MaximumDecodedPixels, verification_steps = options.VerificationSteps,
                        guidance_scale = options.GuidanceScale, image_guidance_scale = options.ImageGuidanceScale,
                        cpu_threads = options.EditCpuThreads, base_model = model.LocalPath, output_dir = job.Output, samples = staged
                    }), token).ConfigureAwait(false);
                },
                async (job, report, token) =>
                {
                    var trainer = ResolveTrainerScript();
                    var worker = Path.Combine(Path.GetDirectoryName(trainer)!, "localgpt_image_lora.py");
                    var trainerHash = await HashTrainingFileAsync(trainer, token).ConfigureAwait(false);
                    var workerHash = await HashTrainingFileAsync(worker, token).ConfigureAwait(false);
                    var configHash = await HashTrainingFileAsync(job.Configuration, token).ConfigureAwait(false);
                    var baseFiles = await imageDeployments.InspectCheckpointAsync(model.LocalPath, token).ConfigureAwait(false);
                    var timeout = TimeSpan.FromSeconds(runtimePolicy.GetInt("ModelTrainingTrainTimeoutSeconds"));
                    var training = await RunTrainerAsync(["train-image-lora", job.Configuration], timeout,
                        "ModelTrainingTrainTimeoutSeconds", token, report, offline: true).ConfigureAwait(false);
                    job.TrainerExitCode = training.ExitCode;
                    var trained = JsonNode.Parse(ParseTrainerResult("image LoRA training", training.ExitCode, training.LastLine))!.AsObject();
                    if (trained["status"]?.GetValue<string>() != "media_adapter_saved" || trained["observed_steps"]?.GetValue<int>() != options.MaxSteps)
                        throw new InvalidOperationException("The trained image adapter and optimizer step count could not be verified.");

                    var adapterFile = Path.Combine(job.Output, "pytorch_lora_weights.safetensors");
                    imageDeployments.EnsureRegular(job.Output, adapterFile, expectDirectory: false);
                    var adapterHash = await HashTrainingFileAsync(adapterFile, token).ConfigureAwait(false);
                    report(new PythonTrainingProgress("Reloading the saved adapter against the pinned checkpoint", null, null));
                    var verification = await RunTrainerAsync(["verify-image-lora", job.Configuration], timeout,
                        "ModelTrainingTrainTimeoutSeconds", token, offline: true).ConfigureAwait(false);
                    var verified = JsonNode.Parse(ParseTrainerResult("image LoRA reload", verification.ExitCode, verification.LastLine))!.AsObject();
                    if (verified["status"]?.GetValue<string>() != resultStatus ||
                        !string.Equals(verified["adapter_sha256"]?.GetValue<string>(), adapterHash, StringComparison.OrdinalIgnoreCase) ||
                        verified["comparisons"] is not JsonArray comparisons || comparisons.Count != inputReceipts.Count(item => item.Evaluation) ||
                        !JsonNode.DeepEquals(trained["runtime"], verified["runtime"]))
                        throw new InvalidOperationException("The independent Stable Diffusion reload did not return matching adapter and runtime verification.");

                    var renders = new List<ImageRenderReceipt>();
                    for (var index = 0; index < comparisons.Count; index++)
                    {
                        var baseline = $"base-{index + 1}.png";
                        var adapted = $"adapted-{index + 1}.png";
                        var baselinePath = Path.Combine(job.Output, baseline);
                        var adaptedPath = Path.Combine(job.Output, adapted);
                        imageDeployments.EnsureRegular(job.Output, baselinePath, expectDirectory: false);
                        imageDeployments.EnsureRegular(job.Output, adaptedPath, expectDirectory: false);
                        renders.Add(new(options.Seed + index, new(baseline, await HashTrainingFileAsync(baselinePath, token).ConfigureAwait(false)),
                            new(adapted, await HashTrainingFileAsync(adaptedPath, token).ConfigureAwait(false))));
                    }

                    if (!baseFiles.SequenceEqual(await imageDeployments.InspectCheckpointAsync(model.LocalPath, token).ConfigureAwait(false))
                        || adapterHash != await HashTrainingFileAsync(adapterFile, token).ConfigureAwait(false)
                        || configHash != await HashTrainingFileAsync(job.Configuration, token).ConfigureAwait(false)
                        || trainerHash != await HashTrainingFileAsync(trainer, token).ConfigureAwait(false)
                        || workerHash != await HashTrainingFileAsync(worker, token).ConfigureAwait(false))
                        throw new InvalidOperationException("Training inputs, worker, or adapter changed during the attempt.");

                    var receipt = JsonSerializer.Serialize(new
                    {
                        AttemptId = job.Id, Recipe = recipe, ApplicationRevision = typeof(ModelTrainingService).Assembly
                            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                        Model = model.ModelId, model.InstallationId, model.Revision, BaseFiles = baseFiles, Inputs = inputReceipts,
                        ConfigurationSha256 = configHash, TrainerSha256 = trainerHash, WorkerSha256 = workerHash,
                        Adapter = new CheckpointFileReceipt(Path.GetFileName(adapterFile), adapterHash),
                        Renders = renders, Training = trained, IndependentVerification = verified, Assessment = "QualityUnqualified",
                        EditPolicy = editing ? new { options.Resolution, Steps = options.VerificationSteps, options.GuidanceScale, options.ImageGuidanceScale } : null
                    });
                    await File.WriteAllTextAsync(Path.Combine(job.Folder, "provenance.json"), receipt, token).ConfigureAwait(false);
                    return JsonSerializer.Serialize(new
                    {
                        attemptId = job.Id, status = resultStatus, model.ModelId, model.Revision, adapterPath = adapterFile,
                        adapterSha256 = adapterHash, heldOut = editing ? inputReceipts.Where(item => item.Evaluation).ToArray() : null,
                        renders, evidenceFolder = job.Folder, quality = "unqualified"
                    });
                }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.TrainImageRecipeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? GetImageLoraCheckpointProblem(LocalAiModelInstallation model, bool editing = false)
    {
        try
        {
            if (model.TrustRemoteCode || !string.Equals(model.SourceProvider, "Hugging Face Hub", StringComparison.Ordinal))
                return "Image LoRA currently requires a local Hugging Face snapshot with remote code disabled.";
            if (editing && !model.Capabilities.Contains(LocalAiCapability.ImageEditing))
                return "Install the pinned checkpoint for its ImageEditing capability before training an edit adapter.";
            if (!IsHexDigest(model.Revision, 40))
                return "Install the exact Hugging Face commit revision to pin this image training checkpoint.";
            try
            {
                var manifest = Path.Combine(model.LocalPath, "model_index.json");
                imageDeployments.EnsureRegular(model.LocalPath, manifest, expectDirectory: false);
                var file = new FileInfo(manifest);
                if (file.Length is <= 0 or > 65_536) return "The pipeline manifest is outside the supported metadata bounds.";
                using var index = JsonDocument.Parse(File.ReadAllText(manifest));
                var declaration = index.RootElement;
                if (declaration.ValueKind != JsonValueKind.Object || !declaration.TryGetProperty("_class_name", out var pipeline) ||
                    pipeline.ValueKind != JsonValueKind.String || pipeline.GetString() != (editing ? "StableDiffusionInstructPix2PixPipeline" : "StableDiffusionPipeline") ||
                    !ImageLoraComponent(declaration, "unet", "diffusers", "UNet2DConditionModel") ||
                    !ImageLoraComponent(declaration, "vae", "diffusers", "AutoencoderKL") ||
                    !ImageLoraComponent(declaration, "text_encoder", "transformers", "CLIPTextModel") ||
                    !ImageLoraComponent(declaration, "tokenizer", "transformers", "CLIPTokenizer"))
                    return "The installed pipeline is outside the supported conditional UNet architecture for this image training recipe.";
                foreach (var name in new[] { "unet", "vae", "text_encoder" })
                {
                    var folder = Path.Combine(model.LocalPath, name);
                    imageDeployments.EnsureRegular(model.LocalPath, folder, expectDirectory: true);
                    if (!Directory.EnumerateFiles(folder, "*.safetensors").Any())
                        return "The pipeline requires safe local weights for the UNet, VAE and text encoder.";
                }
                if (editing)
                {
                    var unetPath = Path.Combine(model.LocalPath, "unet", "config.json");
                    var vaePath = Path.Combine(model.LocalPath, "vae", "config.json");
                    imageDeployments.EnsureRegular(model.LocalPath, unetPath, expectDirectory: false);
                    imageDeployments.EnsureRegular(model.LocalPath, vaePath, expectDirectory: false);
                    if (new FileInfo(unetPath).Length is <= 0 or > 65_536 || new FileInfo(vaePath).Length is <= 0 or > 65_536)
                        return "The edit checkpoint configuration is outside its supported size bounds.";
                    using var unet = JsonDocument.Parse(File.ReadAllText(unetPath));
                    using var vae = JsonDocument.Parse(File.ReadAllText(vaePath));
                    if (!HasImageChannels(unet.RootElement, "in_channels", 8) || !HasImageChannels(unet.RootElement, "out_channels", 4)
                        || !HasImageChannels(vae.RootElement, "latent_channels", 4))
                        return "InstructPix2Pix requires eight UNet input, four output, and four VAE latent channels.";
                }
                return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                return "The required local pipeline metadata or safe weights could not be read.";
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.GetImageLoraCheckpointProblem failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool HasImageChannels(JsonElement config, string property, int channels)
    {
        try
        {
            return config.ValueKind == JsonValueKind.Object
        && config.TryGetProperty(property, out var item) && item.ValueKind == JsonValueKind.Number
        && item.TryGetInt32(out var count) && count == channels;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.HasImageChannels failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool ImageLoraComponent(JsonElement declaration, string name, string library, string type)
    {
        try
        {
            return declaration.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.Array && item.GetArrayLength() == 2 &&
        item[0].ValueKind == JsonValueKind.String && item[0].GetString() == library &&
        item[1].ValueKind == JsonValueKind.String && item[1].GetString() == type;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ImageLoraComponent failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsHexDigest(string? hash, int length)
    {
        try
        {
            return hash?.Length == length && hash.All(Uri.IsHexDigit);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.IsHexDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

}
