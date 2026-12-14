using LocalGPT.BusinessObjects;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services;

public sealed partial class LearningExchange
{
    internal sealed record MlxSource(string BasePath, string Checkpoint, Part[] BaseFiles, MlxLayer[] Layers);
    internal sealed record MlxLayer(string Id, string Folder, Part[] Files, MlxConfig Settings,
        [property: JsonIgnore] Source Origin);

    internal async Task<MlxSource> ResolveMlxAsync(LocalAiModelInstallation model, IReadOnlyList<string> ids, CancellationToken token)
    {
        if (model.Capabilities.Count != 0) throw new InvalidOperationException("Choose a local text checkpoint.");
        if (ids.Count is < 1 or > 2 || ids.Distinct(StringComparer.Ordinal).Count() != ids.Count)
            throw new InvalidDataException("Choose one or two distinct MLX adapters.");
        var inventory = await CheckpointAsync(model, token);
        var layers = new List<MlxLayer>(ids.Count);
        foreach (var id in ids)
        {
            var root = Folder("library", id);
            var item = await InspectAsync(root, id, model, inventory, true, null, token);
            if (item.Package is not { Schema: 2, Source.Format: "mlx" })
                throw new InvalidOperationException("Review a template-bound MLX package first.");
            var portable = await PrepareAdapterExportAsync(root, item.Package, token);
            var settings = JsonSerializer.Deserialize<MlxConfig>(portable.Content, json)
                ?? throw new InvalidDataException("Missing MLX adapter settings.");
            layers.Add(new(id, root, item.Package.Files, settings, item.Package.Source));
        }

        if (layers is [var first, var second])
        {
            var left = first.Settings.Parameters;
            var right = second.Settings.Parameters;
            if (first.Files[1].Sha256 == second.Files[1].Sha256 ||
                left.Rank + right.Rank > 1024 || first.Settings.Layers != second.Settings.Layers ||
                !(left.Keys ?? []).Order(StringComparer.Ordinal).SequenceEqual((right.Keys ?? []).Order(StringComparer.Ordinal)))
                throw new InvalidDataException("Choose different weights with matching MLX targets and a combined rank up to 1024.");
        }
        return new(model.LocalPath, inventory.WithTemplates, inventory.TextFiles, layers.ToArray());
    }

    // MLX-LM saves its entire training configuration, including local model and dataset paths.
    // Only the fields used to reconstruct LoRA layers belong in the outgoing configuration.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
    internal sealed record MlxConfig(
        [property: JsonPropertyName("num_layers")] int Layers,
        [property: JsonPropertyName("lora_parameters")] MlxParameters Parameters,
        [property: JsonPropertyName("fine_tune_type")] string Type = "lora");

    internal sealed record MlxParameters(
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
