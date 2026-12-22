using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Reads the existing approval ledger. Media requests follow the same gateway as Council tools.</summary>
public sealed partial class MediaRunService(IDbContextFactory<LocalGptMemoryDbContext> database, IDxAiFunctionRegistry functions,
    ILocalAiRuntimeService runtime, ILocalAiArtifactService artifacts, IChatUploadWorkspaceService uploads,
    ILogger<MediaRunService> logger, GalleryProgress? progress = null)
{
    internal sealed record TaskKind(string Function, string Name, LocalAiCapability Capability, bool Input = false)
    {
        public bool Video => Capability is LocalAiCapability.TextToVideo or LocalAiCapability.ImageToVideo;
        public bool Audio => Capability is LocalAiCapability.SpeechSynthesis or LocalAiCapability.SpeechRecognition;
    }

    internal IReadOnlyList<TaskKind> Kinds { get; } =
    [
        new("localai.image.generate", "Generate image", LocalAiCapability.ImageGeneration),
        new("localai.image.edit.workspace", "Edit image", LocalAiCapability.ImageEditing, true),
        new("localai.video.generate", "Generate video", LocalAiCapability.TextToVideo),
        new("localai.video.from-image.workspace", "Animate image", LocalAiCapability.ImageToVideo, true),
        new("localai.audio.generate", "Synthesize speech", LocalAiCapability.SpeechSynthesis),
        new("localai.audio.transcribe.workspace", "Transcribe audio", LocalAiCapability.SpeechRecognition, true)
    ];

    internal sealed class Draft
    {
        public string Installation { get; set; } = "";
        public string Workspace { get; set; } = "";
        public string File { get; set; } = "";
        public string Prompt { get; set; } = "";
        public int Width { get; set; } = 768;
        public int Height { get; set; } = 512;
        public int Frames { get; set; } = 16;
        public int Fps { get; set; } = 8;
        public int Steps { get; set; } = 20;
        public double Guidance { get; set; } = 5;
        public long? Seed { get; set; }
    }

    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, MaxDepth = 32
    };

    internal LocalAiModelInstallation[] Models(TaskKind kind)
    {
        try
        {
            return runtime.GetInstalledModels().Where(m =>
        Compatible(kind, m)).OrderBy(m => m.ModelId, StringComparer.Ordinal).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.Models failed ({FailureType}).", operationFailure.GetType().Name);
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
            logger.LogError("MediaRunService.Workspaces failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string[] Inputs(TaskKind kind, string workspace)
    {
        try
        {
            return !kind.Input || string.IsNullOrWhiteSpace(workspace) ? [] :
        uploads.ListFiles(workspace).Select(f => f.RelativePath).Where(f => kind.Audio
            ? Path.GetExtension(f).Equals(".wav", StringComparison.OrdinalIgnoreCase)
            : Path.GetExtension(f).ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp").Order(StringComparer.Ordinal).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.Inputs failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<string> RequestAsync(TaskKind kind, Draft d, Guid? conversation, CancellationToken token)
    {
        try
        {
            if (!Kinds.Contains(kind) || !Models(kind).Any(m => m.InstallationId == d.Installation) ||
                kind.Input && (!Workspaces().Contains(d.Workspace) || !Inputs(kind, d.Workspace).Contains(d.File)))
                return "The selected model or file changed. Refresh and check your choices.";
            object request = kind.Capability switch
            {
                LocalAiCapability.ImageGeneration => new LocalAiImageGenerationRequest { ModelInstallationId = d.Installation,
                    Prompt = d.Prompt, Width = d.Width, Height = d.Height, Steps = d.Steps, GuidanceScale = d.Guidance, Seed = d.Seed },
                LocalAiCapability.ImageEditing => new LocalAiImageEditRequest { ModelInstallationId = d.Installation,
                    Prompt = d.Prompt, Width = d.Width, Height = d.Height, Steps = d.Steps, GuidanceScale = d.Guidance, Seed = d.Seed,
                    WorkspaceName = d.Workspace, RelativePath = d.File },
                LocalAiCapability.TextToVideo => new LocalAiVideoGenerationRequest { ModelInstallationId = d.Installation,
                    Prompt = d.Prompt, Width = d.Width, Height = d.Height, Steps = d.Steps, GuidanceScale = d.Guidance, Seed = d.Seed,
                    Frames = d.Frames, FramesPerSecond = d.Fps },
                LocalAiCapability.ImageToVideo => new LocalAiImageToVideoRequest { ModelInstallationId = d.Installation,
                    Prompt = d.Prompt, Width = d.Width, Height = d.Height, Steps = d.Steps, GuidanceScale = d.Guidance, Seed = d.Seed,
                    WorkspaceName = d.Workspace, RelativePath = d.File, Frames = d.Frames, FramesPerSecond = d.Fps },
                LocalAiCapability.SpeechSynthesis => new LocalAiAudioGenerationRequest { ModelInstallationId = d.Installation, Text = d.Prompt },
                LocalAiCapability.SpeechRecognition => new LocalAiSpeechRecognitionRequest { ModelInstallationId = d.Installation,
                    WorkspaceName = d.Workspace, RelativePath = d.File, Task = "transcribe", Device = "auto" },
                _ => throw new InvalidOperationException()
            };
            var result = await functions.InvokeAsync(kind.Function, new DxAiFunctionInvocationRequest
            {
                RequestedBy = "Media runs", ConversationId = conversation, Parameters = JsonSerializer.SerializeToElement(request, json)
            }, token);
            return result.Status == "HumanApprovalPending" ? "Review this request in Approvals & team. Execution requires your approval."
                : "No new pending approval confirmed. Check the timeline and Approvals & team before trying again.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.RequestAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record Settings(string? ModelInstallationId, int? Width, int? Height, int? Steps, int? Frames,
        int? FramesPerSecond, double? GuidanceScale, long? Seed);
    private sealed record Published(bool Succeeded, LocalAiRuntimeJobResult? Value);

    private string Describe(Settings s)
    {
        try
        {
            var values = new List<string>();
            if (s.Width != null && s.Height != null) values.Add($"{s.Width} × {s.Height}");
            if (s.Steps != null) values.Add($"{s.Steps} steps");
            if (s.Frames != null) values.Add($"{s.Frames} frames");
            if (s.FramesPerSecond != null) values.Add($"{s.FramesPerSecond} fps");
            if (s.GuidanceScale != null) values.Add($"guidance {s.GuidanceScale}");
            if (s.Seed != null) values.Add($"seed {s.Seed}");
            return string.Join(" · ", values);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.Describe failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private T? Read<T>(string? value) where T : class
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        try { return JsonSerializer.Deserialize<T>(value, json); }
        catch (JsonException)
        {
            logger.LogDebug("The stored media record was incomplete. Its contents were omitted.");
            return null;
        }
    }

    internal async Task<IReadOnlyList<MediaRun>> HistoryAsync(Guid? conversation, int skip, CancellationToken token, Guid? councilRun = null)
    {
        try
        {
            await using var db = await database.CreateDbContextAsync(token);
            var names = Kinds.Select(k => k.Function).Append(GalleryProductionFunction.Name).ToArray();
            var rows = await db.DeferredDxAiInvocations.AsNoTracking()
                .Where(x => names.Contains(x.FunctionName) && (!conversation.HasValue || x.ConversationId == conversation))
                .Where(x => !councilRun.HasValue || x.CouncilRunId == councilRun)
                .OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Skip(skip).Take(21)
                .Select(x => new { x.Id, x.OperationId, x.FunctionName, x.ApprovalRequestId, x.ConversationId, x.CouncilRunId,
                    x.Status, x.ResultStatus, x.ResultSummary, x.ParametersJson, x.AttemptCount, x.CreatedAtUtc, x.LastAttemptAtUtc, x.CompletedAtUtc })
                .ToArrayAsync(token);
            var installed = runtime.GetInstalledModels();
            var runs = new List<MediaRun>();
            foreach (var row in rows)
            {
                var gallery = row.FunctionName == GalleryProductionFunction.Name;
                var kind = gallery ? new TaskKind(row.FunctionName, "PublisherStudio gallery", LocalAiCapability.Unknown) :
                    Kinds.Single(k => k.Function == row.FunctionName);
                var settings = Read<Settings>(row.ParametersJson);
                var model = installed.FirstOrDefault(m => m.InstallationId == settings?.ModelInstallationId);
                var summary = Read<Published>(row.ResultSummary);
                var job = summary is { Succeeded: true, Value.Succeeded: true } ? summary.Value : null;
                var artifact = job == null || gallery ? null : Resolve(job.ArtifactId, job.ArtifactFileName, kind.Capability);
                var publication = gallery && job?.ArtifactFileName == "gallery.pubstudio.json" &&
                    Guid.TryParseExact(job.ArtifactId,"N",out _) ? artifacts.Resolve(job.ArtifactId,job.ArtifactFileName)?.DownloadUrl : null;
                var frames = gallery && progress != null ? await progress.ReadAsync(row.OperationId, token) : null;
                var device = job?.Metadata?.GetValueOrDefault("device");
                var outcome = row.ResultStatus;
                if (row.ResultStatus == "DeviceMemoryLimit") outcome = "Device memory exhausted · reduce resolution or frames and review the hardware profile";
                else if (summary is { Succeeded: false }) outcome = "Tool reported failure";
                else if (row.CompletedAtUtc.HasValue && summary == null) outcome += " · no complete tool receipt";
                else if (job != null && kind.Capability != LocalAiCapability.SpeechRecognition && artifact == null && publication == null)
                    outcome += " · output unavailable";
                if (gallery) outcome += $" · {frames?.Count ?? 0} / {Read<GalleryBatch>(row.ParametersJson)?.Plan?.Frames?.Length ?? 0} images saved";
                var installation = settings?.ModelInstallationId;
                runs.Add(new(row.Id, kind.Name, model?.ModelId ?? (installation is { Length: >= 8 and <= 64 } &&
                    installation.All(char.IsAsciiHexDigit) ? installation : "Unknown installation"),
                    settings == null ? "Settings unavailable" : Describe(settings), row.CreatedAtUtc, row.LastAttemptAtUtc,
                    row.CompletedAtUtc, row.Status, outcome, Device(device), artifact?.DownloadUrl,
                    Digest(job?.ArtifactSha256), row.ConversationId, row.CouncilRunId, row.ApprovalRequestId, row.AttemptCount,
                    Frames: frames, Publication: publication));
            }
            return runs;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.HistoryAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Benchmark output is evidence only. A receipt can never schedule work, grant approval or select a filesystem path.
    internal async Task<IReadOnlyList<MediaRun>> BenchmarksAsync(CancellationToken token, int offset = 0, Guid? source = null)
    {
        try
        {
            var receipts = await ReadMeasurementsAsync(token);
            return await VerifiedPageAsync(receipts, token, offset, source);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.BenchmarksAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<MediaBenchmarkReceipt[]> ReadMeasurementsAsync(CancellationToken token)
    {
        try
        {
            var file = new FileInfo(LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "MediaBenchmarks.json"));
            if (!file.Exists) return [];
            if (file.LinkTarget != null || file.Length is < 2 or > 1048576) throw new InvalidDataException();
            await using var stream = file.OpenRead();
            var data = new byte[file.Length];
            await stream.ReadExactlyAsync(data, token);
            var receipts = JsonSerializer.Deserialize<MediaBenchmarkReceipt[]>(data, json) ?? [];
            var seen = new HashSet<Guid>();
            foreach (var item in receipts)
            {
                token.ThrowIfCancellationRequested();
                if (item == null || item.Id == Guid.Empty || !seen.Add(item.Id) ||
                    item.StartedUtc.Kind != DateTimeKind.Utc || item.StartedUtc.Year is < 2000 or > 9900 ||
                    item.Seconds is < 0 or > 31536000 || item.Model is not { Length: > 0 and <= 160 } ||
                    item.Model.Any(char.IsControl) || item.Revision is not { Length: >= 8 and <= 64 } ||
                    !item.Revision.All(char.IsAsciiHexDigit) || item.InputRunId == item.Id ||
                    (item.Completed ? 1 : 0) + (item.MemoryLimit ? 1 : 0) + (item.Cancelled ? 1 : 0) +
                    (item.PrecisionUnsupported ? 1 : 0) > 1) throw new InvalidDataException();
            }
            return receipts;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.ReadMeasurementsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<IReadOnlyList<MediaRun>> VerifiedPageAsync(MediaBenchmarkReceipt[] receipts, CancellationToken token, int offset, Guid? source)
    {
        try
        {
            // Verify bytes only for the visible page. The 21st record is a pagination marker.
            var result = new List<MediaRun>();
            var page = receipts.Where(r => !source.HasValue || source == r.Id)
                .OrderByDescending(r => r.StartedUtc).ThenBy(r => r.Id).Skip(offset).Take(21);
            foreach (var item in page)
            {
                token.ThrowIfCancellationRequested();
                var kind = Kinds.FirstOrDefault(k => k.Capability == item.Capability) ?? throw new InvalidDataException();
                var details = Describe(new(null, item.Width, item.Height, item.Steps, item.Frames,
                    item.FramesPerSecond, item.GuidanceScale, item.Seed));
                var outcome = item.Completed ? "Engine completed" : item.Cancelled ? "Cancelled · no final output" :
                    item.PrecisionUnsupported ? "Engine failed · unsupported numeric precision" :
                    item.MemoryLimit ? "Engine failed · device memory limit" : "Engine failed";
                if (item is { ReferenceWords: > 0, WordErrors: >= 0 })
                    outcome += $" · {item.WordErrors} word errors / {item.ReferenceWords} reference words";
                string? preview = null;
                var digest = Digest(item.ArtifactSha256);
                if (result.Count < 20 && item.Completed && item.Capability != LocalAiCapability.SpeechRecognition)
                {
                    var media = Resolve(item.ArtifactId, item.ArtifactFileName, item.Capability);
                    if (media != null && digest != null && media.Length is > 0 and <= 536870912)
                    {
                        await using var input = File.OpenRead(media.FullPath);
                        var actual = Convert.ToHexString(await SHA256.HashDataAsync(input, token));
                        if (actual.Equals(digest, StringComparison.OrdinalIgnoreCase)) preview = media.DownloadUrl;
                    }
                    outcome += preview == null ? " · missing or unmatched output" : " · output hash matched";
                }
                result.Add(new(item.Id, kind.Name, $"{item.Model} · {item.Revision[..8]}", details, item.StartedUtc,
                    item.StartedUtc, item.StartedUtc.AddSeconds(item.Seconds), "Benchmark", outcome, Device(item.Device),
                    preview, digest, null, null, null, 1, true, item.InputRunId));
            }
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.VerifiedPageAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? Digest(string? value)
    {
        try
        {
            return value is { Length: 64 } && value.All(char.IsAsciiHexDigit) ? value : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.Digest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private string Device(string? value)
    {
        try
        {
            return value is "mps" or "cpu" or "cuda" or "xpu" or "cuda:0" or "rocm" ? value : "";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.Device failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private LocalAiArtifactDescriptor? Resolve(string? id, string? name, LocalAiCapability capability)
    {
        try
        {
            if (!Guid.TryParseExact(id, "N", out _) || name is not { Length: > 0 and <= 160 } ||
                name.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.'))) return null;
            var item = artifacts.Resolve(id, name);
            if (item == null || item.FileName != name || new FileInfo(item.FullPath).LinkTarget != null ||
                new DirectoryInfo(Path.GetDirectoryName(item.FullPath)!).LinkTarget != null) return null;
            return capability switch
            {
                LocalAiCapability.ImageGeneration or LocalAiCapability.ImageEditing when item.SupportsImagePreview => item,
                LocalAiCapability.TextToVideo or LocalAiCapability.ImageToVideo when item.SupportsVideoPreview => item,
                LocalAiCapability.SpeechSynthesis when item.SupportsAudioPreview => item,
                _ => null
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("MediaRunService.Resolve failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
