using System;
using System.Formats.Tar;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace LocalGPT.Hyperlight;

/// <summary>Fetches a pinned public guest layer only during an explicit Toolchains or Setup request.</summary>
/// <param name="client">The caller's HTTPS client without application credentials.</param>
/// <param name="logger">The owning setup or workbench logger. Never log bearer tokens or redirect URLs.</param>
internal sealed class HyperlightGuestDownload(HttpClient client, ILogger logger)
{
    private const int MaximumLayer = 96 * 1024 * 1024;
    private const int MaximumImage = 240 * 1024 * 1024;

    /// <summary>Verify the registry layer and its single regular image before accepting a new staging file.</summary>
    /// <param name="name">Guest identifier from the built-in allowlist.</param>
    /// <param name="pins">Per-architecture digests embedded in the running assembly.</param>
    /// <param name="architecture">OCI architecture of the local host.</param>
    /// <param name="destination">Fresh path chosen by the caller inside the staged installation.</param>
    /// <param name="token">Cancels both transfer and extraction.</param>
    internal async Task FetchAsync(string name, JsonElement pins, string architecture, string destination, CancellationToken token)
    {
        try
        {
            string repository = "hyperlight-dev/hyperlight-unikraft/" + name;
            var digest = pins.GetProperty("layers").GetProperty(architecture).GetString();
            var expected = pins.GetProperty("images").GetProperty(architecture).GetString();
            if (digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
                expected is not { Length: 64 })
                throw new InvalidDataException("Invalid guest pins.");

            string scope = Uri.EscapeDataString($"repository:{repository}:pull");
            using var auth = await client.GetAsync($"https://ghcr.io/token?service=ghcr.io&scope={scope}",
                HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            auth.EnsureSuccessStatusCode();
            await auth.Content.LoadIntoBufferAsync(65536, token).ConfigureAwait(false);
            using var grant = JsonDocument.Parse(await auth.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://ghcr.io/v2/{repository}/blobs/{digest}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", grant.RootElement.GetProperty("token").GetString());
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaximumLayer)
                throw new InvalidDataException("Guest download exceeds the layer size limit.");

            await using var archive = new FileStream(destination + ".layer", FileMode.CreateNew, FileAccess.ReadWrite,
                FileShare.None, 131072, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
            await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            await CopyVerifiedAsync(input, archive, MaximumLayer, digest[7..], token).ConfigureAwait(false);
            archive.Position = 0;
            await using var gzip = new GZipStream(archive, CompressionMode.Decompress);
            await using var tar = new TarReader(gzip);
            var entry = await tar.GetNextEntryAsync(cancellationToken: token).ConfigureAwait(false);
            if (entry is not { Name: "initrd.cpio", EntryType: TarEntryType.RegularFile or TarEntryType.V7RegularFile,
                Length: > 0 and <= MaximumImage, DataStream: { } image } || !string.IsNullOrEmpty(entry.LinkName))
                throw new InvalidDataException("Unexpected Hyperlight guest entry.");
            await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                131072, FileOptions.Asynchronous);
            await CopyVerifiedAsync(image, output, MaximumImage, expected, token).ConfigureAwait(false);
            if (output.Length != entry.Length || await tar.GetNextEntryAsync(cancellationToken: token).ConfigureAwait(false) is not null)
                throw new InvalidDataException("Unexpected additional or incomplete guest data.");
            logger.LogInformation("Verified Hyperlight guest {Guest} for {Architecture}.", name, architecture);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception failure)
        {
            logger.LogWarning("Hyperlight guest {Guest} download stopped ({FailureType}).", name, failure.GetType().Name);
            throw new InvalidDataException($"Unable to download and verify the {name} guest.");
        }
    }

    /// <summary>Stream a bounded layer or image into an exclusively owned file, checking its pinned digest.</summary>
    private async Task CopyVerifiedAsync(Stream source, Stream output, int limit, string expected, CancellationToken token)
    {
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = new byte[131072];
            int read;
            while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) > 0)
            {
                if (read > limit) throw new InvalidDataException("Hyperlight size limit exceeded.");
                limit -= read;
                hash.AppendData(buffer, 0, read);
                await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
            }
            if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Hyperlight digest mismatch.");
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning("Hyperlight transfer rejected ({FailureType}).", failure.GetType().Name);
            throw;
        }
    }
}
