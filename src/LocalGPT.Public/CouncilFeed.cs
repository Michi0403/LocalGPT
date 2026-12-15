using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Net.Http.Headers;

namespace LocalGPT.PublicSite;

internal sealed class CouncilFeed(CouncilSnapshot bundled, SiteSettings settings, ILogger<CouncilFeed> logger)
    : BackgroundService
{
    private const string Source = "https://raw.githubusercontent.com/Michi0403/LocalGPT/main/public-results/council-results.json";
    private readonly DirectoryInfo cache = new(Path.Combine(AppContext.BaseDirectory, "release-files"));
    private sealed class Entry
    {
        internal CouncilSnapshot Data { get; }
        internal byte[] Json { get; }
        internal EntityTagHeaderValue Tag { get; }

        internal Entry(CouncilSnapshot snapshot)
        {
            Data = snapshot;
            Json = snapshot.Json();
            Tag = new($"\"{Convert.ToHexString(SHA256.HashData(Json))}\"");
        }
    }

    private volatile Entry current = new(bundled);

    internal IResult Latest(HttpResponse response)
    {
        var entry = current;
        response.Headers.CacheControl = "no-cache";
        return Results.Bytes(entry.Json, "application/json", entityTag: entry.Tag);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!settings.RefreshCouncilResults) return;
        try
        {
            var file = CacheFile();
            if (file.Exists && file.Length <= CouncilSnapshot.Limit)
                Accept(await File.ReadAllBytesAsync(file.FullName, stoppingToken));
        }
        catch (Exception ex) when (Unavailable(ex))
        {
            logger.LogWarning("Using bundled Council results ({Cause}).", ex.GetType().Name);
        }

        using var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false
        }) { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = CouncilSnapshot.Limit };
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
        do
        {
            try
            {
                using var response = await client.GetAsync(Source, stoppingToken);
                if (response.StatusCode == HttpStatusCode.NotModified) continue;
                if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException();
                var bytes = await response.Content.ReadAsByteArrayAsync(stoppingToken);
                if (!bytes.AsSpan().SequenceEqual(current.Json) && !Accept(bytes)) continue;
                var file = CacheFile();
                var temporary = file.FullName + "." + Guid.NewGuid().ToString("N");
                try
                {
                    await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        await stream.WriteAsync(current.Json, stoppingToken);
                    File.Move(temporary, file.FullName, true);
                }
                finally { File.Delete(temporary); }
                client.DefaultRequestHeaders.IfNoneMatch.Clear();
                if (response.Headers.ETag is { } tag) client.DefaultRequestHeaders.IfNoneMatch.Add(tag);
            }
            catch (Exception ex) when (Unavailable(ex) || ex is HttpRequestException or OperationCanceledException)
            {
                stoppingToken.ThrowIfCancellationRequested();
                logger.LogWarning("Keeping the last verified Council results ({Cause}).", ex.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private bool Accept(byte[] bytes)
    {
        var next = CouncilSnapshot.Read(bytes);
        if (!next.Advances(current.Data)) return false;
        current = new(next);
        return true;
    }

    private FileInfo CacheFile()
    {
        cache.Create();
        var file = new FileInfo(Path.Combine(cache.FullName, "council-results.json"));
        if (new DirectoryInfo(cache.FullName).LinkTarget is not null || file.LinkTarget is not null)
            throw new InvalidDataException("Invalid results cache path.");
        return file;
    }

    private static bool Unavailable(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException;
}
