using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.PublicSite;

/// <summary>Describes a public release announcement.</summary>
internal sealed record Announcement(DateOnly Date, string Title, string Text);
internal sealed record Change(string Version, string Text, string? Codename = null);
internal sealed record Download(string Name, string Label, long Bytes, string Sha256, string? Mirror)
{
    internal string FilePath(string prefix) => Path.Combine(AppContext.BaseDirectory, prefix.TrimStart('/'), "downloads", Name);
    internal string Url(string prefix) => Mirror ?? prefix + "/downloads/" + Name;
}

internal sealed record SiteCatalog(int Schema, Announcement[] News, Change[] Changes, Download[] Downloads)
{
    internal static async Task<SiteCatalog> ReadAsync(string root, IConfiguration configuration, string prefix, string repository)
    {
        var path = Path.Combine(root, prefix.Length == 0 ? "catalog.json" : "publisherstudio.json");
        if (new FileInfo(path) is { Length: > 1048576 } or { LinkTarget: not null }) throw new InvalidDataException("Invalid catalog.");
        await using var stream = File.OpenRead(path);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { AllowDuplicateProperties = false, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
        var catalog = await JsonSerializer.DeserializeAsync<SiteCatalog>(stream, options);
        if (catalog is not { Schema: 1, News.Length: > 0 and <= 100, Changes.Length: > 0 and <= 100, Downloads.Length: <= 500 } ||
            catalog.News.Any(n => n is null || n.Date == default || string.IsNullOrWhiteSpace(n.Title) || string.IsNullOrWhiteSpace(n.Text)) ||
            catalog.Changes.Any(c => c is null || !Version.TryParse(c.Version, out _) || string.IsNullOrWhiteSpace(c.Text) ||
                c.Codename is { } name && (string.IsNullOrWhiteSpace(name) || name.Length > 64 || name.Any(char.IsControl))))
            throw new InvalidDataException("Invalid public catalog.");
        var hosts = (configuration["PublicSite:MirrorHosts"] ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in catalog.Downloads)
        {
            if (asset is not { Name.Length: > 0 and <= 160, Bytes: > 0, Sha256.Length: 64 } ||
                !char.IsAsciiLetterOrDigit(asset.Name[0]) || !asset.Name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_') ||
                !asset.Sha256.All(char.IsAsciiHexDigit) || string.IsNullOrWhiteSpace(asset.Label) || !names.Add(asset.Name))
                throw new InvalidDataException("Invalid or duplicate public download.");
            if (asset.Mirror is not null)
            {
                if (!Uri.TryCreate(asset.Mirror, UriKind.Absolute, out var url) || url.Scheme != "https" || !url.IsDefaultPort ||
                    url.UserInfo.Length != 0 || url.Query.Length != 0 || url.Fragment.Length != 0 ||
                    !url.AbsolutePath.EndsWith("/" + asset.Name, StringComparison.Ordinal) ||
                    !(url.Host == "github.com" ? url.AbsolutePath.StartsWith($"/Michi0403/{repository}/releases/download/", StringComparison.Ordinal)
                        : hosts.Contains(url.IdnHost, StringComparer.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Unapproved mirror.");
                continue;
            }

            var file = new FileInfo(asset.FilePath(prefix));
            if (prefix.Length != 0 && file.Directory!.Parent!.LinkTarget is not null)
                throw new InvalidDataException("Invalid product directory.");
            if (file.Directory!.LinkTarget is not null || file.LinkTarget is not null || file.Length != asset.Bytes)
                throw new InvalidDataException("Invalid local download.");
            await using var input = file.OpenRead();
            if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(input), Convert.FromHexString(asset.Sha256)))
                throw new InvalidDataException("Local download checksum mismatch.");
        }
        return catalog;
    }
}
