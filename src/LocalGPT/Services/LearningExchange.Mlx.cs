using LocalGPT.BusinessObjects;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services;

public sealed partial class LearningExchange
{
    internal sealed record MlxSource(string BasePath, string Folder, string Checkpoint, Part[] BaseFiles,
        Part[] Files, JsonElement Settings);

    internal async Task<MlxSource> ResolveMlxAsync(LocalAiModelInstallation model, string id, CancellationToken token)
    {
        if (model.Capabilities.Count != 0) throw new InvalidOperationException("Choose a local text checkpoint.");
        var root = Folder("library", id);
        var inventory = await CheckpointAsync(model, token);
        var item = await InspectAsync(root, id, model, inventory, true, null, token);
        if (item.Package is not { Schema: 2, Source.Format: "mlx" })
            throw new InvalidOperationException("Review a template-bound MLX package first.");
        var portable = await PrepareAdapterExportAsync(root, item.Package, token);
        return new(model.LocalPath, root, inventory.WithTemplates, inventory.TextFiles, item.Package.Files,
            JsonSerializer.Deserialize<JsonElement>(portable.Content, json));
    }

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

    private AdapterSettings MlxSettings(byte[] bytes)
    {
        var config = JsonSerializer.Deserialize<MlxConfig>(bytes, json);
        if (config is not { Type: "lora", Layers: -1 or > 0 and <= 4096, Parameters: { Rank: > 0 and <= 1024 } p }
            || !double.IsFinite(p.Scale) || p.Scale <= 0 || !double.IsFinite(p.Dropout) || p.Dropout is < 0 or >= 1
            || p.Keys is { } keys && (keys.Length == 0 || keys.Distinct(StringComparer.Ordinal).Count() != keys.Length
                || keys.Any(k => string.IsNullOrEmpty(k) || k.Length > 512 || k.Split('.').Any(part => part.Length == 0)
                    || k.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '.')))))
            throw new InvalidDataException("Expected an MLX LoRA configuration with layer count, rank, scale and dropout.");

        return new(JsonSerializer.SerializeToUtf8Bytes(config, json), p.Rank);
    }
}
