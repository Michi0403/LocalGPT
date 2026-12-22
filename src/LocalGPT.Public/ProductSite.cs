namespace LocalGPT.PublicSite;

/// <summary>Groups the LocalGPT and PublisherStudio product catalogs.</summary>
internal sealed record Products(ProductSite Local, ProductSite Publisher);

internal sealed record ProductSite(string Name, string Prefix, string Repository, SiteCatalog Catalog, Documentation? Docs)
{
    internal string Source => "https://github.com/Michi0403/" + Repository;
    internal string InstallerName => Prefix.Length == 0 ? "LocalGPTInstallerConsole.exe" : "PublisherStudio.Setup.exe";
    internal string Guide => Docs is null ? "https://michi0403.github.io/BlazorPublisher/" : Prefix + "/docs/";
    internal string GettingStarted => Guide + (Prefix == "" ? "guide" : "articles") + "/getting-started.html";

    internal static async Task<ProductSite> ReadAsync(bool publisher, IConfiguration configuration)
    {
        var root = AppContext.BaseDirectory;
        var prefix = publisher ? "/publisherstudio" : "";
        var repo = publisher ? "BlazorPublisher" : "LocalGPT";
        var catalog = await SiteCatalog.ReadAsync(root, configuration, prefix, repo);
        var path = Path.Combine(root, publisher ? "publisherstudio-docfx.zip" : "docfx.zip");
        var docs = publisher && !File.Exists(path) ? null : new Documentation(path);
        return new(publisher ? "PublisherStudio" : "LocalGPT", prefix, repo, catalog, docs);
    }

    private (Download App, Download Setup)? WindowsPair(string runtime, ReleaseMirror mirror)
    {
        var app = Catalog.Downloads.SingleOrDefault(x => x.Name == runtime);
        var setup = Catalog.Downloads.SingleOrDefault(x => x.Name == "setup" + runtime);
        var version = Catalog.Changes[0].Version;
        var tag = Prefix.Length == 0 ? version : version.Replace(".", "");
        var release = $"{Source}/releases/download/v{tag}/";
        if (app is null || setup is null || app.Mirror != release + app.Name || setup.Mirror != release + setup.Name ||
            !mirror.IsReady(app) || !mirror.IsReady(setup)) return null;
        return (app, setup);
    }

    internal Download? InstallerFor(Download setup, ReleaseMirror mirror) =>
        WindowsInstaller.IsSetup(setup.Name) && WindowsPair(setup.Name[5..], mirror) is { } pair
            ? mirror.InstallerFor(pair.Setup) : null;

    internal void Map(WebApplication app)
    {
        var methods = new[] { "GET", "HEAD" };
        if (Docs is not null) app.MapMethods(Prefix + "/docs/{**path}", methods, Docs.ServeAsync);
        app.MapMethods(Prefix + "/downloads/{name}", methods, (string name) =>
        {
            var asset = Catalog.Downloads.SingleOrDefault(x => x.Name == name && x.Mirror is null);
            return asset is null ? Results.NotFound() : Results.File(asset.FilePath(Prefix), "application/octet-stream", asset.Name,
                enableRangeProcessing: true);
        });
        // The installer can use this stable URL without contacting GitHub. Never
        // redirect to an upstream asset or offer one half of a pending release.
        app.MapMethods(Prefix + "/downloads/windows/{name}/file", methods,
            (string name, ReleaseMirror mirror, HttpResponse response) =>
        {
            var runtime = name.StartsWith("setup", StringComparison.Ordinal) ? name[5..] : name;
            if (runtime is not ("winx64.zip" or "winx86.zip" or "winarm64.zip")) return Results.NotFound();
            response.Headers.CacheControl = "no-store";
            if (WindowsPair(runtime, mirror) is not { } pair)
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            return mirror.Serve(name == runtime ? pair.App : pair.Setup);
        });
        app.MapMethods(Prefix + "/downloads/{digest}/{name}/file", methods, (string digest, string name, ReleaseMirror mirror) =>
        {
            var asset = Catalog.Downloads.SingleOrDefault(x => x.Name == name && x.Sha256 == digest && x.Mirror is not null);
            if (name == InstallerName)
                asset = Catalog.Downloads.Select(x => InstallerFor(x, mirror))
                    .FirstOrDefault(x => x?.Sha256 == digest && x.Name == name);
            return asset is null ? Results.NotFound() : mirror.Serve(asset);
        });
        app.MapMethods(Prefix + "/features", ["HEAD"], () => Results.Content(string.Empty, "text/html"));
        app.MapMethods(Prefix.Length == 0 ? "/" : Prefix, ["HEAD"], () => Results.Content(string.Empty, "text/html"));
    }
}
