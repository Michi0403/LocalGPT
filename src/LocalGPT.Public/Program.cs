using DevExpress.Blazor;
using Microsoft.AspNetCore.DataProtection;
using LocalGPT.PublicSite;
using LocalGPT.Learning.Exchange;
using LocalGPT.PublicSite.Services.Training;

using var startupLog = LoggerFactory.Create(options => options.AddConsole());

if (args is ["--verify-report", ..])
{
    Environment.ExitCode = await new ReportIntake(startupLog.CreateLogger<ReportIntake>(), new CouncilExchange(startupLog.CreateLogger<CouncilExchange>())).CheckAsync(args);
    return;
}

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
var products = new Products(await ProductSite.ReadAsync(false, builder.Configuration),
    await ProductSite.ReadAsync(true, builder.Configuration));
var settings = await SiteSettings.ReadAsync();
var library = new PublicTraining(startupLog.CreateLogger<PublicTraining>());
var gallery = new GalleryExample(startupLog.CreateLogger<GalleryExample>());
var exchange = new CouncilExchange(startupLog.CreateLogger<CouncilExchange>());
var expertIndex = exchange.Index();
await gallery.VerifyAsync();
var council = CouncilSnapshot.Read(await File.ReadAllBytesAsync(
    Path.Combine(AppContext.BaseDirectory, "wwwroot", "council-results.json")));
if (args is ["--verify"])
{
    Console.WriteLine($"Validated {expertIndex.Length} curated specialist cards.");
    foreach (var product in new[] { products.Local, products.Publisher })
        Console.WriteLine($"Verified {product.Name}, {product.Catalog.Downloads.Length} downloads and {product.Docs?.Count ?? 0} bundled documentation files.");
    return;
}

builder.Services.AddSingleton(products);
builder.Services.AddSingleton(exchange);
builder.Services.AddSingleton(library);
builder.Services.AddSingleton(gallery);
builder.Services.AddSingleton(settings);
builder.Services.AddSingleton(council);
builder.Services.AddSingleton<CouncilFeed>();
builder.Services.AddHostedService(services => services.GetRequiredService<CouncilFeed>());
builder.Services.AddSingleton<ReleaseMirror>();
builder.Services.AddHostedService(services => services.GetRequiredService<ReleaseMirror>());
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
app.UseDefaultFiles();
var types = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
types.Mappings[".dat"] = "application/octet-stream";
types.Mappings[".webmanifest"] = "application/manifest+json";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = types,
    OnPrepareResponse = file =>
    {
        if (file.Context.Request.Path.StartsWithSegments("/companion"))
            file.Context.Response.Headers.CacheControl = "no-cache";
        if (file.Context.Request.Path.StartsWithSegments("/taco-model") &&
            Path.GetExtension(file.File.Name) is ".js" or ".mjs")
            file.Context.Response.Headers.CacheControl = "no-cache";
    }
});
app.UseAntiforgery();
library.Map(app);
gallery.Map(app);
app.MapMethods("/models/{sha256}/{file}", ["GET", "HEAD"],
    (HttpContext context, ReleaseMirror mirror) => mirror.ServeModel(context));
app.MapMethods("/results/latest", ["GET", "HEAD"], (CouncilFeed feed, HttpResponse response) => feed.Latest(response));
products.Local.Map(app);
products.Publisher.Map(app);
app.MapMethods("/impressum", ["HEAD"], () => Results.Content(string.Empty, "text/html"));
app.MapRazorComponents<App>();
await app.RunAsync();
