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
    private sealed record WhisperLoraOptions(string ModelId, string Revision, string WeightsSha256, int MaxSteps,
        int LoraRank, double LearningRate, int Seed, int CpuThreads, int MaximumSamples, int MaximumAudioBytes,
        int MaximumClipSeconds, int MaximumNewTokens);

    private sealed record WhisperInputReceipt(string AudioSha256, string TranscriptSha256, string FamilySha256, bool Evaluation);
    private string WhisperLoraRecipe => "whisper-multilingual-attention-lora-v1";

    /// <inheritdoc />
    public async Task<string> TrainWhisperLoraAsync(ModelTrainingWhisperLoraRequest request, IChatUploadWorkspaceService uploads,
        bool userConfirmed, CancellationToken cancellationToken = default)
    {
        if (!userConfirmed)
            throw new InvalidOperationException("Approval is required for the exact Whisper checkpoint and audio/transcript pairs.");
        ArgumentNullException.ThrowIfNull(request);
        var options = runtimePolicy.GetJson<WhisperLoraOptions>("ModelTrainingWhisperLoraOptionsJson");
        if (options is not { MaxSteps: >= 2 and <= 200, LoraRank: >= 1 and <= 32, LearningRate: > 0 and <= 0.1,
                Seed: >= 0, CpuThreads: >= 1 and <= 8, MaximumSamples: >= 3 and <= 64,
                MaximumAudioBytes: > 44 and <= 4 * 1024 * 1024, MaximumClipSeconds: >= 1 and <= 30,
                MaximumNewTokens: >= 1 and <= 128 } || !IsHexDigest(options.Revision, 40) || !IsHexDigest(options.WeightsSha256, 64))
            throw new InvalidOperationException("ModelTrainingWhisperLoraOptionsJson is outside the maintained speech training bounds.");

        var model = runtime.GetInstalledModels().SingleOrDefault(item =>
            string.Equals(item.InstallationId, request.CheckpointInstallationId, StringComparison.OrdinalIgnoreCase));
        if (model is null || !MatchesWhisperCheckpoint(model, options)
            || !string.Equals(model.Revision, request.CheckpointRevision, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose the registered, exact multilingual Whisper checkpoint with remote code disabled.");
        var language = request.Language?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(language) || language.Length > 40 || language.Any(character => !char.IsAsciiLetter(character) && character != ' '))
            throw new InvalidOperationException("Provide the reviewed transcription language for this Whisper attempt.");
        var workspace = uploads.ResolveWorkspacePath(request.WorkspaceName)
            ?? throw new InvalidOperationException("The reviewed audio upload workspace is unavailable.");
        var samples = request.Samples;
        if (samples is null || samples.Count < 3 || samples.Count > options.MaximumSamples
            || samples.Any(sample => sample is null || string.IsNullOrWhiteSpace(sample.RelativePath)
                || sample.RelativePath.Length > 512 || !sample.RelativePath.EndsWith(".wav", StringComparison.OrdinalIgnoreCase)
                || !IsHexDigest(sample.AudioSha256, 64) || string.IsNullOrWhiteSpace(sample.Transcript) || sample.Transcript.Length > 1000
                || string.IsNullOrWhiteSpace(sample.Family) || sample.Family.Length > 100)
            || samples.Count(sample => !sample.Evaluation) < 2 || samples.Count(sample => sample.Evaluation) is < 1 or > 16)
            throw new InvalidOperationException("Provide at least two training WAV/transcript pairs and one to sixteen held-out pairs within the configured limits.");
        if (samples.Count(sample => !sample.Evaluation) > options.MaxSteps)
            throw new InvalidOperationException("The optimizer step budget must cover every approved training pair.");

        string TextDigest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        var inputReceipts = samples.Select(sample => new WhisperInputReceipt(sample.AudioSha256.ToUpperInvariant(),
            TextDigest(sample.Transcript), TextDigest(sample.Family.Normalize().Trim().ToUpperInvariant()), sample.Evaluation)).ToArray();
        if (inputReceipts.Select(sample => sample.AudioSha256).Distinct(StringComparer.Ordinal).Count() != samples.Count
            || inputReceipts.GroupBy(sample => sample.FamilySha256).Any(group => group.Select(sample => sample.Evaluation).Distinct().Count() > 1)
            || samples.GroupBy(sample => sample.Transcript.Normalize().Trim(), StringComparer.OrdinalIgnoreCase)
                .Any(group => group.Select(sample => sample.Evaluation).Distinct().Count() > 1))
            throw new InvalidOperationException("Audio bytes must be distinct and transcript and family identities cannot cross training and held-out splits.");

        return await RunManagedMediaTrainingAsync(WhisperLoraRecipe, "whisper-lora", model.LocalPath,
            async (job, token) =>
            {
                var staged = new List<object>();
                for (var index = 0; index < samples.Count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    var sample = samples[index];
                    var audio = await StageMediaInputAsync(workspace, sample.RelativePath, sample.AudioSha256,
                        Path.Combine(job.Inputs, $"audio-{index}.wav"), options.MaximumAudioBytes, token).ConfigureAwait(false);
                    staged.Add(new { audio, sha256 = sample.AudioSha256, transcript = sample.Transcript, evaluation = sample.Evaluation });
                }
                await File.WriteAllTextAsync(job.Configuration, JsonSerializer.Serialize(new
                {
                    base_model = model.LocalPath, model_id = model.ModelId, base_weights_sha256 = options.WeightsSha256,
                    output_dir = job.Output, language, max_steps = options.MaxSteps, lora_rank = options.LoraRank,
                    learning_rate = options.LearningRate, seed = options.Seed, cpu_threads = options.CpuThreads,
                    maximum_audio_bytes = options.MaximumAudioBytes, maximum_clip_seconds = options.MaximumClipSeconds,
                    maximum_new_tokens = options.MaximumNewTokens, samples = staged
                }), token).ConfigureAwait(false);
            },
            async (job, report, token) =>
            {
                var trainer = ResolveTrainerScript();
                var worker = Path.Combine(Path.GetDirectoryName(trainer)!, "localgpt_whisper_lora.py");
                var trainerHash = await HashTrainingFileAsync(trainer, token).ConfigureAwait(false);
                var workerHash = await HashTrainingFileAsync(worker, token).ConfigureAwait(false);
                var configHash = await HashTrainingFileAsync(job.Configuration, token).ConfigureAwait(false);
                var baseFiles = await InspectWhisperCheckpointAsync(model.LocalPath, options.WeightsSha256, token).ConfigureAwait(false);
                var timeout = TimeSpan.FromSeconds(runtimePolicy.GetInt("ModelTrainingTrainTimeoutSeconds"));
                var training = await RunTrainerAsync(["train-whisper-lora", job.Configuration], timeout,
                    "ModelTrainingTrainTimeoutSeconds", token, report, offline: true).ConfigureAwait(false);
                job.TrainerExitCode = training.ExitCode;
                var trained = JsonNode.Parse(ParseTrainerResult("Whisper LoRA training", training.ExitCode, training.LastLine))!.AsObject();
                if (trained["status"]?.GetValue<string>() != "whisper_adapter_saved" || trained["observed_steps"]?.GetValue<int>() != options.MaxSteps)
                    throw new InvalidOperationException("The saved Whisper adapter and observed optimizer steps could not be verified.");

                var adapterFile = Path.Combine(job.Output, "adapter_model.safetensors");
                var adapterConfig = Path.Combine(job.Output, "adapter_config.json");
                imageDeployments.EnsureRegular(job.Output, adapterFile, expectDirectory: false);
                imageDeployments.EnsureRegular(job.Output, adapterConfig, expectDirectory: false);
                var adapterHash = await HashTrainingFileAsync(adapterFile, token).ConfigureAwait(false);
                var adapterConfigHash = await HashTrainingFileAsync(adapterConfig, token).ConfigureAwait(false);
                report(new PythonTrainingProgress("Reloading the Whisper adapter on an independent held-out split", null, null));
                var verification = await RunTrainerAsync(["verify-whisper-lora", job.Configuration], timeout,
                    "ModelTrainingTrainTimeoutSeconds", token, offline: true).ConfigureAwait(false);
                var verified = JsonNode.Parse(ParseTrainerResult("Whisper LoRA reload", verification.ExitCode, verification.LastLine))!.AsObject();
                var evaluationCount = inputReceipts.Count(sample => sample.Evaluation);
                if (verified["status"]?.GetValue<string>() != "whisper_adapter_reload_verified"
                    || !string.Equals(verified["adapter_sha256"]?.GetValue<string>(), adapterHash, StringComparison.OrdinalIgnoreCase)
                    || !JsonNode.DeepEquals(trained["runtime"], verified["runtime"])
                    || verified["baseline"]?["examples"]?.GetValue<int>() != evaluationCount
                    || verified["adapted"]?["examples"]?.GetValue<int>() != evaluationCount
                    || verified["baseline"]?["reference_words"]?.GetValue<int>() is not > 0
                    || !JsonNode.DeepEquals(verified["baseline"]?["reference_words"], verified["adapted"]?["reference_words"]))
                    throw new InvalidOperationException("Independent Whisper reload did not return matching adapter, runtime and held-out evidence.");
                if (!baseFiles.SequenceEqual(await InspectWhisperCheckpointAsync(model.LocalPath, options.WeightsSha256, token).ConfigureAwait(false))
                    || adapterHash != await HashTrainingFileAsync(adapterFile, token).ConfigureAwait(false)
                    || adapterConfigHash != await HashTrainingFileAsync(adapterConfig, token).ConfigureAwait(false)
                    || configHash != await HashTrainingFileAsync(job.Configuration, token).ConfigureAwait(false)
                    || trainerHash != await HashTrainingFileAsync(trainer, token).ConfigureAwait(false)
                    || workerHash != await HashTrainingFileAsync(worker, token).ConfigureAwait(false))
                    throw new InvalidOperationException("The Whisper checkpoint, private inputs, worker or adapter changed during the attempt.");

                var receipt = JsonSerializer.Serialize(new
                {
                    AttemptId = job.Id, Recipe = WhisperLoraRecipe, ApplicationRevision = typeof(ModelTrainingService).Assembly
                        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                    Model = model.ModelId, model.InstallationId, model.Revision, Language = language, BaseFiles = baseFiles,
                    Inputs = inputReceipts, ConfigurationSha256 = configHash, TrainerSha256 = trainerHash, WorkerSha256 = workerHash,
                    Adapter = new CheckpointFileReceipt(Path.GetFileName(adapterFile), adapterHash),
                    AdapterConfiguration = new CheckpointFileReceipt(Path.GetFileName(adapterConfig), adapterConfigHash),
                    Training = trained, IndependentVerification = verified, Assessment = "QualityUnqualified"
                });
                var provenance = Path.Combine(job.Folder, "provenance.json");
                await File.WriteAllTextAsync(provenance + ".tmp", receipt, token).ConfigureAwait(false);
                File.Move(provenance + ".tmp", provenance);
                return JsonSerializer.Serialize(new
                {
                    attemptId = job.Id, status = "whisper_adapter_reload_verified", model.ModelId, model.Revision, language,
                    adapterPath = adapterFile, adapterSha256 = adapterHash, baseline = verified["baseline"], adapted = verified["adapted"],
                    evidenceFolder = job.Folder, quality = "unqualified"
                });
            }, cancellationToken).ConfigureAwait(false);
    }

    private bool MatchesWhisperCheckpoint(LocalAiModelInstallation model, WhisperLoraOptions? options) => options is not null
        && !model.TrustRemoteCode && model.SourceProvider == "Hugging Face Hub" && model.Adapter == "transformers-asr"
        && model.ModelId == options.ModelId && model.Capabilities.Contains(LocalAiCapability.SpeechRecognition)
        && string.Equals(model.Revision, options.Revision, StringComparison.OrdinalIgnoreCase);

    private async Task<IReadOnlyList<CheckpointFileReceipt>> InspectWhisperCheckpointAsync(string root, string approvedWeights,
        CancellationToken cancellationToken)
    {
        imageDeployments.EnsureRegular(root, root, expectDirectory: true);
        var files = new[] { "added_tokens.json", "config.json", "generation_config.json", "merges.txt", "model.safetensors",
            "normalizer.json", "preprocessor_config.json", "special_tokens_map.json", "tokenizer.json", "tokenizer_config.json", "vocab.json" };
        var receipts = new List<CheckpointFileReceipt>();
        foreach (var file in files)
        {
            var path = Path.Combine(root, file);
            imageDeployments.EnsureRegular(root, path, expectDirectory: false);
            var isWeights = file == "model.safetensors";
            var length = new FileInfo(path).Length;
            if (length <= 0 || length > (isWeights ? 256L : 4L) * 1024 * 1024)
                throw new InvalidOperationException("A Whisper checkpoint file is outside the maintained size limits.");
            var hash = await HashTrainingFileAsync(path, cancellationToken).ConfigureAwait(false);
            if (isWeights && !string.Equals(hash, approvedWeights, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The installed Whisper safetensors do not match the approved checkpoint weights.");
            receipts.Add(new(file, hash));
        }
        return receipts;
    }
}
