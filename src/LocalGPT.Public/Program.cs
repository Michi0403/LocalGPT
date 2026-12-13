using DevExpress.Blazor;
using Microsoft.AspNetCore.DataProtection;
using LocalGPT.PublicSite;

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
var catalog = await SiteCatalog.ReadAsync(AppContext.BaseDirectory, builder.Configuration);
var documentation = new Documentation(Path.Combine(AppContext.BaseDirectory, "docfx.zip"));
if (args is ["--verify"])
{
    Console.WriteLine($"Verified public catalog, {catalog.Downloads.Length} downloads and {documentation.Count} documentation files.");
    return;
}

builder.Services.AddSingleton(catalog);
builder.Services.AddSingleton(documentation);
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddRazorComponents();
builder.Services.AddDevExpressBlazor();
var app = builder.Build();
app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Content-Security-Policy"] = "frame-ancestors 'none'; object-src 'none'; base-uri 'self'";
    if (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method))
    {
        headers.Allow = "GET, HEAD";
        context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
        return;
    }
    await next();
});
app.UseStaticFiles();
app.UseAntiforgery();
app.MapMethods("/docs/{**path}", ["GET", "HEAD"], documentation.ServeAsync);
app.MapMethods("/downloads/{name}", ["GET", "HEAD"], (string name) =>
{
    var asset = catalog.Downloads.SingleOrDefault(x => x.Name == name && x.Mirror is null);
    return asset is null ? Results.NotFound() : Results.File(asset.AbsolutePath, "application/octet-stream", asset.Name,
        enableRangeProcessing: true);
});
app.MapMethods("/", ["HEAD"], () => Results.Content(string.Empty, "text/html"));
app.MapRazorComponents<App>();
await app.RunAsync();
