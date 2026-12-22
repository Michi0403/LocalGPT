using System.Net;
using System.Security.Cryptography;
using LocalGPT.Learning;

namespace LocalGPT.Services;

/// <summary>Identifies one verified download for manual review in Learning exchange.</summary>
public sealed record TrainingReceipt(string InstallationId, string Folder, string Format, string Author, string License, string Origin);

internal sealed record OnlineTraining(string Source, TrainingCatalog Catalog);
internal sealed record StagedTraining(string Folder, LearningExchange.Source Metadata, TrainingPack Pack);

internal sealed class TrainingDownloads(ILogger<TrainingDownloads> diagnosticLogger, OnlineSources sources, SourceHttp http, LearningExchange exchange)
{
    internal const string Official = "https://localgptbymichi0403.legendarymichi.eu/training/catalog.json";
    internal string[] Sources()
    {
        try
        {
            return [Official, ..sources.Read().Catalogs];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TrainingDownloads.Sources failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Subscribe(string url)
    {
        try
        {
            var source = http.Endpoint(url.Trim()).AbsoluteUri;
            if (!source.EndsWith("/catalog.json", StringComparison.Ordinal)) throw new InvalidDataException();
            if (source != Official)
                sources.Update(s => s with { Catalogs = s.Catalogs.Append(source).Distinct().ToArray() });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TrainingDownloads.Subscribe failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Remove(string source)
    {
        try
        {
            sources.Update(s => s with { Catalogs = s.Catalogs.Where(c => c != source).ToArray() });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TrainingDownloads.Remove failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Uri Validate(string source)
    {
        try
        {
            return Sources().Contains(source) && source.EndsWith("/catalog.json", StringComparison.Ordinal)
        ? http.Endpoint(source) : throw new InvalidOperationException("Refresh the source list.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TrainingDownloads.Validate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<OnlineTraining> ReadAsync(string source, CancellationToken token)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var request = new HttpRequestMessage(HttpMethod.Get, Validate(source));
            using var response = await http.SendAsync(request, timeout.Token);
            if (response.StatusCode != HttpStatusCode.OK) throw new InvalidDataException();
            await response.Content.LoadIntoBufferAsync(TrainingCatalog.Limit, timeout.Token);
            var catalog = TrainingCatalog.Parse(await response.Content.ReadAsByteArrayAsync(timeout.Token));
            return new(source, catalog);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TrainingDownloads.ReadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<StagedTraining> DownloadAsync(OnlineTraining view, TrainingPack pack, CancellationToken token)
    {
        try
        {
            if (!view.Catalog.Packs.Any(p => ReferenceEquals(p, pack))) throw new InvalidDataException();
            var index = Validate(view.Source);
            var origin = new Uri(index, $"{pack.Id}/{pack.Version}/");
            var metadata = new LearningExchange.Source(pack.Format, pack.Author, pack.License,
                origin.AbsoluteUri.Length <= 160 ? origin.AbsoluteUri : index.GetLeftPart(UriPartial.Authority));
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(20));
            var folder = await exchange.StageAsync(pack, metadata, async (file, output, ct) =>
            {
                var url = new Uri(index, pack.PathFor(file));
                if (!new Uri(index, "./").IsBaseOf(url)) throw new InvalidDataException();
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                using var response = await http.SendAsync(request, ct);
                if (response.StatusCode != HttpStatusCode.OK ||
                    response.Content.Headers.ContentLength is long length && length != file.Bytes)
                    throw new InvalidDataException();
                await using var input = await response.Content.ReadAsStreamAsync(ct);
                using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[65536];
                long total = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, ct)) != 0)
                {
                    if ((total += read) > file.Bytes) throw new InvalidDataException();
                    digest.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                }
                if (total != file.Bytes || !file.Sha256.Equals(Convert.ToHexString(digest.GetHashAndReset()), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Training file verification failed.");
            }, timeout.Token);
            return new(folder, metadata, pack);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("TrainingDownloads.DownloadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

public sealed partial class LearningExchange
{
    internal async Task<string> StageAsync(TrainingPack pack, Source metadata,
        Func<TrainingFile, Stream, CancellationToken, Task> copy, CancellationToken token)
    {
        ValidateSource(metadata);
        Prepare();
        var name = $"web-{pack.Id[..Math.Min(32, pack.Id.Length)]}-{Guid.NewGuid():N}";
        var source = Path.Combine(Area("staging", true), name);
        var target = Path.Combine(Area("incoming"), name);
        Directory.CreateDirectory(source);
        Check(source, true);
        try
        {
            foreach (var file in pack.Files)
            {
                if (!Members(metadata.Format).Contains(file.Name)) throw new InvalidDataException();
                var path = Path.Combine(source, file.Name);
                await using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true))
                    await copy(file, stream, token);
                if (pack.Examples)
                    TrainingCatalog.CheckExamples(await ReadLimitedAsync(path, 16 * 1024 * 1024, token), pack.Rows);
            }
            token.ThrowIfCancellationRequested();
            Directory.Move(source, target);
            return name;
        }
        catch
        {
            diagnosticLogger.LogError("LearningExchange.StageAsync failed.");

            Directory.Delete(source, recursive: true);
            throw;
        }
    }
}
