using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace LocalGPT.Hyperlight;

/// <summary>Resolves, verifies and restores the Hyperlight payload shared by the app and Setup.</summary>
public sealed class HyperlightRuntimeBundle(string applicationDirectory, string packageDirectory, string executableName)
{
    internal const string ProtocolVersion = "0.19.1";
    internal const string CompilerSha256 = "CECF06AB5C65C3B7C05BAFE601BBBA61A45E4939889C5C51351E8817AC06F48D";
    private const string Manifest = "runtimes/manifest.json";
    private const string License = "licenses/Hyperlight-Unikraft-LICENSE.txt";
    private const long MaximumInstalledBytes = 750 * 1024 * 1024;

    private sealed record ReleasePackage(int Bytes, string Sha256, string ManifestSha256);
    private sealed record Bundle(string Directory, string? ManifestSha256, string? GuestDirectory = null);

    private string NativeRid { get; } = (OperatingSystem.IsWindows() ? "win" : OperatingSystem.IsLinux() ? "linux" :
        OperatingSystem.IsMacOS() ? "osx" : "unsupported") + "-" +
        RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant();
    private ReleasePackage? Package => NativeRid switch
    {
        // The published assets and their embedded manifests are pinned independently of GitHub metadata.
        "win-x64" => new(255549003, "15F3E54CAD2BC28676ECD97AA84534BDB46120CBFC0CE54237CA20EFDCC871D8", "25B5F5C54D4FC6D72C041031DAE78F802BEE181E97A5CD8F6061C82C94839F37"),
        "win-arm64" => new(248508458, "E6517442F121B6814E700FB4378CB09FEEDC3D87DAC04E2D2D6AA5919FB3D8A7", "783E3BEA50845EC81CDD18931A7499AA0C62D619CF2A009B19AE64E57BD2DCA1"),
        "linux-x64" => new(256197883, "F6B7E650D158E062BB3B0E545A55CA66693C3A244D06FBCA72A18D0A47551EC9", "771A925918BB31DAC252748F00D50BD273CF1DFB3061F485E79BF4939A7337C3"),
        "linux-arm64" => new(249203974, "9963AFE6E5A38E840739E5BEFED22ED5B89EDEDF4D3819661C39D7EB34EC35AE", "E52C2E1304B23A21C0DCB6C57E86162E3024BE74B8B8951999E10EBF81D1CF05"),
        "osx-arm64" => new(248767703, "C1765F1C556900421F4B0CBDC9313CC81627FF555DBBE9BD67EC17045498591F", "1178A03DC1164AB1F75C04D38BAB4869A19476A213EB76A9CCFB79C69B59F036"),
        _ => null
    };

    internal bool Supported => Package is not null;
    internal string? PackageName => Supported ? $"LocalGPT.Hyperlight.{NativeRid}.{ProtocolVersion}.nupkg" : null;
    private string RecoveredDirectory => Path.Combine(packageDirectory, ProtocolVersion, NativeRid);
    private Bundle Packaged => new(Path.Combine(applicationDirectory, "hyperlight"), null);
    private Bundle Downloaded => Packaged with { GuestDirectory = RecoveredDirectory + "-guests" };
    private string Launcher => "bin/" + executableName;

    private string[] RuntimeIds { get; } = ["python", "dotnet-jit", "powershell", "node", "quickjs", "php", "java", "bash"];
    private IEnumerable<string> RequiredFiles =>
        new[] { Launcher, Manifest, "wabt/wabt.js", "wabt/LICENSE", License }.Concat(RuntimeIds.Select(Image));

    internal bool IsPresent(string runtime, bool launcherOverridden) => Supported && Candidates().Any(bundle =>
        File.Exists(PathFor(bundle, Manifest)) && File.Exists(PathFor(bundle, Image(runtime))) &&
        (launcherOverridden || File.Exists(PathFor(bundle, Launcher))));

    internal bool TryVerifyAll(CancellationToken cancellationToken)
    {
        var package = Package;
        return package is not null && (VerifyAll(Downloaded, cancellationToken) || VerifyAll(Packaged, cancellationToken) ||
            VerifyAll(new(RecoveredDirectory, package.ManifestSha256), cancellationToken));
    }

    internal (string Executable, string GuestImage, string GuestImageSha256, string? LauncherSha256) ResolveGuest(
        string runtime, string? launcherOverride)
    {
        return Resolve(bundle =>
        {
            using var manifest = ReadManifest(bundle);
            var image = Image(runtime);
            var expected = manifest.RootElement.GetProperty("Images").GetProperty(runtime).GetString();
            var imagePath = VerifyFile(bundle, image, expected);
            var launcherHash = launcherOverride is null ? VerifyLauncher(bundle, manifest.RootElement) : null;
            return (launcherOverride ?? PathFor(bundle, Launcher), imagePath, expected!.ToUpperInvariant(), launcherHash);
        });
    }

    internal string ResolveCompiler() => Resolve(bundle =>
    {
        using var manifest = ReadManifest(bundle);
        return VerifyFile(bundle, "wabt/wabt.js", CompilerSha256);
    });

    /// <summary>Install verified optional guests without modifying the signed application or replacing a working cache on failure.</summary>
    /// <param name="client">Client for anonymous pulls from GitHub Container Registry.</param>
    /// <param name="packagePath">Optional local legacy archive matched against its original independent digest.</param>
    /// <param name="logger">The calling workbench or installer logger.</param>
    /// <param name="cancellationToken">Stops installation before activation.</param>
    /// <param name="progress">Reports the current guest identifier to the active editor.</param>
    internal async Task RestoreAsync(HttpClient client, string? packagePath, ILogger logger, CancellationToken cancellationToken,
        IProgress<string>? progress = null)
    {
        try
        {
            var package = Package ?? throw new PlatformNotSupportedException(UnsupportedMessage);
            cancellationToken.ThrowIfCancellationRequested();
            var parent = Path.GetDirectoryName(RecoveredDirectory)!;
            Directory.CreateDirectory(parent);
            using var installLock = new FileStream(Path.Combine(parent, NativeRid + ".lock"),
                FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            if (packagePath is null && TryVerifyAll(cancellationToken)) return;
            var destination = packagePath is null ? Downloaded.GuestDirectory! : RecoveredDirectory;
            var staging = Path.Combine(parent, ".restore-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                var payload = Path.Combine(staging, "payload");
                Bundle candidate;
                if (packagePath is null)
                {
                    candidate = Downloaded with { GuestDirectory = payload };
                    Directory.CreateDirectory(Path.Combine(payload, "runtimes"));
                    using var catalog = typeof(HyperlightRuntimeBundle).Assembly.GetManifestResourceStream("LocalGPT.Hyperlight.inputs.json")
                        ?? throw new InvalidDataException("Missing guest catalog.");
                    using var pins = JsonDocument.Parse(catalog);
                    if (pins.RootElement.GetProperty("protocolVersion").GetString() != "v" + ProtocolVersion)
                        throw new InvalidDataException("Guest catalog version mismatch.");
                    var guests = pins.RootElement.GetProperty("guests");
                    var downloader = new HyperlightGuestDownload(client, logger);
                    string architecture = NativeRid.EndsWith("-arm64", StringComparison.Ordinal) ? "arm64" : "amd64";
                    long total = 0;
                    foreach (var runtime in RuntimeIds)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        progress?.Report(runtime);
                        var file = PathFor(candidate, Image(runtime));
                        await downloader.FetchAsync(runtime, guests.GetProperty(runtime), architecture, file, cancellationToken).ConfigureAwait(false);
                        total += new FileInfo(file).Length;
                        if (total > MaximumInstalledBytes) throw new InvalidDataException("Hyperlight guest set exceeds its size limit.");
                    }
                }
                else
                {
                    candidate = new Bundle(payload, package.ManifestSha256);
                    await using var stream = File.OpenRead(Path.GetFullPath(packagePath));
                    if (stream.Length != package.Bytes || !Matches(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false), package.Sha256))
                        throw new InvalidDataException("This offline package does not match the pinned legacy release for this host.");
                    stream.Position = 0;
                    using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                    await ExtractPayloadAsync(archive, candidate, cancellationToken).ConfigureAwait(false);
                    if (!OperatingSystem.IsWindows())
                        File.SetUnixFileMode(PathFor(candidate, Launcher),
                            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                }
                if (!VerifyAll(candidate, cancellationToken))
                    throw new InvalidDataException("The restored Hyperlight files failed integrity verification.");
                cancellationToken.ThrowIfCancellationRequested();
                var backup = staging + "-previous";
                if (Directory.Exists(destination)) Directory.Move(destination, backup);
                try { Directory.Move(payload, destination); }
                catch
                {
                    if (Directory.Exists(backup)) Directory.Move(backup, destination);
                    throw;
                }
                if (Directory.Exists(backup)) Directory.Delete(backup, recursive: true);
            }
            finally
            {
                Directory.Delete(staging, recursive: true);
            }
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning("Optional Hyperlight installation failed ({FailureType}).", failure.GetType().Name);
            throw;
        }
    }

    internal string UnsupportedMessage =>
        RuntimeInformation.ProcessArchitecture != RuntimeInformation.OSArchitecture
            ? "Use the native LocalGPT package for this host's architecture to run Hyperlight."
            : $"Hyperlight {ProtocolVersion} has no supported launcher for {NativeRid}. The browser C/C++ workbench is available separately.";

    private IEnumerable<Bundle> Candidates()
    {
        if (Directory.Exists(Downloaded.GuestDirectory)) yield return Downloaded;
        yield return Packaged;
        if (Package is { } package && Directory.Exists(RecoveredDirectory))
            yield return new(RecoveredDirectory, package.ManifestSha256);
    }

    private T Resolve<T>(Func<Bundle, T> resolve)
    {
        if (!Supported)
            throw new InvalidOperationException(UnsupportedMessage);
        foreach (var bundle in Candidates())
        {
            try { return resolve(bundle); }
            catch (Exception exception) when (IsBundleError(exception)) { }
        }
        throw new InvalidOperationException("Hyperlight files are missing or failed integrity verification. Open Install → Toolchains to download or repair the guests.");
    }

    private bool VerifyAll(Bundle bundle, CancellationToken cancellationToken)
    {
        try
        {
            if (RequiredFiles.Any(relative => !File.Exists(PathFor(bundle, relative))))
                return false;
            using var manifest = ReadManifest(bundle);
            var root = manifest.RootElement;
            VerifyLauncher(bundle, root);
            foreach (var runtime in RuntimeIds)
            {
                cancellationToken.ThrowIfCancellationRequested();
                VerifyFile(bundle, Image(runtime), root.GetProperty("Images").GetProperty(runtime).GetString());
            }
            VerifyFile(bundle, "wabt/wabt.js", CompilerSha256);
            return File.Exists(PathFor(bundle, License)) && File.Exists(PathFor(bundle, "wabt/LICENSE"));
        }
        catch (Exception exception) when (IsBundleError(exception)) { return false; }
    }

    private string VerifyLauncher(Bundle bundle, JsonElement root)
    {
        var expected = root.GetProperty("BinarySha256").GetString();
        var path = VerifyFile(bundle, Launcher, expected);
        if (!OperatingSystem.IsWindows() && (File.GetUnixFileMode(path) & UnixFileMode.UserExecute) == 0)
            throw new InvalidDataException("The Hyperlight launcher is not executable.");
        return expected!.ToUpperInvariant();
    }

    private JsonDocument ReadManifest(Bundle bundle)
    {
        var path = PathFor(bundle, Manifest);
        using var stream = File.OpenRead(path);
        if (stream.Length is < 2 or > 8192)
            throw new InvalidDataException("Invalid Hyperlight manifest size.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (bundle.ManifestSha256 is { } expected && !Matches(SHA256.HashData(bytes), expected))
            throw new InvalidDataException("The recovered Hyperlight manifest failed SHA-256 verification.");
        // Windows PowerShell may emit a UTF-8 BOM. Hash the original manifest before skipping it for JSON parsing.
        var jsonOffset = bytes.AsSpan().StartsWith("\uFEFF"u8) ? 3 : 0;
        var document = JsonDocument.Parse(bytes.AsMemory(jsonOffset));
        var root = document.RootElement;
        if (root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("Version", out var version) && version.ValueKind == JsonValueKind.String &&
            version.GetString() == "v" + ProtocolVersion &&
            root.TryGetProperty("TargetRuntimeIdentifier", out var target) && target.ValueKind == JsonValueKind.String &&
            target.GetString() == NativeRid)
            return document;
        document.Dispose();
        throw new InvalidDataException("The Hyperlight manifest has the wrong host target or protocol.");
    }

    private string VerifyFile(Bundle bundle, string relative, string? expected)
    {
        var path = PathFor(bundle, relative);
        using var stream = File.OpenRead(path);
        if (!Matches(SHA256.HashData(stream), expected))
            throw new InvalidDataException("Hyperlight file SHA-256 verification failed.");
        return path;
    }

    private async Task ExtractPayloadAsync(ZipArchive archive, Bundle bundle, CancellationToken cancellationToken)
    {
        const string prefix = "tools/hyperlight/";
        var remaining = new HashSet<string>(RequiredFiles, StringComparer.Ordinal);
        long total = 0;
        foreach (var entry in archive.Entries.Where(entry => entry.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = entry.FullName[prefix.Length..];
            var kind = (entry.ExternalAttributes >> 16) & 0xF000;
            if (!entry.FullName.StartsWith(prefix, StringComparison.Ordinal) || !remaining.Remove(name) ||
                kind is not (0 or 0x8000) || entry.Length <= 0 || entry.Length > MaximumInstalledBytes - total)
                throw new InvalidDataException("The Hyperlight package contains an invalid payload entry.");
            total += entry.Length;
            var path = PathFor(bundle, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await using var source = entry.Open();
            await using var output = new FileStream(path, FileMode.CreateNew);
            await CopyBoundedAsync(source, output, entry.Length, cancellationToken).ConfigureAwait(false);
        }
        if (remaining.Count != 0)
            throw new InvalidDataException("The Hyperlight package is incomplete.");
    }

    private async Task CopyBoundedAsync(Stream source, Stream output, long expected, CancellationToken cancellationToken)
    {
        var buffer = new byte[128 * 1024];
        long total = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
        {
            total += read;
            if (total > expected)
                throw new InvalidDataException("The Hyperlight payload exceeds its declared size.");
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
        }
        if (total != expected)
            throw new InvalidDataException("The Hyperlight payload ended before its declared size.");
    }

    private string PathFor(Bundle bundle, string relative) =>
        Path.Combine(relative.EndsWith(".cpio", StringComparison.Ordinal) ? bundle.GuestDirectory ?? bundle.Directory : bundle.Directory, relative);
    private string Image(string runtime) => "runtimes/" + runtime + ".cpio";
    private bool Matches(byte[] hash, string? expected) =>
        string.Equals(Convert.ToHexString(hash), expected, StringComparison.OrdinalIgnoreCase);
    private bool IsBundleError(Exception exception) => exception is IOException or UnauthorizedAccessException or
        JsonException or KeyNotFoundException or InvalidOperationException or InvalidDataException;
}
