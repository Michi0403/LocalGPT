using System.IO.Compression;
using Microsoft.AspNetCore.StaticFiles;

namespace LocalGPT.PublicSite;

// The operator-reviewed Pages payload stays outside wwwroot and is never extracted to disk.
/// <summary>Indexes the documentation bundled with the public site.</summary>
internal sealed class Documentation
{
    private readonly Dictionary<string, (string Type, byte[] Body)> entries = new(StringComparer.Ordinal);
    internal int Count => entries.Count;
    internal string Edition { get; }

    internal Documentation(string snapshot)
    {
        if (new FileInfo(snapshot).LinkTarget is not null) throw new InvalidDataException("Linked documentation.");
        var mime = new FileExtensionContentTypeProvider();
        using var archive = ZipFile.OpenRead(snapshot);
        if (archive.Entries.Count > 20000) throw new InvalidDataException("Too many documentation files.");
        long total = 0;
        foreach (var item in archive.Entries)
        {
            if (item.FullName.EndsWith('/')) continue;
            if (item.FullName.Contains('\\') || item.FullName.Contains(':') ||
                item.FullName.Split('/').Any(s => s is "" or "." or "..") ||
                ((item.ExternalAttributes >> 16) & 0xf000) == 0xa000 || item.Length > 33554432 ||
                (total += item.Length) > 268435456)
                throw new InvalidDataException("Invalid documentation snapshot.");
            if (Path.GetExtension(item.Name).ToLowerInvariant() is not (".html" or ".css" or ".js" or ".json" or
                ".svg" or ".png" or ".jpg" or ".gif" or ".webp" or ".ico" or ".woff" or ".woff2" or ".xml")) continue;
            // Keep one bounded snapshot. Requests never reopen or rescan an archive that may have changed.
            using var input = item.Open();
            var content = new byte[checked((int)item.Length)];
            input.ReadExactly(content);
            if (input.ReadByte() != -1 || !mime.TryGetContentType(item.Name, out var type) || !entries.TryAdd(item.FullName, (type, content)))
                throw new InvalidDataException("Invalid documentation entry.");
        }
        if (!entries.ContainsKey("index.html") || !entries.ContainsKey("api/index.html"))
            throw new InvalidDataException("Incomplete DocFX archive.");
        var title = System.Text.Encoding.UTF8.GetString(entries["index.html"].Body);
        var match = System.Text.RegularExpressions.Regex.Match(title, @"<strong>Version ([0-9]+\.[0-9]+\.[0-9]+)</strong>");
        Edition = match.Success ? match.Groups[1].Value : "snapshot";
    }

    internal async Task ServeAsync(HttpContext context)
    {
        var path = context.Request.RouteValues["path"] as string ?? "";
        if (path.Length == 0 && !context.Request.Path.Value!.EndsWith('/'))
        {
            context.Response.Redirect(context.Request.Path.Value + "/");
            return;
        }
        if (path.Length == 0 || path.EndsWith('/')) path += "index.html";
        if (!entries.TryGetValue(path, out var entry))
        {
            context.Response.StatusCode = 404;
            return;
        }
        context.Response.ContentType = entry.Type;
        context.Response.ContentLength = entry.Body.Length;
        context.Response.Headers.CacheControl = "public, max-age=3600";
        if (!HttpMethods.IsHead(context.Request.Method))
            await context.Response.Body.WriteAsync(entry.Body, context.RequestAborted);
    }
}
