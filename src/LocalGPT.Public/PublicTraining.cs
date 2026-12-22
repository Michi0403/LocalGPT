using System.Security.Cryptography;
using LocalGPT.Learning;
using Microsoft.Net.Http.Headers;

namespace LocalGPT.PublicSite;

/// <summary>Validates the training catalog before exposing its files.</summary>
internal sealed class PublicTraining
{
    private readonly byte[] index;
    private readonly Dictionary<string, EntityTagHeaderValue> files = new();
    internal TrainingCatalog Catalog { get; }
    internal Dictionary<TrainingPack, (string Prompt, string Completion)> Preview { get; } = [];

    private readonly ILogger<PublicTraining> diagnosticLogger;

    public PublicTraining(ILogger<PublicTraining> diagnosticLogger)
    {
        this.diagnosticLogger = diagnosticLogger;
        index = Read("training/catalog.json");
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

    private Stream Open(string resource)
    {
        try
        {
            var assembly = typeof(PublicTraining).Assembly;
            var name = assembly.GetManifestResourceNames().Single(n => n.Replace('\\', '/') == resource);
            return assembly.GetManifestResourceStream(name)!;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("PublicTraining.Open failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private byte[] Read(string resource)
    {
        try
        {
            using var stream = Open(resource);
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("PublicTraining.Read failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Map(WebApplication app)
    {
        try
        {
            app.MapMethods("/training", ["HEAD"], () => Results.Content(string.Empty, "text/html"));
            app.MapMethods("/training/catalog.json", ["GET", "HEAD"], () => Results.Bytes(index, "application/json"));
            foreach (var (path, tag) in files)
            {
                app.MapMethods("/training/" + path, ["GET", "HEAD"], () =>
                    Results.File(Open("Training/" + path), "application/octet-stream", Path.GetFileName(path), enableRangeProcessing: true, entityTag: tag));
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("PublicTraining.Map failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
