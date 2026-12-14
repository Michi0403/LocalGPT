using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace LocalGPT.Helper;

internal enum ReleaseSource { Auto, GitHub, Website }

/// <summary>Acquire the two Windows archives before the existing installer validates and installs them.</summary>
internal sealed class WindowsReleaseDownloads(ILogger logger, CancellationToken cancellation, HttpMessageHandler? transport = null) : IDisposable
{
    private const string Website = "https://localgptbymichi0403.legendarymichi.eu/downloads/windows/";
    private DirectoryInfo? scratch;
    private Version? mirrorVersion;
    private readonly List<string> ownedFiles = [];

    internal static ReleaseSource Parse(string value) => value.ToLowerInvariant() switch
    {
        "auto" => ReleaseSource.Auto,
        "github" => ReleaseSource.GitHub,
        "website" => ReleaseSource.Website,
        _ => throw new ArgumentException("--release-source expects auto, github or website.")
    };

    internal async Task<(string App, string Setup)> AcquireAsync(
        ReleaseSource source, string appAsset, string setupAsset, string appPath, string setupPath,
        bool localApp, bool localSetup, Func<bool, Task> existingDownload)
    {
        bool windows = (appAsset is "winx64.zip" or "winx86.zip" or "winarm64.zip") && setupAsset == "setup" + appAsset;
        if (!windows && source == ReleaseSource.Website && !(localApp && localSetup))
            throw new PlatformNotSupportedException("The website source is available for Windows releases only.");

        // Preserve the established local override, direct download and GitHub API paths.
        // On a network failure reacquire both remote files. Never mix a cached GitHub
        // partial with the mirror, or replace a caller-supplied offline file.
        bool setup = false, appReady = false;
        if (source != ReleaseSource.Website || (localApp && localSetup))
        {
            try
            {
                cancellation.ThrowIfCancellationRequested();
                await existingDownload(false).ConfigureAwait(false);
                appReady = true;
                setup = true;
                cancellation.ThrowIfCancellationRequested();
                await existingDownload(true).ConfigureAwait(false);
                return (appPath, setupPath);
            }
            catch (Exception ex) when (source == ReleaseSource.Auto && windows &&
                !(setup ? localSetup : localApp) && !cancellation.IsCancellationRequested && Unavailable(ex))
            {
                logger.LogWarning("GitHub release download unavailable. Trying the official website.");
            }
        }

        cancellation.ThrowIfCancellationRequested();
        if (localApp && !appReady) await existingDownload(false).ConfigureAwait(false);
        if (localSetup) await existingDownload(true).ConfigureAwait(false);
        scratch = Directory.CreateTempSubdirectory("release-");
        using var client = new HttpClient(transport ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        if (!localApp) appPath = await DownloadAsync(client, appAsset).ConfigureAwait(false);
        if (!localSetup) setupPath = await DownloadAsync(client, setupAsset).ConfigureAwait(false);
        cancellation.ThrowIfCancellationRequested();
        var app = Identity(appPath, appAsset);
        var installer = Identity(setupPath, setupAsset);
        if (app != installer) throw new InvalidDataException("Application and setup are from different builds.");
        mirrorVersion = app.Release;
        return (appPath, setupPath);
    }

    private static bool Unavailable(Exception ex) => ex switch
    {
        HttpRequestException or HttpIOException or TimeoutException or OperationCanceledException => true,
        IOException { InnerException: { } inner } => Unavailable(inner),
        _ => false
    };

    internal void CheckInstalledVersion(string installRoot, string runtime)
    {
        cancellation.ThrowIfCancellationRequested();
        if (mirrorVersion is null) return;
        var marker = Path.Combine(installRoot, runtime, "RELEASE-VERSION.txt");
        if (File.Exists(marker) && Version.TryParse(File.ReadAllText(marker).Trim(), out var current) && current > mirrorVersion)
            throw new InvalidDataException("The website release is older than the installed release.");
    }

    private async Task<string> DownloadAsync(HttpClient client, string name)
    {
        logger.LogInformation("Downloading {Asset} from the official website.", name);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromMinutes(30));
        var token = deadline.Token;
        using var response = await client.GetAsync(Website + name + "/file", HttpCompletionOption.ResponseHeadersRead, token)
            .ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.OK ||
            response.Content.Headers.ContentLength is not long length || length is <= 0 or > 2147483648L ||
            response.Headers.ETag is not { IsWeak: false, Tag: { Length: 66 } tag } ||
            !tag[1..^1].All(char.IsAsciiHexDigit))
            throw new InvalidDataException("Missing or invalid website download size or SHA-256.");

        string target = Path.Combine(scratch!.FullName, name);
        await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, true);
        ownedFiles.Add(target);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[131072];
        long received = 0;
        int progress = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            received += count;
            if (received > length) throw new InvalidDataException("Oversized website download.");
            hash.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), token).ConfigureAwait(false);
            if (received * 10 / length > progress)
            {
                progress = (int)(received * 10 / length);
                logger.LogInformation("{Asset} downloaded {Percent}%.", name, progress * 10);
            }
        }
        if (received != length || !Convert.ToHexString(hash.GetHashAndReset()).Equals(tag[1..^1], StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Website download size or SHA-256 mismatch.");
        return target;
    }

    private static (Version Release, string Source) Identity(string path, string name)
    {
        using var zip = ZipFile.OpenRead(path);
        string Read(string marker)
        {
            var entry = zip.GetEntry(Path.GetFileNameWithoutExtension(name) + "/" + marker);
            if (entry is null || entry.Length is <= 0 or > 128) throw new InvalidDataException("Invalid release marker.");
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd().Trim();
        }
        var source = Read("SOURCE-SHA256.txt");
        if (source.Length != 64 || !source.All(char.IsAsciiHexDigit) ||
            !Version.TryParse(Read("RELEASE-VERSION.txt"), out var version) || version.Build < 0)
            throw new InvalidDataException("Invalid website release identity.");
        return (version, source.ToUpperInvariant());
    }

    public void Dispose()
    {
        if (scratch is null) return;
        try
        {
            foreach (var file in ownedFiles) File.Delete(file);
            scratch.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not remove the temporary website downloads.");
        }
    }
}
