using System.Net;
using Microsoft.AspNetCore.Components.Server.Circuits;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Owns the desktop circuit's storage inventory. Re-evaluates the transport on reconnect.</summary>
/// <param name="http">Connection presented by the server, independent of browser parameters.</param>
/// <param name="platform">Host-specific naming and log location rules.</param>
/// <param name="provider">Resolves artifact roots only when the user opens Storage.</param>
/// <param name="logger">Reports failed operations without recording paths or contents.</param>
public sealed class UserStorageService(IHttpContextAccessor http, IPlatformRuntimeService platform, IServiceProvider provider, ILogger<UserStorageService> logger) : CircuitHandler
{
    /// <summary>True only for a local connection to the desktop listener.</summary>
    public bool IsDesktop { get; private set; }

    /// <inheritdoc />
    public override Task OnConnectionUpAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        try
        {
            IsDesktop = false;
            var context = http.HttpContext;
            IsDesktop = context?.Connection.RemoteIpAddress is { } remote && IPAddress.IsLoopback(remote)
                && context.Connection.LocalIpAddress is { } local && IPAddress.IsLoopback(local)
                && Uri.TryCreate(context.Request.Scheme + "://" + context.Request.Host, UriKind.Absolute, out var host)
                && host.IsLoopback;
            return base.OnConnectionUpAsync(circuit, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            IsDesktop = false;
            logger.LogError("Storage access check failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        try
        {
            IsDesktop = false;
            return base.OnConnectionDownAsync(circuit, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Storage disconnect failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Resolves the host's data, content and diagnostic locations without creating directories.</summary>
    /// <returns>Configured locations available on this computer.</returns>
    public IReadOnlyList<StorageLocation> Locations()
    {
        try
        {
            if (!IsDesktop) throw new UnauthorizedAccessException();
            var roots = new List<StorageLocation>
            {
                new("App data", LocalGptApplicationDataPaths.ResolveUserRoot()),
                new("Council files", provider.GetRequiredService<LocalGPT.Interfaces.ICouncilArtifactService>().ArtifactRoot, true),
                new("Generated media", provider.GetRequiredService<LocalGPT.Interfaces.ILocalAiArtifactService>().ArtifactRoot, true),
                new("Build files", provider.GetRequiredService<LocalGPT.Interfaces.IBuildDebugInventoryService>().ArtifactRoot, true),
                new("Document deliveries", LocalGptApplicationDataPaths.ResolveUserPath("OneWire", "PublisherDocumentDeliveries")),
                new("Media deliveries", LocalGptApplicationDataPaths.ResolveUserPath("OneWire", "PublisherMediaDeliveries"))
            };
            if (platform.ToolchainPlatform == ToolchainPlatformKind.MacOS)
                roots.Add(new("Launcher logs", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    "Library", "Logs", "LocalGPT")));
            return roots.Where(item => Directory.Exists(item.Path)).ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Storage locations unavailable ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Checks each directory in the path and rejects links, including junctions and redirected ancestors.</summary>
    /// <param name="path">Existing folder on this host.</param>
    /// <returns>Normalized absolute folder.</returns>
    private string CheckDirectory(string path)
    {
        try
        {
            if (!IsDesktop || !Path.IsPathFullyQualified(path)) throw new UnauthorizedAccessException();
            var folder = new DirectoryInfo(path);
            for (var item = folder; item != null; item = item.Parent)
                if (!item.Exists || (item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new UnauthorizedAccessException();
            return Path.TrimEndingDirectorySeparator(folder.FullName);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Storage folder unavailable ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Reads metadata only. A recursive scan is optional and can be canceled from the view.</summary>
    /// <param name="location">One of the resolved host locations.</param>
    /// <param name="path">Directory inside the location.</param>
    /// <param name="recursive">Include descendants if requested.</param>
    /// <param name="token">Cancels enumeration when navigating away.</param>
    /// <returns>At most 10,000 rows, with partial results marked.</returns>
    public async Task<StorageListing> BrowseAsync(StorageLocation location, string path, bool recursive, CancellationToken token)
    {
        try
        {
            if (!Locations().Contains(location)) throw new UnauthorizedAccessException();
            var root = CheckDirectory(location.Path);
            var folder = CheckDirectory(path);
            if (!string.Equals(root, folder, StringComparison.Ordinal) &&
                !folder.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new UnauthorizedAccessException();
            var parent = root == folder ? null : Directory.GetParent(folder)?.FullName;
            var rows = new List<StorageEntry>();
            var pending = new Queue<string>();
            pending.Enqueue(folder);
            var partial = false;
            while (pending.TryDequeue(out var directory))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    foreach (var item in new DirectoryInfo(CheckDirectory(directory)).EnumerateFileSystemInfos())
                    {
                        token.ThrowIfCancellationRequested();
                        if (rows.Count >= 10000) { partial = true; pending.Clear(); break; }
                        if ((item.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        var name = Path.GetRelativePath(folder, item.FullName);
                        if (item is DirectoryInfo)
                        {
                            if (recursive) pending.Enqueue(item.FullName);
                            rows.Add(new(name, item.FullName, "Folder", null, item.LastWriteTime));
                        }
                        else if (item is FileInfo file)
                        {
                            var kind = file.Extension.ToLowerInvariant() switch
                            {
                                ".log" or ".trace" => "Log",
                                ".db" or ".sqlite" or ".db-shm" or ".db-wal" => "Database",
                                ".gguf" or ".onnx" or ".safetensors" => "Model",
                                ".jpg" or ".jpeg" or ".png" or ".webp" or ".gif" => "Image",
                                ".mp3" or ".wav" or ".ogg" or ".m4a" => "Audio",
                                ".mov" or ".webm" or ".mp4" => "Video",
                                ".csv" or ".xlsx" or ".xls" or ".ods" => "Spreadsheet",
                                ".pdf" or ".docx" or ".md" or ".txt" or ".odt" => "Document",
                                _ => file.Extension.Length > 1 ? file.Extension[1..].ToUpperInvariant() : "File"
                            };
                            rows.Add(new(name, file.FullName, kind, file.Length, file.LastWriteTime));
                        }
                        if (rows.Count % 128 == 0) await Task.Yield();
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning("Storage scan skipped an unreadable location ({FailureType}).", ex.GetType().Name);
                    if (directory == folder && rows.Count == 0) throw;
                    partial = true;
                }
            }
            return new(folder, parent, rows.OrderBy(r => r.Bytes.HasValue).ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Name, StringComparer.Ordinal).ToArray(), rows.Sum(r => r.Bytes ?? 0), partial);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Storage listing failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Reads a bounded plain-text excerpt only inside a user content location.</summary>
    /// <param name="location">Chosen content root.</param>
    /// <param name="entry">Selected text, CSV or Markdown file.</param>
    /// <param name="token">Cancels reading on close.</param>
    /// <returns>Plain text for escaped rendering. Never renders markup.</returns>
    public async Task<string> PreviewAsync(StorageLocation location, StorageEntry entry, CancellationToken token)
    {
        try
        {
            if (!location.Content || !Locations().Contains(location)) throw new UnauthorizedAccessException();
            var root = CheckDirectory(location.Path);
            var file = new FileInfo(entry.Path);
            var directory = CheckDirectory(file.DirectoryName ?? string.Empty);
            if ((directory != root && !directory.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal)) ||
                (file.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.Device)) != 0 ||
                file.Extension.ToLowerInvariant() is not (".txt" or ".csv" or ".md"))
                throw new UnauthorizedAccessException();
            using var reader = new StreamReader(file.FullName);
            var buffer = new char[8192];
            var count = await reader.ReadBlockAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            return new string(buffer, 0, count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Storage preview unavailable ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Creates one explicitly requested child of the displayed folder. Selection grants no other operation.</summary>
    /// <param name="parent">Previously browsed directory, never the editable address field.</param>
    /// <param name="name">Single folder name supplied by the user.</param>
    /// <returns>Full path of the new directory, without changing the saved selection.</returns>
    public string CreateFolder(string parent, string name)
    {
        try
        {
            var directory = CheckDirectory(parent);
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name is "." or ".." ||
                name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Contains('/') || name.Contains('\\') ||
                name.Any(char.IsControl) || Path.IsPathRooted(name))
                throw new ArgumentException("Enter a single folder name.");
            if (platform.ToolchainPlatform == ToolchainPlatformKind.Windows)
            {
                var stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
                if (name.EndsWith('.') || stem is "CON" or "AUX" or "NUL" or "PRN" or "CONIN$" or "CONOUT$" ||
                    (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                     "123456789¹²³".Contains(stem[3])))
                    throw new ArgumentException("This name is reserved on Windows.");
            }
            var child = Path.Combine(directory, name);
            // Let the mounted filesystem decide case and normalization equivalence.
            if (File.Exists(child) || Directory.Exists(child) || new DirectoryInfo(child).LinkTarget != null)
                throw new IOException("An entry already exists.");
            Directory.CreateDirectory(child);
            return CheckDirectory(child);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
        {
            logger.LogWarning("Folder creation rejected ({FailureType}).", ex.GetType().Name);
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Folder creation failed ({FailureType}).", ex.GetType().Name);
            throw;
        }
    }
}
