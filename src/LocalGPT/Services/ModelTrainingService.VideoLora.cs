using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Configures video adapter training for the selected model.</summary>
public sealed partial class ModelTrainingService
{
    private sealed record VideoLoraOptions(int Width, int Height, int Frames, int FramesPerSecond, int MaxSteps, int LoraRank,
        double LearningRate, int Seed, string Device, int VerificationSteps, double GuidanceScale, int MaximumSamples,
        long MaximumClipBytes, int MaximumDecodedPixels);
    private sealed record VideoSampleEvidence(string ClipSha256, string? ConditionSha256, string CaptionSha256, string Family, bool Evaluation);
    private sealed record VideoRenderEvidence(int Seed, CheckpointFileReceipt Base, CheckpointFileReceipt Adapted);

    /// <inheritdoc />
    public async Task<string> TrainVideoLoraAsync(GraftVideoLoraTrainingRequest request, IChatUploadWorkspaceService uploads,
        bool userConfirmed, CancellationToken cancellationToken = default)
    {
        if (!userConfirmed)
            throw new InvalidOperationException("Approval is required for the exact video checkpoint and reviewed training clips.");
        ArgumentNullException.ThrowIfNull(request);
        var deploymentStore = videoDeployments ?? throw new InvalidOperationException("The GRAFT video trainer is not configured.");
        _ = deploymentStore.Capability(request.Mode);
        var imageConditioned = request.Mode == GraftVideoLoraDeploymentStore.Image;
        var options = runtimePolicy.GetJson<VideoLoraOptions>("ModelTrainingVideoLoraOptionsJson");
        if (options is not { Width: >= 16 and <= 1280, Height: >= 16 and <= 960, Frames: >= 5 and <= 49,
                FramesPerSecond: >= 1 and <= 24, MaxSteps: >= 2 and <= 500, LoraRank: >= 1 and <= 64,
                LearningRate: > 0 and <= 0.1, Seed: >= 0 and <= int.MaxValue - 32, Device: "auto" or "cpu" or "cuda" or "mps",
                VerificationSteps: >= 1 and <= 60, GuidanceScale: >= 1 and <= 20, MaximumSamples: >= 3 and <= 32,
                MaximumClipBytes: > 0 and <= 256 * 1024 * 1024, MaximumDecodedPixels: > 0 and <= 32 * 1024 * 1024 }
            || options.Width % 16 != 0 || options.Height % 16 != 0)
            throw new InvalidOperationException("ModelTrainingVideoLoraOptionsJson is outside the maintained video training bounds.");

        var model = runtime.GetInstalledModels().SingleOrDefault(item =>
            string.Equals(item.InstallationId, request.CheckpointInstallationId, StringComparison.OrdinalIgnoreCase));
        if (model is null || !string.Equals(model.Revision, request.CheckpointRevision, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The requested CogVideoX installation and its pinned revision are unavailable.");
        if (deploymentStore.CheckpointProblem(model, request.Mode) is { } problem)
            throw new InvalidOperationException(problem);

        var workspace = uploads.ResolveWorkspacePath(request.WorkspaceName)
            ?? throw new InvalidOperationException("The reviewed video upload workspace is unavailable.");
        var samples = request.Samples;
        if (samples is null || samples.Count < 3 || samples.Count > options.MaximumSamples ||
            samples.Any(sample => sample is null || string.IsNullOrWhiteSpace(sample.ClipPath) ||
                !string.Equals(Path.GetExtension(sample.ClipPath), ".mp4", StringComparison.OrdinalIgnoreCase) ||
                !IsHexDigest(sample.ClipSha256, 64) || string.IsNullOrWhiteSpace(sample.Caption) || sample.Caption.Length > 800 ||
                string.IsNullOrWhiteSpace(sample.Family) || sample.Family.Length > 100 ||
                (imageConditioned
                    ? string.IsNullOrWhiteSpace(sample.ConditionPath) || !IsHexDigest(sample.ConditionSha256, 64)
                    : sample.ConditionPath is not null || sample.ConditionSha256 is not null)) ||
            samples.Count(sample => !sample.Evaluation) < 2 || samples.Count(sample => !sample.Evaluation) > options.MaxSteps ||
            samples.Count(sample => sample.Evaluation) is < 1 or > 8)
            throw new InvalidOperationException("Supply at least two training clips and up to eight held-out clips, with conditioning images only for image-to-video.");
        var evidence = samples.Select(sample => new VideoSampleEvidence(sample.ClipSha256.ToUpperInvariant(),
            sample.ConditionSha256?.ToUpperInvariant(),
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sample.Caption.Normalize().Trim().ToUpperInvariant()))),
            sample.Family.Normalize().Trim(), sample.Evaluation)).ToArray();
        if (evidence.Select(sample => sample.ClipSha256).Distinct(StringComparer.Ordinal).Count() != samples.Count ||
            !VideoSplitsAreIndependent(evidence, sample => sample.CaptionSha256) ||
            !VideoSplitsAreIndependent(evidence, sample => sample.ConditionSha256) ||
            !VideoSplitsAreIndependent(evidence, sample => sample.Family))
            throw new InvalidOperationException("Approved clips must be distinct and captions, conditioning images and families must respect independent splits.");

        var root = ResolveTrainingRoot();
        var userRoot = Path.GetFullPath(paths.GetLayout().UserDataRoot);
        if (!platform.IsSameOrDescendantPath(userRoot, root) || platform.PathsEqual(userRoot, root) ||
            platform.IsSameOrDescendantPath(model.LocalPath, root) || platform.IsSameOrDescendantPath(root, model.LocalPath))
            throw new InvalidOperationException("Training requires a private job root separate from the video checkpoint.");
        Directory.CreateDirectory(root);
        imageDeployments.EnsureRegular(userRoot, root, expectDirectory: true);
        var attemptId = Guid.NewGuid();
        var folder = Path.Combine(root, $"video-lora-{request.Mode}-{attemptId:N}", "attempts", attemptId.ToString("N"));
        var inputs = Path.Combine(folder, "inputs");
        var output = Path.Combine(folder, "output");
        var config = Path.Combine(folder, "video-lora-config.json");
        Directory.CreateDirectory(inputs);
        var ownerId = Guid.NewGuid();
        using var owner = new FileStream(Path.Combine(folder, $"owner-{ownerId:N}.lock"), FileMode.CreateNew,
            FileAccess.ReadWrite, FileShare.None);
        var submittedAtUtc = DateTime.UtcNow;
        DateTime? startedAtUtc = null;
        int? trainerExitCode = null;
        async Task WriteStateAsync(string status)
        {
            var path = Path.Combine(folder, "attempt.json");
            var temporary = path + ".tmp";
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(new
            {
                attemptId, ownerId, status, submittedAtUtc, startedAtUtc, updatedAtUtc = DateTime.UtcNow,
                trainerExitCode, trainingKind = GraftVideoLoraDeploymentStore.Recipe, mode = request.Mode
            }), CancellationToken.None).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }

        await WriteStateAsync("queued").ConfigureAwait(false);
        try
        {
            var staged = new List<object>();
            for (var index = 0; index < samples.Count; index++)
            {
                var sample = samples[index];
                var clip = await StageVideoInputAsync(workspace, sample.ClipPath, sample.ClipSha256,
                    Path.Combine(inputs, $"clip-{index}.mp4"), options.MaximumClipBytes, cancellationToken).ConfigureAwait(false);
                var condition = imageConditioned
                    ? await StageVideoInputAsync(workspace, sample.ConditionPath!, sample.ConditionSha256!,
                        Path.Combine(inputs, $"condition-{index}"), 16 * 1024 * 1024, cancellationToken).ConfigureAwait(false) : null;
                staged.Add(new { clip, condition, caption = sample.Caption, evaluation = sample.Evaluation });
            }
            await File.WriteAllTextAsync(config, JsonSerializer.Serialize(new
            {
                mode = request.Mode, width = options.Width, height = options.Height, frames = options.Frames, fps = options.FramesPerSecond,
                max_steps = options.MaxSteps, lora_rank = options.LoraRank, learning_rate = options.LearningRate, device = options.Device,
                seed = options.Seed, maximum_decoded_pixels = options.MaximumDecodedPixels, verification_steps = options.VerificationSteps,
                guidance_scale = options.GuidanceScale, base_model = model.LocalPath, output_dir = output, samples = staged
            }), cancellationToken).ConfigureAwait(false);

            return await pythonJobs.RunPackagedTrainingAsync(async (report, token) =>
            {
                startedAtUtc = DateTime.UtcNow;
                await WriteStateAsync("running").ConfigureAwait(false);
                var trainer = ResolveTrainerScript();
                var worker = Path.Combine(Path.GetDirectoryName(trainer)!, "localgpt_video_lora.py");
                var trainerSha = await HashTrainingFileAsync(trainer, token).ConfigureAwait(false);
                var workerSha = await HashTrainingFileAsync(worker, token).ConfigureAwait(false);
                var configSha = await HashTrainingFileAsync(config, token).ConfigureAwait(false);
                var baseFiles = await deploymentStore.InspectCheckpointAsync(model.LocalPath, token).ConfigureAwait(false);
                var timeout = TimeSpan.FromSeconds(runtimePolicy.GetInt("ModelTrainingTrainTimeoutSeconds"));
                var training = await RunTrainerAsync(["train-video-lora", config], timeout,
                    "ModelTrainingTrainTimeoutSeconds", token, report, offline: true).ConfigureAwait(false);
                trainerExitCode = training.ExitCode;
                var trained = JsonNode.Parse(ParseTrainerResult("CogVideoX LoRA training", training.ExitCode, training.LastLine))!.AsObject();
                if (trained["status"]?.GetValue<string>() != "media_adapter_saved" || trained["mode"]?.GetValue<string>() != request.Mode ||
                    trained["observed_steps"]?.GetValue<int>() != options.MaxSteps)
                    throw new InvalidOperationException("The video worker returned no verified optimizer-step schedule and adapter.");

                var adapterFile = Path.Combine(output, "pytorch_lora_weights.safetensors");
                imageDeployments.EnsureRegular(output, adapterFile, expectDirectory: false);
                var adapterSha = await HashTrainingFileAsync(adapterFile, token).ConfigureAwait(false);
                report(new PythonTrainingProgress("Reloading the exact video adapter and rendering held-out comparisons", null, null));
                var verification = await RunTrainerAsync(["verify-video-lora", config], timeout,
                    "ModelTrainingTrainTimeoutSeconds", token, offline: true).ConfigureAwait(false);
                var verified = JsonNode.Parse(ParseTrainerResult("CogVideoX LoRA reload", verification.ExitCode, verification.LastLine))!.AsObject();
                if (verified["status"]?.GetValue<string>() != "media_adapter_render_verified" ||
                    verified["mode"]?.GetValue<string>() != request.Mode || !JsonNode.DeepEquals(trained["runtime"], verified["runtime"]) ||
                    !string.Equals(verified["adapter_sha256"]?.GetValue<string>(), adapterSha, StringComparison.OrdinalIgnoreCase) ||
                    verified["comparisons"] is not JsonArray comparisons || comparisons.Count != evidence.Count(item => item.Evaluation))
                    throw new InvalidOperationException("The independent video worker returned mismatched mode, adapter or held-out evidence.");
                var renders = new List<VideoRenderEvidence>();
                for (var index = 0; index < comparisons.Count; index++)
                {
                    if (comparisons[index]?["seed"]?.GetValue<int>() != options.Seed + index ||
                        comparisons[index]?["base"]?["frame_count"]?.GetValue<int>() != options.Frames ||
                        comparisons[index]?["adapted"]?["frame_count"]?.GetValue<int>() != options.Frames)
                        throw new InvalidOperationException("The reloaded video does not match the frozen frame count and seed.");
                    var baseName = $"base-{index + 1}.mp4";
                    var adaptedName = $"adapted-{index + 1}.mp4";
                    var basePath = Path.Combine(output, baseName);
                    var adaptedPath = Path.Combine(output, adaptedName);
                    imageDeployments.EnsureRegular(output, basePath, expectDirectory: false);
                    imageDeployments.EnsureRegular(output, adaptedPath, expectDirectory: false);
                    renders.Add(new(options.Seed + index, new(baseName, await HashTrainingFileAsync(basePath, token).ConfigureAwait(false)),
                        new(adaptedName, await HashTrainingFileAsync(adaptedPath, token).ConfigureAwait(false))));
                }
                if (!baseFiles.SequenceEqual(await deploymentStore.InspectCheckpointAsync(model.LocalPath, token).ConfigureAwait(false)) ||
                    trainerSha != await HashTrainingFileAsync(trainer, token).ConfigureAwait(false) ||
                    workerSha != await HashTrainingFileAsync(worker, token).ConfigureAwait(false) ||
                    configSha != await HashTrainingFileAsync(config, token).ConfigureAwait(false) ||
                    adapterSha != await HashTrainingFileAsync(adapterFile, token).ConfigureAwait(false))
                    throw new InvalidOperationException("The exact base checkpoint, trainer or adapter changed during the video attempt.");

                var receipt = JsonSerializer.Serialize(new
                {
                    AttemptId = attemptId, Recipe = GraftVideoLoraDeploymentStore.Recipe, Mode = request.Mode,
                    ApplicationRevision = typeof(ModelTrainingService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    Model = model.ModelId, model.InstallationId, model.Revision, BaseFiles = baseFiles, Inputs = evidence,
                    TrainerSha256 = trainerSha, WorkerSha256 = workerSha, ConfigurationSha256 = configSha, AdapterSha256 = adapterSha,
                    Renders = renders, Training = trained, IndependentVerification = verified, Assessment = "QualityUnqualified"
                });
                await File.WriteAllTextAsync(Path.Combine(folder, "provenance.json"), receipt, token).ConfigureAwait(false);
                await WriteStateAsync("completed").ConfigureAwait(false);
                return JsonSerializer.Serialize(new
                {
                    attemptId, status = "media_adapter_render_verified", mode = request.Mode, model.ModelId, model.Revision,
                    adapterSha256 = adapterSha, adapterPath = adapterFile, evidenceFolder = folder, renders, quality = "unqualified"
                });
            }, cancellationToken, attemptId).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            try { await WriteStateAsync(exception is OperationCanceledException ? "cancelled" : "failed").ConfigureAwait(false); }
            catch (Exception failure)
            {
                logger.LogWarning("Could not save terminal video training attempt {AttemptId} ({ErrorType}).", attemptId, failure.GetType().Name);
            }
            throw;
        }
        finally
        {
            try
            {
                Directory.Delete(inputs, recursive: true);
                File.Delete(config);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning("Could not remove private video training inputs for attempt {AttemptId}.", attemptId);
            }
        }
    }

    private bool VideoSplitsAreIndependent(IEnumerable<VideoSampleEvidence> evidence, Func<VideoSampleEvidence, string?> identity)
    {
        try
        {
            return evidence.Where(item => identity(item) is not null)
            .GroupBy(identity, StringComparer.OrdinalIgnoreCase).All(group => group.Select(item => item.Evaluation).Distinct().Count() == 1);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.VideoSplitsAreIndependent failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string> StageVideoInputAsync(string workspace, string path, string digest, string destination,
        long maximum, CancellationToken cancellationToken)
    {
        try
        {
            if (path.Length > 512 || Path.IsPathRooted(path) || path.Contains('\\') || path.Split('/').Any(piece => piece is "" or "." or ".."))
                throw new InvalidOperationException("Approved video inputs require a workspace-relative file path.");
            var source = Path.GetFullPath(Path.Combine(workspace, path));
            imageDeployments.EnsureRegular(workspace, source, expectDirectory: false);
            if (new FileInfo(source).Length <= 0 || new FileInfo(source).Length > maximum)
                throw new InvalidOperationException("An approved media input is outside the configured size limit.");
            await using (var read = File.OpenRead(source))
            await using (var write = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[65536];
                int count;
                while ((count = await read.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
                {
                    maximum -= count;
                    if (maximum < 0) throw new InvalidOperationException("An approved media input grew beyond its size limit.");
                    await write.WriteAsync(buffer.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
                }
            }
            if (!string.Equals(await HashTrainingFileAsync(destination, cancellationToken).ConfigureAwait(false), digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("An approved video input changed before training.");
            return destination;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.StageVideoInputAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
