using System.Security.Cryptography;

namespace LocalGPT.PublicSite;

// The standalone PublisherStudio export includes a public runtime license.
// Supply the reviewed file at deployment, outside wwwroot and source control.
/// <summary>Verifies and serves the downloadable gallery example.</summary>
public sealed class GalleryExample(ILogger<GalleryExample> diagnosticLogger)
{
    private const string Digest = "3EDCAB548CA1B5E812F860F2DA1DC109D28FCD16BCDFAABAA2FC62588D8DE557";
    private readonly string file = Path.Combine(AppContext.BaseDirectory, "downloads", "CouncilGallery.html");
    public bool Available { get; private set; }

    internal async Task VerifyAsync()
    {
        try
        {
            if (!File.Exists(file)) return;
            var info = new FileInfo(file);
            if (info.LinkTarget is not null || info.Length != 42356343)
                throw new InvalidDataException("Unexpected gallery export.");
            await using var stream = info.OpenRead();
            if (Convert.ToHexString(await SHA256.HashDataAsync(stream)) != Digest)
                throw new InvalidDataException("Gallery export differs from the reviewed file.");
            Available = true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GalleryExample.VerifyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Map(WebApplication app)
    {
        try
        {
            if (!Available) return;
            app.MapMethods("/examples/council-gallery/offline", ["GET", "HEAD"], () =>
                Results.File(file, "application/octet-stream", "CouncilGallery.html", enableRangeProcessing: true));
            app.MapMethods("/examples/council-gallery", ["GET", "HEAD"], (HttpResponse response) =>
            {
                // The preview has its own opaque origin and cannot fetch or submit data.
                response.Headers["Content-Security-Policy"] =
                    "sandbox allow-scripts; default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data: blob:; media-src data: blob:; font-src data:; connect-src 'none'; frame-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
                return Results.File(file, "text/html; charset=utf-8");
            });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GalleryExample.Map failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
