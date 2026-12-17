using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Net.Http.Headers;
using LocalGPT.Learning;

namespace LocalGPT.PublicSite;

// Only the deployment can opt in. Requests can neither select a remote URL nor start a transfer.
internal sealed class ReleaseMirror(Products products, SiteSettings settings, ILogger<ReleaseMirror> logger) : BackgroundService
{
    private readonly ConcurrentDictionary<Download, FileInfo> ready = new();
    private readonly ConcurrentDictionary<Download, Download> installers = new();
    private readonly DirectoryInfo folder = new(Path.Combine(AppContext.BaseDirectory, "release-files"));

    internal Download? InstallerFor(Download setup) =>
        installers.TryGetValue(setup, out var installer) && IsReady(installer) ? installer : null;

    internal bool IsReady(Download asset) => ready.TryGetValue(asset, out var file) && ValidFile(file, asset);
    internal IResult Serve(Download asset)
    {
        if (!IsReady(asset)) return Results.NotFound();
        return Results.File(ready[asset].FullName, "application/octet-stream", asset.Name,
            entityTag: new EntityTagHeaderValue($"\"{asset.Sha256}\""), enableRangeProcessing: true);
    }

    private bool ValidFile(FileInfo file, Download asset)
    {
        var current = new FileInfo(file.FullName);
        return new DirectoryInfo(folder.FullName).LinkTarget is null &&
            current.Exists && current.LinkTarget is null && current.Length == asset.Bytes &&
            current.LastWriteTimeUtc == file.LastWriteTimeUtc;
    }

    private static readonly Dictionary<string, Download> BrowserFiles = BrowserHelperModelCatalog.Models
        .Where(BrowserHelperModelCatalog.MayMirror)
        .ToDictionary(model => model.MirrorPath!, model =>
            new Download(model.FileName, model.Label, model.Bytes, model.Sha256, model.DownloadUrl), StringComparer.Ordinal);

    internal string? ModelUrl(BrowserHelperModel model) =>
        model.MirrorPath is { } path && BrowserFiles.TryGetValue(path, out var file) && IsReady(file) ? path : null;

    internal IResult ServeModel(HttpContext context)
    {
        if (!BrowserFiles.TryGetValue(context.Request.Path.Value ?? "", out var file) || !IsReady(file))
            return Results.NotFound();
        context.Response.Headers.AccessControlAllowOrigin = "*";
        context.Response.Headers.Link = "</models/Apache-2.0.txt>; rel=\"license\", </models/NOTICE.txt>; rel=\"describedby\"";
        return Serve(file);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(MirrorAsync(false, stoppingToken), MirrorAsync(true, stoppingToken));

    private async Task MirrorAsync(bool models, CancellationToken stoppingToken)
    {
        if (!(models ? settings.MirrorBrowserModels : settings.MirrorReleases)) return;
        var pending = models ? BrowserFiles.Values.Select(asset => (product: products.Local, asset)).ToList()
                      : (from product in new[] { products.Local, products.Publisher }
                       from asset in product.Catalog.Downloads
                       where asset.Mirror is not null && asset.Bytes <= 2L * 1024 * 1024 * 1024
                       where AllowedSource(product, asset)
                       select (product, asset)).ToList();
        using var client = new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(15)
        });
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LocalGPT.Public/1.3");
        var buffer = new byte[128 * 1024];
        while (pending.Count > 0)
        {
            foreach (var (product, asset) in pending.ToArray())
            {
                stoppingToken.ThrowIfCancellationRequested();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                timeout.CancelAfter(TimeSpan.FromMinutes(30));
                try
                {
                    folder.Create();
                    if (new DirectoryInfo(folder.FullName).LinkTarget is not null) throw new InvalidDataException();
                    var file = new FileInfo(Path.Combine(folder.FullName, asset.Sha256 + "-" + asset.Name));
                    if (file.LinkTarget is not null) throw new InvalidDataException();
                    if (!file.Exists)
                        await FetchAsync(client, asset, file.FullName, buffer, models, timeout.Token);
                    else
                    {
                        if (file.Length != asset.Bytes) throw new InvalidDataException();
                        await using var input = file.OpenRead();
                        if (!(await SHA256.HashDataAsync(input, timeout.Token)).SequenceEqual(Convert.FromHexString(asset.Sha256)))
                            throw new InvalidDataException();
                    }
                    file.Refresh();
                    if (!ValidFile(file, asset)) throw new InvalidDataException();
                    ready[asset] = file;
                    pending.Remove((product, asset));
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException
                    or UnauthorizedAccessException or OperationCanceledException)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    // A redirect URL may contain a temporary download grant.
                    logger.LogWarning("Mirror unavailable for {Name} ({Cause}). Keeping release link.", asset.Name, ex.GetType().Name);
                    continue;
                }

                // A missing or malformed console must not disable the verified ZIP downloads.
                if (!WindowsInstaller.IsSetup(asset.Name)) continue;
                try
                {
                    var (installer, cached) = await WindowsInstaller.PrepareAsync(
                        ready[asset], asset, product.InstallerName, buffer, timeout.Token);
                    if (!ValidFile(cached, installer) || !IsReady(asset)) throw new InvalidDataException();
                    ready[installer] = cached;
                    installers[asset] = installer;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or BadImageFormatException
                    or UnauthorizedAccessException or OperationCanceledException or NotSupportedException)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    logger.LogWarning("Console unavailable for {Name} ({Cause}). Keeping ZIPs.", asset.Name, ex.GetType().Name);
                }
            }
            if (pending.Count > 0) await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }

    private static bool AllowedSource(ProductSite product, Download asset)
    {
        var prefix = product.Source + "/releases/download/";
        if (!asset.Mirror!.StartsWith(prefix, StringComparison.Ordinal)) return false;
        var parts = asset.Mirror[prefix.Length..].Split('/');
        return parts.Length == 2 && parts[1] == asset.Name && parts[0].StartsWith('v') &&
            parts[0].Length > 1 && parts[0].Skip(1).All(c => char.IsAsciiDigit(c) || c == '.');
    }

    private static async Task FetchAsync(HttpClient client, Download asset, string destination, byte[] buffer,
        bool models, CancellationToken token)
    {
        using var initial = await client.GetAsync(asset.Mirror, HttpCompletionOption.ResponseHeadersRead, token);
        if (initial.StatusCode != HttpStatusCode.Found ||
            initial.Headers.Location is not { IsAbsoluteUri: true, Scheme: "https", IsDefaultPort: true, UserInfo.Length: 0,
                Fragment.Length: 0 } target ||
            !(models ? target.IdnHost is "cdn-lfs.huggingface.co" or "cas-bridge.xethub.hf.co" ||
                       target.IdnHost.EndsWith(".cdn.hf.co", StringComparison.Ordinal)
                     : target.IdnHost is "release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
            throw new InvalidDataException();
        using var response = await client.GetAsync(target, HttpCompletionOption.ResponseHeadersRead, token);
        if (response.StatusCode != HttpStatusCode.OK ||
            (response.Content.Headers.ContentLength is long length && length != asset.Bytes))
            throw new InvalidDataException();

        await using var input = await response.Content.ReadAsStreamAsync(token);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".part";
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true);
        try
        {
            long bytes = 0;
            int count;
            while ((count = await input.ReadAsync(buffer, token)) != 0)
            {
                bytes += count;
                if (bytes > asset.Bytes) throw new InvalidDataException();
                hash.AppendData(buffer, 0, count);
                await output.WriteAsync(buffer.AsMemory(0, count), token);
            }
            if (bytes != asset.Bytes || !hash.GetHashAndReset().SequenceEqual(Convert.FromHexString(asset.Sha256)))
                throw new InvalidDataException();
            await output.DisposeAsync();
            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination);
        }
        catch
        {
            await output.DisposeAsync();
            File.Delete(temporary);
            throw;
        }
    }
}
