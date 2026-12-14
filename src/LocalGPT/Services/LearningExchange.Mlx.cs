using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services;

public sealed partial class LearningExchange
{
    internal sealed record MlxExport(Part File, byte[] Content);

    // MLX-LM saves its entire training configuration, including local model and dataset paths.
    // Only the fields used to reconstruct LoRA layers belong in the outgoing configuration.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
    private sealed record MlxConfig(
        [property: JsonPropertyName("num_layers")] int Layers,
        [property: JsonPropertyName("lora_parameters")] MlxParameters Parameters,
        [property: JsonPropertyName("fine_tune_type")] string Type = "lora");

    private sealed record MlxParameters(
        int Rank, double Scale,
        [property: JsonRequired] double Dropout,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Keys = null);

    private async Task<MlxExport> PrepareMlxExportAsync(string root, Manifest package, CancellationToken token)
    {
        var path = Path.Combine(root, "adapter_config.json");
        Check(path, false);
        var bytes = await ReadLimitedAsync(path, 65536, token);
        Part Describe(byte[] content) => new("adapter_config.json", content.Length, Convert.ToHexString(SHA256.HashData(content)));
        if (Describe(bytes) != package.Files[0]) throw new InvalidDataException("The MLX configuration changed during review.");
        var config = JsonSerializer.Deserialize<MlxConfig>(bytes, json);
        if (config is not { Type: "lora", Layers: -1 or > 0 and <= 4096, Parameters: { Rank: > 0 and <= 1024 } p }
            || !double.IsFinite(p.Scale) || p.Scale <= 0 || !double.IsFinite(p.Dropout) || p.Dropout is < 0 or >= 1
            || p.Keys is { } keys && (keys.Length == 0 || keys.Distinct(StringComparer.Ordinal).Count() != keys.Length
                || keys.Any(k => string.IsNullOrEmpty(k) || k.Length > 512 || k.Split('.').Any(part => part.Length == 0)
                    || k.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '.')))))
            throw new InvalidDataException("Expected an MLX LoRA configuration with layer count, rank, scale and dropout.");

        var weights = Path.Combine(root, "adapters.safetensors");
        Check(weights, false);
        await using var stream = File.OpenRead(weights);
        var header = await ReadTensorHeaderAsync(stream, token);
        InspectTensors(header, stream.Length - header.Length - 8, "mlx", p.Rank);
        var portable = JsonSerializer.SerializeToUtf8Bytes(config, json);
        return new(Describe(portable), portable);
    }

    private Manifest MlxVersion(Manifest original, string id, MlxExport portable)
        => portable.File == original.Files[0] ? original : original with
        {
            Source = original.Source with { Parent = id },
            Files = [portable.File, original.Files[1]]
        };
}
