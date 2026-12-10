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

        return await RunManagedMediaTrainingAsync(ImageLoraRecipe, "image-lora", model.LocalPath,
            async (job, token) =>
            {
                var staged = new List<object>();
                for (var index = 0; index < samples.Count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var sample = samples[index];
                    var input = await StageMediaInputAsync(workspace, sample.RelativePath, sample.ImageSha256,
                        Path.Combine(job.Inputs, $"image-{index}"), options.MaximumImageBytes, token).ConfigureAwait(false);
                    staged.Add(new { image = input, caption = sample.Caption, evaluation = sample.Evaluation });
                }
                await File.WriteAllTextAsync(job.Configuration, JsonSerializer.Serialize(new
                {
                    resolution = options.Resolution, max_steps = options.MaxSteps, lora_rank = options.LoraRank,
                    learning_rate = options.LearningRate, device = options.Device, seed = options.Seed,
                    maximum_decoded_pixels = options.MaximumDecodedPixels, verification_steps = options.VerificationSteps,
                    guidance_scale = options.GuidanceScale, base_model = model.LocalPath, output_dir = job.Output, samples = staged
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
                    AttemptId = job.Id, Recipe = ImageLoraRecipe, ApplicationRevision = typeof(ModelTrainingService).Assembly
                        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    Model = model.ModelId, model.InstallationId, model.Revision, BaseFiles = baseFiles, Inputs = inputReceipts,
                    ConfigurationSha256 = configHash, TrainerSha256 = trainerHash, WorkerSha256 = workerHash,
                    Adapter = new CheckpointFileReceipt(Path.GetFileName(adapterFile), adapterHash),
                    Renders = renders, Training = trained, IndependentVerification = verified, Assessment = "QualityUnqualified"
                });
                await File.WriteAllTextAsync(Path.Combine(job.Folder, "provenance.json"), receipt, token).ConfigureAwait(false);
                return JsonSerializer.Serialize(new
                {
                    attemptId = job.Id, status = "media_adapter_render_verified", model.ModelId, model.Revision, adapterPath = adapterFile,
                    adapterSha256 = adapterHash, renders, evidenceFolder = job.Folder, quality = "unqualified"
                });
            }, cancellationToken).ConfigureAwait(false);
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
            imageDeployments.EnsureRegular(model.LocalPath, manifest, expectDirectory: false);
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
                imageDeployments.EnsureRegular(model.LocalPath, folder, expectDirectory: true);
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

}
