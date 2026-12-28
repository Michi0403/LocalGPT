using LocalGPT.BusinessObjects;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace LocalGPT.Services;

/// <summary>Inspects local executable search order without invoking a tool.</summary>
public sealed partial class ToolchainEnvironmentService
{
    /// <inheritdoc />
    public ToolchainPathPreview PreviewPath(string executable, ToolchainPathPreview? draft = null,
        PathEdit action = PathEdit.Inspect, int index = -1)
    {
        try
        {
            var original = draft?.Original ?? Environment.GetEnvironmentVariable("PATH") ?? "";
            var text = draft?.Value ?? original;
            var parts = text.Length == 0 ? new List<string>() : text.Split(Path.PathSeparator).ToList();
            var file = executable.Trim().Trim('"');
            var absolute = Path.IsPathFullyQualified(file);
            var windows = platform.ToolchainPlatform == ToolchainPlatformKind.Windows;
            var name = Path.GetFileName(file);
            if (name is "" or "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                file.Contains(Path.PathSeparator) || file.Any(char.IsControl) || (!absolute && file != name) ||
                (windows && file.StartsWith(@"\\", StringComparison.Ordinal)))
                throw new ArgumentException("Choose a local tool name or an absolute executable.");
            string[] names = windows && !Path.HasExtension(name)
                ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".COM;.EXE;.BAT;.CMD").Split(';')
                    .Where(s => s.StartsWith('.') && s.Skip(1).All(char.IsAsciiLetterOrDigit)).Select(s => name + s).ToArray()
                : [name];
            var folder = absolute ? Path.GetDirectoryName(file) : null;
            switch (action)
            {
                case PathEdit.Append:
                    if (folder is null || !platform.IsExecutableFile(file))
                        throw new ArgumentException("Select an installed executable.");
                    parts.Add(folder);
                    break;
                case PathEdit.Earlier:
                case PathEdit.Later:
                    var target = index + (action == PathEdit.Earlier ? -1 : 1);
                    (parts[target], parts[index]) = (parts[index], parts[target]);
                    break;
                case PathEdit.Remove:
                    parts.RemoveAt(index);
                    break;
            }

            var seen = new HashSet<string>(platform.PathComparer);
            var rows = new List<ToolchainPathRow>();
            foreach (var raw in parts)
            {
                var path = windows ? raw.Trim('"') : raw;
                var local = Path.IsPathFullyQualified(path) && !(windows && path.StartsWith(@"\\", StringComparison.Ordinal));
                var normalized = local ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) : path;
                var duplicate = local && !seen.Add(normalized);
                if (action == PathEdit.Deduplicate && duplicate)
                    continue;
                var exists = local && Directory.Exists(path);
                var match = exists ? names.Select(item => Path.Combine(path, item)).FirstOrDefault(platform.IsExecutableFile) : null;
                rows.Add(new(raw, local, exists, duplicate, match));
            }

            return new(original, string.Join(Path.PathSeparator, rows.Select(row => row.Directory)), file, rows,
                rows.FirstOrDefault(row => row.Match is not null)?.Match,
                folder is not null && !seen.Contains(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))) && platform.IsExecutableFile(file));
        }
        catch (ArgumentException)
        {
            logger.LogWarning("Invalid PATH entry or executable selection.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError("PATH inspection failed ({Type}).", exception.GetType().Name);
            throw;
        }
    }
}

/// <summary>Acquires the pinned GitHub CLI without invoking a shell or installer.</summary>
public sealed partial class ToolchainAcquisitionService
{
    /// <summary>Release corresponding to the audited digests.</summary>
    private const string CliVersion = "2.108.0";

    /// <inheritdoc />
    public GitHubCliPackage? GetGitHubCliPackage()
    {
        try
        {
            var os = platform.ProviderBootstrapToken;
            var arch = RuntimeInformation.ProcessArchitecture;
            var hash = (os, arch) switch
            {
                ("linux", Architecture.X64) => "09e70fd99387e52be0194131aafbac111d3404970ccc0a936f77654bba5f691e",
                ("linux", Architecture.Arm64) => "46bb1b078dc84ce817b6a14dc1eeb3e1d7c7e6c16f61a84b73ed8a2f4466df02",
                ("macos", Architecture.X64) => "6cbee34b495083414c5d24539741b1cd0628ac96f8ee1007ca205f1a4a3f50c4",
                ("macos", Architecture.Arm64) => "1d64e18a3b08c9c22109179b4c7e71efee59851afdcf36a67f0dbedbb77dc509",
                ("windows", Architecture.X64) => "fbf16c540c4c167fd0b55da15e52cd62ee47a36bdb54e3092583699eff301ef7",
                ("windows", Architecture.Arm64) => "b5c83ab9c836e89ebbe779902495565903b9eddf98688c7bf4af8898693c087e",
                _ => null
            };
            if (hash is null) return null;
            var stem = $"gh_{CliVersion}_{(os == "macos" ? "macOS" : os)}_{(arch == Architecture.X64 ? "amd64" : "arm64")}";
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!Path.IsPathFullyQualified(home)) return null;
            var file = os == "windows" ? LocalGptApplicationDataPaths.ResolveUserPath("bin", "gh.exe")
                : Path.Combine(home, ".local", "bin", "gh");
            return new(stem + (os == "linux" ? ".tar.gz" : ".zip"), os == "windows" ? "bin/gh.exe" : stem + "/bin/gh",
                hash, file, Path.Exists(file) || new FileInfo(file).LinkTarget is not null);
        }
        catch (Exception exception)
        {
            logger.LogError("GitHub CLI target inspection failed ({Type}).", exception.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task VerifyGitHubCliAsync(bool install, bool confirmed, CancellationToken cancellationToken)
    {
        try
        {
            if (!confirmed) throw new InvalidOperationException("Review the selected action first.");
            var package = GetGitHubCliPackage() ?? throw new PlatformNotSupportedException();
            if (install && package.Present) throw new IOException("Destination occupied.");
            using var client = httpClientFactory.CreateClient("LocalGPTToolchainAcquisition");
            client.MaxResponseContentBufferSize = 20 * 1024 * 1024;
            using var response = await client.GetAsync($"https://github.com/cli/cli/releases/download/v{CliVersion}/{package.Archive}", cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var data = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps ||
                !Convert.ToHexStringLower(SHA256.HashData(data)).Equals(package.Digest, StringComparison.Ordinal))
                throw new InvalidDataException("Release verification failed.");

            using var archive = new MemoryStream(data, writable: false);
            using var binary = new MemoryStream();
            if (package.Archive.EndsWith(".zip", StringComparison.Ordinal))
            {
                using var zip = new ZipArchive(archive, ZipArchiveMode.Read);
                var entry = zip.Entries.Single(e => e.FullName == package.Member);
                if (((entry.ExternalAttributes >> 16) & 0xF000) != 0x8000 || entry.Length is <= 0 or > 67108864)
                    throw new InvalidDataException();
                await using var input = await entry.OpenAsync(cancellationToken).ConfigureAwait(false);
                await input.CopyToAsync(binary, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                using var gzip = new GZipStream(archive, CompressionMode.Decompress);
                using var reader = new TarReader(gzip);
                while (await reader.GetNextEntryAsync(cancellationToken: cancellationToken).ConfigureAwait(false) is { } entry)
                {
                    if (entry.Name != package.Member) continue;
                    if (binary.Length > 0 || entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile) ||
                        entry.Length is <= 0 or > 67108864 || entry.DataStream is null)
                        throw new InvalidDataException();
                    await entry.DataStream.CopyToAsync(binary, cancellationToken).ConfigureAwait(false);
                }
            }

            if (binary.Length is <= 0 or > 67108864) throw new InvalidDataException();
            if (!install) return;
            Directory.CreateDirectory(Path.GetDirectoryName(package.Destination)!);
            var stage = package.Destination + "." + Guid.NewGuid().ToString("N");
            var owned = false;
            try
            {
                await using (var output = platform.CreatePrivateFile(stage, executable: true))
                {
                    owned = true;
                    binary.Position = 0;
                    await binary.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                }
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(stage, package.Destination, overwrite: false);
                owned = false;
            }
            finally
            {
                if (owned) File.Delete(stage);
            }
        }
        catch (OperationCanceledException)
        {
            logger.LogDebug("GitHub CLI acquisition cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning("GitHub CLI acquisition stopped ({Type}).", exception.GetType().Name);
            throw;
        }
    }
}
