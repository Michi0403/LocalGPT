using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

// Separate, operator-installed CLI. No listener or credentials, and no execution of code in a package.
try
{
    if (args is ["pack", var published, var outbox])
        await PackAsync(new DirectoryInfo(published), new DirectoryInfo(outbox));
    else if (args is ["check-community", var folder, var manifest])
    {
        var source = new DirectoryInfo(folder);
        using var preview = new MemoryStream();
        WriteArchive(preview, source, CheckCommunity(source, manifest), true);
        Console.WriteLine($"Validated in-memory WebServer archive ({preview.Length} bytes).");
    }
    else if (args is ["pack-community", var directory, var assets, var target])
    {
        var source = new DirectoryInfo(directory);
        var current = CheckCommunity(source, assets);
        await PackAsync(source, new FileInfo(target).Directory!, Path.GetFileName(target), current);
    }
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

static void Check(bool accepted, [System.Runtime.CompilerServices.CallerLineNumber] int rule = 0)
{
    if (!accepted)
    {
        Console.Error.WriteLine($"Package validation rule at line {rule} rejected the input.");
        throw new InvalidDataException();
    }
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

// Community downloads cannot contain operator settings, runtime caches or files added by hand.
static FileInfo[] CheckCommunity(DirectoryInfo source, string manifest)
{
    var allowed = File.ReadAllLines(manifest).Select(p => p.Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
    // The Web SDK emits static assets separately from ResolvedFileToPublish.
    const string endpoints = "LocalGPT.Public.staticwebassets.endpoints.json";
    var sdkIndex = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(manifest)!, "staticwebassets.publish.endpoints.json"));
    var publishedIndex = new FileInfo(Path.Combine(source.FullName, endpoints));
    Check(publishedIndex.LinkTarget == null && sdkIndex.SequenceEqual(File.ReadAllBytes(publishedIndex.FullName)));
    allowed.Add(endpoints);
    using var staticIndex = JsonDocument.Parse(sdkIndex);
    foreach (var endpoint in staticIndex.RootElement.GetProperty("Endpoints").EnumerateArray())
        allowed.Add("wwwroot/" + endpoint.GetProperty("AssetFile").GetString());
    // Vendor editors contain localized Password labels. Accept those scripts only byte-for-byte from the resolved NuGet package.
    using var inputs = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(manifest)!, "staticwebassets.publish.json")));
    var vendor = inputs.RootElement.GetProperty("Assets").EnumerateArray()
        .Where(a => a.GetProperty("SourceType").GetString() == "Package" && a.GetProperty("SourceId").GetString() == "DevExpress.Blazor.Resources"
            && a.GetProperty("RelativePath").GetString()!.EndsWith(".js", StringComparison.Ordinal))
        .ToDictionary(a => "_content/DevExpress.Blazor.Resources/" + a.GetProperty("RelativePath").GetString()!.Replace('\\', '/'),
            a => a.GetProperty("Identity").GetString()!, StringComparer.Ordinal);
    var browser = Path.Combine(source.FullName, "wwwroot", "companion");
    var files = Files(source).ToArray();
    var names = files.Select(f => Path.GetRelativePath(source.FullName, f.FullName).Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
    const string web = "wwwroot/companion/";
    foreach (var required in new[] { "catalog.json", "publisherstudio.json", "docfx.zip", "LocalGPT.Public.dll",
        "LocalGPT.Public.runtimeconfig.json", "LocalGPT.Public.deps.json", "wwwroot/site.css", "wwwroot/taco-model/peanut-panel.js",
        web + "index.html", web + "service-worker-assets.js", web + "service-worker.js", web + "devices.js", web + "onewire.js" })
        Check(names.Contains(required));
    var worker = File.ReadAllText(Path.Combine(browser, "service-worker-assets.js"));
    using var index = JsonDocument.Parse(worker[worker.IndexOf('{')..(worker.LastIndexOf('}') + 1)]);
    var browserAssets = new HashSet<string>(StringComparer.Ordinal) { web + "service-worker.js", web + "service-worker-assets.js" };
    foreach (var asset in index.RootElement.GetProperty("assets").EnumerateArray())
    {
        var url = asset.GetProperty("url").GetString()!;
        Check(!url.Contains('\\') && url.Split('/').All(p => p.Length > 0 && !p.StartsWith('.')) &&
            names.Contains(web + url) && browserAssets.Add(web + url));
        using var stream = File.OpenRead(Path.Combine(browser, url));
        Check("sha256-" + Convert.ToBase64String(SHA256.HashData(stream)) == asset.GetProperty("hash").GetString());
    }
    var forbidden = new Regex(@"(?i)(^|/)(?:\.|site-settings|appsettings|credentials|secrets|smtp|plesk|mailsettings|nuget\.config|devexpress_license)|\.(?:pfx|pem|key|p12|snk|crt|db|sqlite|bak|log|env|licx|license|pdb|sql|user|ini|pubxml|yml|yaml)$");
    var secret = new Regex(@"(?i)-----BEGIN (?:[A-Z]+ )?PRIVATE KEY-----|(?:smtp|plesk)://[^\s]+@|(?:password|smtp[_:-]?pass(?:word)?|plesk[_:-]?(?:token|key)|devexpress_license|api[_-]?key)\s*[""']?\s*[:=]\s*[""'][^""'\r\n]{6,}[""']");
    // Trimming can change the fingerprint of any assembly, including CoreLib. Only skip
    // superseded copies with a verified counterpart in this build's worker manifest.
    var frameworkAsset = new Regex(@"^wwwroot/companion/_framework/(?<module>[\w.]+)\.[a-z0-9]{10}\.(?<type>wasm|js)$", RegexOptions.CultureInvariant);
    var currentModules = browserAssets.Select(path => frameworkAsset.Match(path))
        .Where(match => match.Success)
        .Select(match => (match.Groups["module"].Value, match.Groups["type"].Value)).ToHashSet();
    var selected = new List<FileInfo>();
    foreach (var file in files)
    {
        var path = Path.GetRelativePath(source.FullName, file.FullName).Replace('\\', '/');
        var plain = Regex.Replace(path, @"\.(br|gz)$", "");
        Check(!forbidden.IsMatch(plain));
        if (plain.StartsWith(web, StringComparison.Ordinal))
        {
            if (!browserAssets.Contains(plain))
            {
                var old = frameworkAsset.Match(plain);
                Check(old.Success && currentModules.Contains((old.Groups["module"].Value, old.Groups["type"].Value)));
                continue;
            }
        }
        else if (plain.StartsWith("wwwroot/", StringComparison.Ordinal))
        {
            Check(allowed.Contains(path) || (path.StartsWith("wwwroot/taco-model/", StringComparison.Ordinal)
                && path.EndsWith(".js", StringComparison.Ordinal) && allowed.Contains(path[..^3] + ".mjs")));
            Check(Regex.IsMatch(plain, @"\.(?:css|js|mjs|woff2?|ttf|svg|eot|png|jpg|webp|webm|mp4|txt|json|wasm|html)$"));
        }
        else
        {
            Check(allowed.Contains(path) && (path is "catalog.json" or "publisherstudio.json" or "docfx.zip" or "web.config"
                or "LocalGPT.Public.staticwebassets.endpoints.json" or "LocalGPT.Public.deps.json" or "LocalGPT.Public.runtimeconfig.json"
                || Regex.IsMatch(path, @"^(?:runtimes/[a-z0-9-]+/lib/net[0-9.]+/)?(?:LocalGPT\.Public|DevExpress\.[\w.]+|DevExtreme\.[\w.]+|System\.[\w.]+|Microsoft\.[\w.]+)\.dll$")));
        }
        if (path != plain)
        {
            Check(names.Contains(plain));
            using var input = file.OpenRead();
            using Stream decoded = path.EndsWith(".gz", StringComparison.Ordinal)
                ? new GZipStream(input, CompressionMode.Decompress) : new BrotliStream(input, CompressionMode.Decompress);
            using var original = File.OpenRead(Path.Combine(source.FullName, plain));
            Check(SHA256.HashData(decoded).SequenceEqual(SHA256.HashData(original)));
        }
        else if (path.StartsWith("wwwroot/", StringComparison.Ordinal) &&
            vendor.TryGetValue(path[(path.StartsWith(web, StringComparison.Ordinal) ? web.Length : "wwwroot/".Length)..], out var originalPath))
        {
            using var sdk = File.OpenRead(originalPath);
            using var candidate = file.OpenRead();
            Check(SHA256.HashData(candidate).SequenceEqual(SHA256.HashData(sdk)));
        }
        else if (file.Extension is ".config" or ".js" or ".json" or ".mjs" or ".html" or ".txt" or ".webmanifest")
            Check(!secret.IsMatch(File.ReadAllText(file.FullName)));
        selected.Add(file);
    }
    using var docs = ZipFile.OpenRead(Path.Combine(source.FullName, "docfx.zip"));
    foreach (var entry in docs.Entries)
    {
        var path = entry.FullName;
        if (path == ".nojekyll" && entry.Length == 0) continue;
        Check((path == "xrefmap.yml" || !forbidden.IsMatch(path)) && !path.Contains("..") && !path.StartsWith('/')
            && !path.Contains('\\') && !path.Contains(':') && ((entry.ExternalAttributes >> 16) & 0xf000) is 0 or 0x8000 or 0x4000);
    }
    Console.WriteLine($"Verified {selected.Count} public files including {browserAssets.Count} browser assets.");
    return selected.ToArray();
}

static void WriteArchive(Stream stream, DirectoryInfo source, FileInfo[] files, bool community)
{
    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        foreach (var file in files)
        {
            var path = Path.GetRelativePath(source.FullName, file.FullName).Replace('\\', '/');
            var entry = zip.CreateEntryFromFile(file.FullName, path);
            // The public server can run as an unprivileged user, independently of the archive owner.
            if (community || path.StartsWith("wwwroot/", StringComparison.Ordinal))
                entry.ExternalAttributes = (0x81A4 << 16); // regular file, 0644
        }
    Check(stream.Length <= 536870912);
    stream.Position = 0;
    using (var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true))
    {
        Validate(zip);
        if (community) Check(zip.Entries.All(e => (e.ExternalAttributes >> 16 & 0x1ff) == 0x1a4));
    }
    stream.Position = 0;
}

static async Task PackAsync(DirectoryInfo source, DirectoryInfo destination, string? communityName = null, FileInfo[]? current = null)
{
    CheckDirectory(destination);
    var files = current ?? Files(source).ToArray();
    var temporary = Path.Combine(destination.FullName, $".site-{Guid.NewGuid():N}.part");
    await using var stream = File.Open(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    try
    {
        WriteArchive(stream, source, files, current != null);
        var digest = Convert.ToHexString(await SHA256.HashDataAsync(stream));
        var name = communityName ?? $"site-{digest}.zip";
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
