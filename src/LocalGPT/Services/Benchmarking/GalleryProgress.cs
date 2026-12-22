using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Text.Json;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Append-only receipts retain successful frames after a stop. Never replay a previous operation.</summary>
public sealed class GalleryProgress(ILocalAiArtifactService artifacts, ILogger<GalleryProgress> logger)
{
    internal sealed record Frame(string Id, string File, string Digest);
    private string Root(Guid id)
    {
        try
        {
            return LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime","GalleryRuns", id.ToString("N"));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryProgress.Root failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    internal async Task StartAsync(Guid id, int count, CancellationToken token)
    {
        try
        {
            var root = Directory.CreateDirectory(Root(id));
            if (root.LinkTarget != null) throw new InvalidDataException();
            await using var marker = new FileStream(Path.Combine(root.FullName,"batch.json"),FileMode.CreateNew,FileAccess.Write);
            await JsonSerializer.SerializeAsync(marker, count, cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryProgress.StartAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    internal async Task AddAsync(Guid id, int number, LocalAiRuntimeJobResult job, CancellationToken token)
    {
        try
        {
            if (!Guid.TryParseExact(job.ArtifactId,"N",out _) || job.ArtifactSha256.Length != 64) throw new InvalidDataException();
            var root = Root(id);
            if (new DirectoryInfo(root).LinkTarget != null) throw new InvalidDataException();
            await using var output = new FileStream(Path.Combine(root, number + ".json"),FileMode.CreateNew,FileAccess.Write);
            await JsonSerializer.SerializeAsync(output, new Frame(job.ArtifactId, job.ArtifactFileName, job.ArtifactSha256), cancellationToken: token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryProgress.AddAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    internal async Task<List<string>> ReadAsync(Guid id, CancellationToken token)
    {
        try
        {
            var urls = new List<string>();
            var root = Root(id);
            if (new DirectoryInfo(root).LinkTarget != null) return urls;
            for (var n = 1; n <= 12; n++)
            {
                var file = new FileInfo(Path.Combine(root,n + ".json"));
                if (!file.Exists || file.Length is < 1 or > 1024 || file.LinkTarget != null) break;
                try
                {
                    var frame = JsonSerializer.Deserialize<Frame>(await File.ReadAllTextAsync(file.FullName,token));
                    if (frame == null || !Guid.TryParseExact(frame.Id,"N",out _) || frame.File != "localgpt-image.png" ||
                        frame.Digest is not { Length: 64 } || !frame.Digest.All(char.IsAsciiHexDigit)) break;
                    if (artifacts.Resolve(frame.Id, frame.File) is { SupportsImagePreview: true } item) urls.Add(item.DownloadUrl);
                }
                catch (Exception ex) when (ex is IOException or JsonException)
                {
                    logger.LogDebug("Gallery receipt not ready ({Type}).", ex.GetType().Name);
                    break;
                }
            }
            return urls;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GalleryProgress.ReadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
