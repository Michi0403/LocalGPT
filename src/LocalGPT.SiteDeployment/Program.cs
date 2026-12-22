using System.IO.Compression;
using System.Security.Cryptography;

// Separate, operator-installed CLI. No listener or credentials, and no execution of code in a package.
try
{
    if (args is ["pack", var published, var outbox])
        await PackAsync(new DirectoryInfo(published), new DirectoryInfo(outbox));
    else if (args is ["select", var digest] && !OperatingSystem.IsWindows())
        await SelectAsync(new DirectoryInfo(AppContext.BaseDirectory).Parent!, digest);
    else throw new ArgumentException();
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"Site deployment stopped ({error.GetType().Name}). Check the package, approval and directory permissions.");
    return 1;
}

static void Check(bool accepted)
{
    if (!accepted) throw new InvalidDataException();
}

static void CheckDirectory(DirectoryInfo directory) =>
    Check(directory.Exists && directory.LinkTarget is null && !directory.Attributes.HasFlag(FileAttributes.ReparsePoint));

static IEnumerable<FileInfo> Files(DirectoryInfo root)
{
    CheckDirectory(root);
    foreach (var item in root.EnumerateFileSystemInfos().OrderBy(x => x.Name, StringComparer.Ordinal))
    {
        Check(item.LinkTarget is null && !item.Attributes.HasFlag(FileAttributes.ReparsePoint));
        if (item is DirectoryInfo directory)
        {
            foreach (var file in Files(directory)) yield return file;
        }
        else if (item is FileInfo file && !file.Extension.Equals(".pdb", StringComparison.OrdinalIgnoreCase))
            yield return file;
    }
}

static async Task PackAsync(DirectoryInfo source, DirectoryInfo destination)
{
    CheckDirectory(destination);
    var files = Files(source).ToArray();
    var temporary = Path.Combine(destination.FullName, $".site-{Guid.NewGuid():N}.part");
    await using var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    try
    {
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var file in files)
            {
                var path = Path.GetRelativePath(source.FullName, file.FullName).Replace('\\', '/');
                var entry = zip.CreateEntryFromFile(file.FullName, path);
                // Plesk serves public assets through a separate web server account. A private
                // build umask must not make images, modules or compressed variants unreadable.
                if (path.StartsWith("wwwroot/", StringComparison.Ordinal))
                    entry.ExternalAttributes = (0x81A4 << 16); // regular file, 0644
            }
        Check(stream.Length <= 536870912);
        stream.Position = 0;
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
            Validate(zip);
        stream.Position = 0;
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(stream));
        var name = $"site-{digest}.zip";
        var size = stream.Length;
        await stream.DisposeAsync();
        File.Move(temporary, Path.Combine(destination.FullName, name), overwrite: false);
        Console.WriteLine($"{name}  {size} bytes  SHA256 {digest}");
    }
    finally
    {
        await stream.DisposeAsync();
        if (File.Exists(temporary)) File.Delete(temporary);
    }
}

static void Validate(ZipArchive zip)
{
    Check(zip.Entries.Count is > 0 and <= 20000);
    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    long total = 0;
    foreach (var entry in zip.Entries)
    {
        var path = entry.FullName;
        Check(path.Length is > 0 and < 1024 && !path.Contains('\\') && !path.Contains(':') &&
            !path.Any(char.IsControl) && !Path.IsPathRooted(path) &&
            path.Split('/').All(part => part.Length > 0 && !part.StartsWith('.') && !part.EndsWith(' ') && !part.EndsWith('.')) &&
            names.Add(path) && ((entry.ExternalAttributes >> 16) & 0xf000) is 0 or 0x8000 &&
            (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) == 0 &&
            entry.Length <= 536870912 && (total += entry.Length) <= 1073741824);
        Check(path.StartsWith("wwwroot/", StringComparison.Ordinal) || path.StartsWith("downloads/", StringComparison.Ordinal) ||
            path.EndsWith(".dll", StringComparison.Ordinal) || path.StartsWith("LocalGPT.Public.", StringComparison.Ordinal) ||
            path is "catalog.json" or "docfx.zip" or "web.config" or "publisherstudio.json" or "publisherstudio-docfx.zip" ||
            path.StartsWith("publisherstudio/downloads/", StringComparison.Ordinal));
        Check(!path.EndsWith(".key", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".pem", StringComparison.OrdinalIgnoreCase));
    }
    foreach (var required in new[] { "LocalGPT.Public.dll", "LocalGPT.Public.runtimeconfig.json", "LocalGPT.Public.deps.json",
        "catalog.json", "docfx.zip", "wwwroot/site.css" })
        Check(zip.GetEntry(required) is { Length: > 0 });
    Check(!names.Contains("LocalGPT.dll") && !names.Contains("Renci.SshNet.dll"));
}

static async Task SelectAsync(DirectoryInfo root, string digest)
{
    Check(digest.Length == 64 && digest.All(char.IsAsciiHexDigit) && digest == digest.ToUpperInvariant());
    CheckDirectory(root);
    foreach (var name in new[] { "incoming", "approved", "releases" })
        CheckDirectory(new DirectoryInfo(Path.Combine(root.FullName, name)));
    var approved = new FileInfo(Path.Combine(root.FullName, "approved", digest));
    // The operator owns approved/ independently of the SFTP account. Only the exact digest is eligible.
    Check(approved.Exists && approved.LinkTarget is null && approved.Length <= 66 &&
        (await File.ReadAllTextAsync(approved.FullName)).TrimEnd('\r', '\n') == digest);
    var package = new FileInfo(Path.Combine(root.FullName, "incoming", $"site-{digest}.zip"));
    Check(package.Exists && package.LinkTarget is null && package.Length is > 0 and <= 536870912);
    var releases = Path.Combine(root.FullName, "releases");
    using var gate = File.Open(Path.Combine(releases, ".select.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    var id = Guid.NewGuid().ToString("N");
    var copy = Path.Combine(releases, ".candidate-" + id);
    // Extract the same private bytes that were verified, even if a separate SFTP session replaces its source.
    await using var verified = new FileStream(copy, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
        81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
    await using (var input = package.OpenRead())
    {
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer)) > 0)
        {
            Check(verified.Length + read <= 536870912);
            await verified.WriteAsync(buffer.AsMemory(0, read));
        }
    }
    verified.Position = 0;
    Check(CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(verified), Convert.FromHexString(digest)));
    verified.Position = 0;
    using var zip = new ZipArchive(verified, ZipArchiveMode.Read, leaveOpen: true);
    Validate(zip);
    var release = Directory.CreateDirectory(Path.Combine(releases, digest + "-" + id));
    CheckDirectory(release);
    foreach (var item in zip.Entries)
    {
        var path = Path.GetFullPath(item.FullName, release.FullName);
        Check(path.StartsWith(release.FullName + Path.DirectorySeparatorChar, StringComparison.Ordinal));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await using var output = File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await using var input = item.Open();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer)) > 0)
        {
            Check(output.Length + read <= item.Length);
            await output.WriteAsync(buffer.AsMemory(0, read));
        }
        Check(output.Length == item.Length);
    }
    var current = Path.Combine(releases, "current");
    var existing = new DirectoryInfo(current);
    if (existing.LinkTarget is null) Check(!File.Exists(current) && !existing.Exists);
    var next = Path.Combine(releases, ".next-" + id);
    Directory.CreateSymbolicLink(next, release.Name);
    // Only the managed symlink changes. The previous installation remains available for rollback.
    // File.Move rejects directory symlinks on Unix. rename(2) swaps the link itself in one operation.
    if (Unix.Rename(next, current) != 0) throw new IOException("Could not switch the selected release.");
    Console.WriteLine("Selected reviewed site package. Verify the serving process independently.");
}

/// <summary>Provides the Unix operations used by site deployment.</summary>
internal static class Unix
{
    [System.Runtime.InteropServices.DllImport("libc", EntryPoint = "rename", SetLastError = true)]
    internal static extern int Rename(string oldPath, string newPath);
}
