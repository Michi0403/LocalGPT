using System.Security.Cryptography;
using LocalGPT.Learning;
using Microsoft.Net.Http.Headers;

namespace LocalGPT.PublicSite;

internal sealed class PublicTraining
{
    private readonly byte[] index = Read("training/catalog.json");
    private readonly Dictionary<string, EntityTagHeaderValue> files = new();
    internal TrainingCatalog Catalog { get; }
    internal Dictionary<TrainingPack, (string Prompt, string Completion)> Preview { get; } = [];

    public PublicTraining()
    {
        Catalog = TrainingCatalog.Parse(index);
        foreach (var pack in Catalog.Packs)
        foreach (var file in pack.Files)
        {
            var path = pack.PathFor(file);
            using var stream = Open("Training/" + path);
            var digest = Convert.ToHexString(SHA256.HashData(stream));
            if (file.Bytes != stream.Length || !file.Sha256.Equals(digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Public training payload mismatch.");
            files.Add(path, new EntityTagHeaderValue($"\"{digest}\""));
            if (pack.Examples) Preview.Add(pack, TrainingCatalog.CheckExamples(Read("Training/" + path), pack.Rows));
        }
    }

    private static Stream Open(string resource)
    {
        var assembly = typeof(PublicTraining).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.Replace('\\', '/') == resource);
        return assembly.GetManifestResourceStream(name)!;
    }

    private static byte[] Read(string resource)
    {
        using var stream = Open(resource);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    internal void Map(WebApplication app)
    {
        app.MapMethods("/training", ["HEAD"], () => Results.Content(string.Empty, "text/html"));
        app.MapMethods("/training/catalog.json", ["GET", "HEAD"], () => Results.Bytes(index, "application/json"));
        foreach (var (path, tag) in files)
        {
            app.MapMethods("/training/" + path, ["GET", "HEAD"], () =>
                Results.File(Open("Training/" + path), "application/octet-stream", Path.GetFileName(path), enableRangeProcessing: true, entityTag: tag));
        }
    }
}
