using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.Benchmarking;

internal sealed class MediaPlanException(string message) : Exception(message);

/// <summary>Bind the visible training split to exact workspace bytes before asking for human review.</summary>
internal sealed class MediaTrainingPlanner(ILogger<MediaTrainingPlanner> diagnosticLogger, ILocalAiRuntimeService runtime, IChatUploadWorkspaceService uploads,
    GraftImageLoraDeploymentStore files, IDxAiFunctionRegistry functions)
{
    internal sealed record Recipe(LocalAiCapability Capability, string Label, string Input, string Text, string? Pair = null);
    internal sealed record Sample(string Path, string Text, string Family, bool HoldOut, string? Pair);
    internal sealed record Review(string Function, JsonElement Parameters, string Checkpoint, string Revision, int Train, int Evaluation);
    internal IReadOnlyList<Recipe> Recipes { get; } =
    [
        new(LocalAiCapability.ImageGeneration, "Image · Stable Diffusion", "Image", "Caption"),
        new(LocalAiCapability.ImageEditing, "Image edit · InstructPix2Pix", "Before image", "Instruction", "After image"),
        new(LocalAiCapability.SpeechRecognition, "Speech · Whisper", "WAV recording", "Transcript"),
        new(LocalAiCapability.TextToVideo, "Text to video · CogVideoX", "MP4 clip", "Caption"),
        new(LocalAiCapability.ImageToVideo, "Image to video · CogVideoX", "MP4 clip", "Caption", "Starting image")
    ];

    internal LocalAiModelInstallation[] Checkpoints(Recipe recipe)
    {
        try
        {
            return runtime.GetInstalledModels().Where(m =>
        !m.TrustRemoteCode && m.Capabilities.Contains(recipe.Capability) && m.Revision is { Length: 40 } &&
        m.Revision.All(char.IsAsciiHexDigit)).OrderBy(m => m.ModelId).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("MediaTrainingPlanner.Checkpoints failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string[] Workspaces()
    {
        try
        {
            return uploads.ListWorkspaces().Select(w => w.WorkspaceName).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("MediaTrainingPlanner.Workspaces failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string[] Inputs(string workspace, Recipe recipe, bool pair = false)
    {
        try
        {
            if (string.IsNullOrEmpty(workspace)) return [];
            return uploads.ListFiles(workspace).Select(f => f.RelativePath).Where(f =>
                (pair ? LocalAiCapability.ImageGeneration : recipe.Capability) switch
                {
                    LocalAiCapability.SpeechRecognition => Path.GetExtension(f).Equals(".wav", StringComparison.OrdinalIgnoreCase),
                    LocalAiCapability.TextToVideo or LocalAiCapability.ImageToVideo => Path.GetExtension(f).Equals(".mp4", StringComparison.OrdinalIgnoreCase),
                    _ => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp"
                }).Order(StringComparer.Ordinal).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("MediaTrainingPlanner.Inputs failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<Review> PrepareAsync(Recipe recipe, string installation, string workspace, string language,
        IReadOnlyList<Sample> samples, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var rows = samples.ToArray();
            if (rows.Count(s => !s.HoldOut) < 2 || !rows.Any(s => s.HoldOut))
                throw new MediaPlanException("Select at least two training examples and one held-out example.");
            if (rows.Any(s => string.IsNullOrWhiteSpace(s.Text) || string.IsNullOrWhiteSpace(s.Family)) ||
                rows.GroupBy(s => new NutsTaskText(s.Family).Normalized).Any(g => g.Select(x => x.HoldOut).Distinct().Count() > 1) ||
                rows.GroupBy(s => new NutsTaskText(s.Text).Normalized).Any(g => g.Select(x => x.HoldOut).Distinct().Count() > 1))
                throw new MediaPlanException("Keep each family and each caption or transcript on one side of the split.");
            var model = Checkpoints(recipe).SingleOrDefault(m => m.InstallationId == installation)
                ?? throw new MediaPlanException("Choose a compatible checkpoint with a pinned revision.");
            var root = uploads.ResolveWorkspacePath(workspace) ?? throw new MediaPlanException("Choose an existing upload workspace.");
            var inputs = Inputs(workspace, recipe).ToHashSet(StringComparer.Ordinal);
            var pairs = recipe.Pair == null ? [] : Inputs(workspace, recipe, true).ToHashSet(StringComparer.Ordinal);
            var seen = new HashSet<string>();
            async Task<string> HashAsync(string? name, HashSet<string> allowed)
            {
                if (string.IsNullOrWhiteSpace(name) || !allowed.Contains(name) || Path.IsPathRooted(name) ||
                    name.Contains('\\') || name.Split('/').Any(piece => piece is "" or "." or ".."))
                    throw new MediaPlanException("Choose the required files from the same workspace.");
                var path = Path.GetFullPath(Path.Combine(root, name));
                files.EnsureRegular(root, path, false);
                var digest = await files.HashAsync(path, token);
                if (!seen.Add(digest)) throw new MediaPlanException("Choose distinct media for every sample and pair.");
                return digest;
            }
            var media = new List<(Sample Item, string Hash, string? PairHash)>();
            foreach (var row in rows)
                media.Add((row, await HashAsync(row.Path, inputs), recipe.Pair == null ? null : await HashAsync(row.Pair, pairs)));

            var id = model.InstallationId;
            var revision = model.Revision;
            var eval = rows.Count(x => x.HoldOut);
            Review Request<T>(string action, T request) => new($"localgpt.training.{action}-lora.run",
                JsonSerializer.SerializeToElement(request, JsonSerializerOptions.Web), model.ModelId, revision, rows.Length - eval, eval);
            return recipe.Capability switch
            {
                LocalAiCapability.ImageGeneration => Request("image", new ModelTrainingImageLoraRequest
                {
                    CheckpointInstallationId = id, CheckpointRevision = revision, WorkspaceName = workspace,
                    Samples = media.Select(x => new ModelTrainingImageLoraSample(x.Item.Path, x.Hash, x.Item.Text, x.Item.Family, x.Item.HoldOut)).ToArray()
                }),
                LocalAiCapability.ImageEditing => Request("image-edit", new ModelTrainingImageEditLoraRequest
                {
                    CheckpointInstallationId = id, CheckpointRevision = revision, WorkspaceName = workspace,
                    Samples = media.Select(x => new ModelTrainingImageEditLoraSample(x.Item.Path, x.Hash, x.Item.Text, x.Item.Pair!,
                        x.PairHash!, x.Item.Family, x.Item.HoldOut)).ToArray()
                }),
                LocalAiCapability.SpeechRecognition when !string.IsNullOrWhiteSpace(language) => Request("whisper", new ModelTrainingWhisperLoraRequest
                {
                    CheckpointInstallationId = id, CheckpointRevision = revision, WorkspaceName = workspace, Language = language,
                    Samples = media.Select(x => new ModelTrainingWhisperLoraSample(x.Item.Path, x.Hash, x.Item.Text, x.Item.Family, x.Item.HoldOut)).ToArray()
                }),
                LocalAiCapability.TextToVideo or LocalAiCapability.ImageToVideo => Request("video", new GraftVideoLoraTrainingRequest
                {
                    CheckpointInstallationId = id, CheckpointRevision = revision, WorkspaceName = workspace,
                    Mode = recipe.Pair == null ? GraftVideoLoraDeploymentStore.Text : GraftVideoLoraDeploymentStore.Image,
                    Samples = media.Select(x => new GraftVideoLoraSample(x.Item.Path, x.Hash, x.Item.Text, x.Item.Family,
                        x.Item.HoldOut, x.Item.Pair, x.PairHash)).ToArray()
                }),
                _ => throw new MediaPlanException("Provide the transcription language.")
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("MediaTrainingPlanner.PrepareAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<string> RequestAsync(Review review, CancellationToken token)
    {
        try
        {
            var result = await functions.InvokeAsync(review.Function, new DxAiFunctionInvocationRequest
            {
                Parameters = review.Parameters, RequestedBy = "Training studio"
            }, token);
            return result.Status == "HumanApprovalPending"
                ? "Review the exact files and checkpoint in the Human Collaboration Inbox. Activation is separate."
                : "No pending approval was confirmed. Check the Inbox and job monitor before retrying.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("MediaTrainingPlanner.RequestAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
