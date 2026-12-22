using LocalGPT.BusinessObjects;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services;

/// <summary>Resolves the MLX runtime for local exchange jobs.</summary>
public sealed partial class LearningExchange
{
    internal async Task<TextSource<MlxConfig>> ResolveMlxAsync(LocalAiModelInstallation model,
        IReadOnlyList<string> ids, CancellationToken token)
    {
        try
        {
            var source = await ResolveTextAsync<MlxConfig>(model, ids, "mlx", token);
            if (source.Layers is [var first, var second] && (first.Settings.Layers != second.Settings.Layers ||
                !(first.Settings.Parameters.Keys ?? []).Order(StringComparer.Ordinal)
                    .SequenceEqual((second.Settings.Parameters.Keys ?? []).Order(StringComparer.Ordinal))))
                throw new InvalidDataException("Choose matching MLX layers and projections.");
            return source;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.ResolveMlxAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // MLX-LM saves its entire training configuration, including local model and dataset paths.
    // Only the fields used to reconstruct LoRA layers belong in the outgoing configuration.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
    internal sealed record MlxConfig(
        [property: JsonPropertyName("num_layers")] int Layers,
        [property: JsonPropertyName("lora_parameters")] MlxParameters Parameters,
        [property: JsonPropertyName("fine_tune_type")] string Type = "lora") : ITrialSettings
    {
        int ITrialSettings.Rank => Parameters.Rank;
        double ITrialSettings.Scale => Parameters.Scale;
    }

    internal sealed record MlxParameters(
        int Rank, double Scale,
        [property: JsonRequired] double Dropout,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string[]? Keys = null);

    private AdapterSettings MlxSettings(byte[] bytes)
    {
        try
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.MlxSettings failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
