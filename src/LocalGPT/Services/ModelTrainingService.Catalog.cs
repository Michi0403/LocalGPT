using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Tracks training options and receipts for the selected base model.</summary>
public sealed partial class ModelTrainingService
{
    private sealed record TrainingBaseReceipt(string Kind, string? InstallationId, string? ModelId,
        string? CheckpointRevision, string? ProviderSelectionKey, string? ProviderRevision, string? GgufSha256 = null);

    private sealed record OllamaTrainingWeights(string Path, string Sha256);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ModelTrainingCatalogEntry>> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var result = new List<ModelTrainingCatalogEntry>();
            foreach (var route in await providerModels.GetCandidatesAsync(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (status, detail) = DescribeTrainingRoute(route);
                result.Add(new(route.ModelName, route.Provider, route.Endpoint, route.SelectionKey, route.RevisionDigest,
                    null, null, status, detail, status == "checkpoint_required" && route.ProviderKind == ProviderModelKinds.Ollama));
            }

            foreach (var model in runtime.GetInstalledModels().OrderBy(item => item.ModelId, StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (model.Capabilities.Contains(LocalAiCapability.ImageEditing))
                {
                    var editProblem = GetImageLoraCheckpointProblem(model, editing: true);
                    if (editProblem is null || !model.Capabilities.Contains(LocalAiCapability.ImageGeneration))
                    {
                        result.Add(new(model.ModelId, "Managed checkpoint", null, null, null, model.InstallationId, model.Revision,
                            editProblem is null ? "image_edit_lora_metadata_compatible" : "checkpoint_unsupported",
                            editProblem ?? "Use localgpt.training.image-edit-lora.run for approved original, instruction and edited-target pairs."));
                        continue;
                    }
                }

                var videoMode = videoDeployments?.InspectMode(model);
                if (videoMode is not null || model.Capabilities.Contains(LocalAiCapability.TextToVideo) ||
                    model.Capabilities.Contains(LocalAiCapability.ImageToVideo))
                {
                    var videoProblem = videoMode is null ? "This video checkpoint is outside the maintained CogVideoX v1 architecture."
                        : videoDeployments?.CheckpointProblem(model, videoMode);
                    result.Add(new(model.ModelId, "Managed checkpoint", null, null, null, model.InstallationId, model.Revision,
                        videoProblem is null ? "video_lora_metadata_compatible" : "checkpoint_unsupported",
                        videoProblem ?? $"CogVideoX {videoMode} metadata and weights found. Use localgpt.training.video-lora.run with the matching mode."));
                    continue;
                }

                if (model.Capabilities.Contains(LocalAiCapability.ImageGeneration) || File.Exists(Path.Combine(model.LocalPath, "model_index.json")))
                {
                    var imageProblem = GetImageLoraCheckpointProblem(model);
                    result.Add(new(model.ModelId, "Managed checkpoint", null, null, null, model.InstallationId, model.Revision,
                        imageProblem is null ? "image_lora_metadata_compatible" : "checkpoint_unsupported",
                        imageProblem ?? "Stable Diffusion conditional UNet metadata and safe files found. Use localgpt.training.image-lora.run for approved workspace images. The worker verifies compatibility when loading the exact revision."));
                    continue;
                }

                if (model.Capabilities.Contains(LocalAiCapability.SpeechRecognition))
                {
                    var options = runtimePolicy.GetJson<WhisperLoraOptions>("ModelTrainingWhisperLoraOptionsJson");
                    var compatible = MatchesWhisperCheckpoint(model, options) && File.Exists(Path.Combine(model.LocalPath, "model.safetensors"));
                    result.Add(new(model.ModelId, "Managed checkpoint", null, null, null, model.InstallationId, model.Revision,
                        compatible ? "whisper_lora_metadata_compatible" : "checkpoint_unsupported",
                        compatible ? "Use localgpt.training.whisper-lora.run for approved WAV and transcript pairs. The worker verifies the exact multilingual Whisper weights."
                            : "Speech LoRA requires the supported multilingual Whisper Hub revision installed for Transformers ASR."));
                    continue;
                }

                var problem = GetCheckpointProblem(model.LocalPath, model);
                result.Add(new(model.ModelId, "Managed checkpoint", null, null, null, model.InstallationId,
                    model.Revision, problem is null ? "checkpoint_available" : "checkpoint_unsupported",
                    problem ?? "Checkpoint files found. Trainer preflight checks the architecture, backend and available memory."));
            }
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.GetCatalogAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private (string Status, string Detail) DescribeTrainingRoute(MultiModelCouncilModelCandidate route)
    {
        try
        {
            if (route.ProviderKind is ProviderModelKinds.OpenAI or ProviderModelKinds.AzureOpenAI)
                return ("provider_managed", "This provider owns the weights and does not expose a checkpoint to the local LoRA trainer.");
            if (!route.IsInstalled)
                return ("route_unavailable", "The configured provider did not list this model.");
            if (route.Capabilities.Length > 0 && !route.Capabilities.Contains("completion", StringComparer.OrdinalIgnoreCase)
                && route.ProviderKind == ProviderModelKinds.Ollama)
                return ("different_task", "The route reports no text completion capability. Its task needs a different trainer.");
            if (string.IsNullOrWhiteSpace(route.RevisionDigest))
                return ("revision_unavailable", "The provider did not report a model digest. An exact route revision cannot be linked.");
            return ("checkpoint_required", route.ProviderKind == ProviderModelKinds.Ollama
                ? "Select an original checkpoint or provide an accessible Ollama manifest that matches the served digest."
                : "Select the original safetensors checkpoint for this exact route revision. Serving metadata alone does not identify its source weights.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.DescribeTrainingRoute failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<string> TrainAsync(string jobFolder, ModelTrainingBaseSelection selection, CancellationToken cancellationToken = default)
    {
        try
        {
            var hasFolder = !string.IsNullOrWhiteSpace(selection.Folder);
            var hasInstallation = !string.IsNullOrWhiteSpace(selection.InstallationId);
            var hasManifest = !string.IsNullOrWhiteSpace(selection.OllamaManifestPath);
            if ((hasFolder ? 1 : 0) + (hasInstallation ? 1 : 0) + (hasManifest ? 1 : 0) != 1)
                throw new InvalidOperationException("Supply exactly one checkpoint source: baseModelFolder, checkpointInstallationId or ollamaManifestPath.");
            var hasRoute = !string.IsNullOrWhiteSpace(selection.SelectionKey);
            if (hasRoute != !string.IsNullOrWhiteSpace(selection.ProviderRevision))
                throw new InvalidOperationException("A provider route requires both modelSelectionKey and providerRevision from the training catalog.");
            if (hasManifest && !hasRoute)
                throw new InvalidOperationException("An Ollama manifest requires a served route and its exact digest.");

            MultiModelCouncilModelCandidate? route = null;
            if (hasRoute)
            {
                var routes = await providerModels.GetCandidatesAsync(cancellationToken).ConfigureAwait(false);
                route = routes.SingleOrDefault(item => string.Equals(item.SelectionKey, selection.SelectionKey, StringComparison.OrdinalIgnoreCase));
                if (route is null || string.IsNullOrWhiteSpace(route.RevisionDigest)
                    || !string.Equals(route.RevisionDigest, selection.ProviderRevision, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The selected provider route or digest changed. Refresh the training catalog and review the current revision.");
                var (status, detail) = DescribeTrainingRoute(route);
                if (status != "checkpoint_required")
                    throw new InvalidOperationException(detail);
                // Catalog discovery sometimes only has tag metadata. Inspect the selected route once, before training.
                var chosen = route.ToReference();
                await providerModels.InspectSelectedModelCapabilitiesAsync([chosen], cancellationToken).ConfigureAwait(false);
                if (route.ProviderKind == ProviderModelKinds.Ollama && chosen.Capabilities.Length > 0
                    && !chosen.Capabilities.Contains("completion", StringComparer.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The selected provider revision reports a task other than text completion.");
            }

            if (hasManifest)
            {
                if (route?.ProviderKind != ProviderModelKinds.Ollama)
                    throw new InvalidOperationException("The selected provider route must serve an Ollama model.");
                var weights = await FindOllamaTrainingWeightsAsync(selection.OllamaManifestPath!, route.RevisionDigest!, cancellationToken)
                    .ConfigureAwait(false);
                return await TrainCoreAsync(jobFolder, Path.GetDirectoryName(weights.Path)!,
                    new("ollama-gguf-dequantized", null, route.ModelName, null, route.SelectionKey, route.RevisionDigest, weights.Sha256),
                    cancellationToken, weights).ConfigureAwait(false);
            }

            var model = hasInstallation ? runtime.GetInstalledModels().SingleOrDefault(item =>
                string.Equals(item.InstallationId, selection.InstallationId, StringComparison.OrdinalIgnoreCase)) : null;
            if (hasInstallation && model is null)
                throw new InvalidOperationException("The selected checkpoint installation is no longer registered.");
            var folder = model?.LocalPath ?? selection.Folder!;
            if (GetCheckpointProblem(folder, model) is { } problem)
                throw new InvalidOperationException(problem);
            var receipt = new TrainingBaseReceipt(hasRoute ? "operator-linked-provider-checkpoint" : "local-checkpoint",
                model?.InstallationId, model?.ModelId, model?.Revision, route?.SelectionKey, route?.RevisionDigest);
            return await TrainCoreAsync(jobFolder, folder, receipt, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.TrainAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? GetCheckpointProblem(string folder, LocalAiModelInstallation? model = null)
    {
        try
        {
            if (model is { TrustRemoteCode: true })
                return "This checkpoint uses custom remote code. The offline trainer requires an installed architecture.";
            if (model is { Capabilities.Count: > 0 })
                return "This managed installation serves a media or embedding task. It uses a different training objective.";
            if (!Directory.Exists(folder))
                return "The checkpoint folder is not accessible on the training host.";
            try
            {
                if (!Directory.EnumerateFiles(folder, "*.safetensors").Any())
                    return Directory.EnumerateFiles(folder, "*.gguf").Any()
                        ? "This folder contains GGUF weights. For an Ollama route, provide its verified manifest."
                        : "This folder contains no top-level safetensors weights.";
                var configPath = Path.Combine(folder, "config.json");
                if (!File.Exists(configPath))
                    return "This folder has no model config.json.";
                using var config = JsonDocument.Parse(File.ReadAllText(configPath));
                return config.RootElement.ValueKind == JsonValueKind.Object
                    && config.RootElement.TryGetProperty("model_type", out var type)
                    && type.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(type.GetString())
                    ? null : "The model config has no model_type.";
            }
            catch (JsonException)
            {
                return "The model config is not valid JSON.";
            }
            catch (IOException)
            {
                return "The model config could not be read on this host.";
            }
            catch (UnauthorizedAccessException)
            {
                return "The training host cannot read the model config.";
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.GetCheckpointProblem failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<OllamaTrainingWeights> FindOllamaTrainingWeightsAsync(string manifestPath, string servedDigest,
        CancellationToken cancellationToken)
    {
        try
        {
            var file = new FileInfo(Path.GetFullPath(manifestPath));
            if (!file.Exists)
                throw new InvalidOperationException("The Ollama manifest must be an accessible file under the model store's manifests directory.");
            var manifests = file.Directory;
            while (manifests is not null && !string.Equals(manifests.Name, "manifests", StringComparison.OrdinalIgnoreCase))
                manifests = manifests.Parent;
            if (manifests?.Parent is null)
                throw new InvalidOperationException("The Ollama model store must contain the manifests and blobs directories side by side.");
            await using var manifest = File.OpenRead(file.FullName);
            if (manifest.Length is < 2 or > 1_048_576)
                throw new InvalidOperationException("The Ollama manifest must be between 2 bytes and 1 MiB.");
            var bytes = new byte[manifest.Length];
            await manifest.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
            if (!string.Equals(digest, servedDigest.Replace("sha256:", "", StringComparison.OrdinalIgnoreCase), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The manifest digest does not match the served model revision.");
            using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var layers = document.RootElement.GetProperty("layers").EnumerateArray().ToArray();
            var models = layers.Where(layer => layer.GetProperty("mediaType").GetString() == "application/vnd.ollama.image.model").ToArray();
            if (models.Length != 1 || layers.Any(layer => layer.GetProperty("mediaType").GetString()
                    is "application/vnd.ollama.image.adapter" or "application/vnd.ollama.image.projector"))
                throw new InvalidOperationException("GGUF conversion supports single model layers. Use a matching original checkpoint for a route with adapters or a vision projector.");
            var blobDigest = models[0].GetProperty("digest").GetString();
            if (blobDigest is not { Length: 71 } || !blobDigest.StartsWith("sha256:", StringComparison.Ordinal)
                || !blobDigest.Skip(7).All(Uri.IsHexDigit))
                throw new InvalidOperationException("The Ollama manifest does not declare a valid SHA-256 model layer.");
            var blob = new FileInfo(Path.Combine(manifests.Parent.FullName, "blobs", "sha256-" + blobDigest[7..].ToLowerInvariant()));
            if (!blob.Exists || blob.Length != models[0].GetProperty("size").GetInt64())
                throw new InvalidOperationException("The manifest's model blob is missing or incomplete. Mount the matching Ollama models directory.");
            return new(blob.FullName, blobDigest[7..].ToUpperInvariant());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.FindOllamaTrainingWeightsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
