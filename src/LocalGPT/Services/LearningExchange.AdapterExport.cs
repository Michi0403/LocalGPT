using System.Security.Cryptography;

namespace LocalGPT.Services;

/// <summary>Packages trained adapters for transfer between installations.</summary>
public sealed partial class LearningExchange
{
    internal sealed record AdapterExport(Part File, byte[] Content);
    private sealed record AdapterSettings(byte[] Content, int Rank, string[]? PeftTargets = null);

    private async Task<AdapterExport> PrepareAdapterExportAsync(string root, Manifest package, CancellationToken token)
    {
        try
        {
            var path = Path.Combine(root, "adapter_config.json");
            Check(path, false);
            var bytes = await ReadLimitedAsync(path, 65536, token);
            Part Describe(byte[] content) => new("adapter_config.json", content.Length, Convert.ToHexString(SHA256.HashData(content)));
            if (Describe(bytes) != package.Files[0]) throw new InvalidDataException("The adapter configuration changed during review.");
            var settings = package.Source.Format switch
            {
                "mlx" => MlxSettings(bytes),
                "peft" => PeftSettings(bytes),
                _ => throw new InvalidDataException("Unsupported adapter configuration.")
            };
            var weights = Path.Combine(root, package.Files[1].Name);
            Check(weights, false);
            await using var stream = File.OpenRead(weights);
            var header = await ReadTensorHeaderAsync(stream, token);
            InspectTensors(header, stream.Length - header.Length - 8, package.Source.Format, settings);
            return new(Describe(settings.Content), settings.Content);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.PrepareAdapterExportAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Manifest AdapterVersion(Manifest original, string id, AdapterExport portable)
    {
        try
        {
            return portable.File == original.Files[0] ? original : original with
        {
            Source = original.Source with { Parent = id },
            Files = [portable.File, original.Files[1]]
        };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.AdapterVersion failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
