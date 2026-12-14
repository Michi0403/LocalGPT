namespace LocalGPT.PublicSite;

internal sealed record Products(ProductSite Local, ProductSite Publisher);

internal sealed record ProductSite(string Name, string Prefix, string Repository, SiteCatalog Catalog, Documentation? Docs)
{
    internal string Source => "https://github.com/Michi0403/" + Repository;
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
        app.MapMethods(Prefix + "/downloads/{digest}/{name}/file", methods, (string digest, string name, ReleaseMirror mirror) =>
        {
            var asset = Catalog.Downloads.SingleOrDefault(x => x.Name == name && x.Sha256 == digest && x.Mirror is not null);
            return asset is null ? Results.NotFound() : mirror.Serve(asset);
        });
        app.MapMethods(Prefix + "/features", ["HEAD"], () => Results.Content(string.Empty, "text/html"));
        app.MapMethods(Prefix.Length == 0 ? "/" : Prefix, ["HEAD"], () => Results.Content(string.Empty, "text/html"));
    }
}
