using LocalGPT.BusinessObjects;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services;

/// <summary>Builds parameter-efficient fine-tuning settings for exchange jobs.</summary>
public sealed partial class LearningExchange
{
    // Never copy the trainer's base_model_name_or_path. The exchange manifest already pins the base.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Skip)]
    internal sealed record PeftConfig(
        [property: JsonPropertyName("peft_type")] string Type,
        [property: JsonPropertyName("task_type")] string Task,
        [property: JsonPropertyName("r")] int Rank,
        [property: JsonPropertyName("lora_alpha")] double Alpha,
        [property: JsonPropertyName("lora_dropout"), JsonRequired] double Dropout,
        string Bias,
        [property: JsonPropertyName("inference_mode")] bool Inference,
        [property: JsonPropertyName("target_modules")] string[] Targets) : ITrialSettings
    {
        double ITrialSettings.Scale => Alpha / Rank;
    }

    internal async Task<TextSource<PeftConfig>> ResolvePeftAsync(LocalAiModelInstallation model,
        IReadOnlyList<string> ids, CancellationToken token)
    {
        try
        {
            var source = await ResolveTextAsync<PeftConfig>(model, ids, "peft", token);
            if (source.Layers is [var first, var second] &&
                !first.Settings.Targets.ToHashSet(StringComparer.Ordinal).SetEquals(second.Settings.Targets))
                throw new InvalidDataException("Choose matching PEFT target modules.");
            return source;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.ResolvePeftAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private AdapterSettings PeftSettings(byte[] bytes)
    {
        try
        {
            // Dropping an active variant (for example RS-LoRA) can change the loaded model.
            var fields = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(bytes, json);
            if (fields is null || fields.Any(pair => !Supported(pair.Key, pair.Value)))
                throw new InvalidDataException("PEFT export requires a standard LoRA without additional model options.");
            var config = JsonSerializer.Deserialize<PeftConfig>(bytes, json);
            if (config is not { Type: "LORA", Task: "CAUSAL_LM", Bias: "none", Inference: true,
                    Rank: > 0 and <= 1024, Targets.Length: > 0 } ||
                !double.IsFinite(config.Alpha) || config.Alpha <= 0 ||
                !double.IsFinite(config.Dropout) || config.Dropout is < 0 or >= 1 ||
                config.Targets.Distinct(StringComparer.Ordinal).Count() != config.Targets.Length ||
                config.Targets.Any(t => string.IsNullOrEmpty(t) || t.Length > 512 || t.Split('.').Any(string.IsNullOrEmpty)
                    || t.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '.'))))
                throw new InvalidDataException("Expected explicit causal PEFT LoRA targets, rank, alpha and dropout.");
            return new(JsonSerializer.SerializeToUtf8Bytes(config, json), config.Rank, config.Targets);

            bool Supported(string name, JsonElement value) => name switch
            {
                "peft_type" or "task_type" or "r" or "lora_alpha" or "lora_dropout" or "bias" or "inference_mode" or
                    "target_modules" => true,
                "base_model_name_or_path" or "revision" or "peft_version" => value.ValueKind is JsonValueKind.Null or JsonValueKind.String,
                "ensure_weight_tying" or "fan_in_fan_out" or "lora_bias" or "use_dora" or "use_qalora" or "use_rslora" =>
                    value.ValueKind == JsonValueKind.False,
                "init_lora_weights" => value.ValueKind == JsonValueKind.True,
                "megatron_core" => value.ValueKind == JsonValueKind.String && value.GetString() == "megatron.core",
                "qalora_group_size" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var size) && size == 16,
                "alpha_pattern" or "rank_pattern" or "loftq_config" =>
                    value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any(),
                "alora_invocation_tokens" or "arrow_config" or "astra_config" or "auto_mapping" or "corda_config" or
                    "eva_config" or "exclude_modules" or "kasa_config" or "layer_replication" or "layers_pattern" or
                    "layers_to_transform" or "lora_ga_config" or "megatron_config" or "modules_to_save" or "monteclora_config" or
                    "target_parameters" or "trainable_token_indices" or "use_bdlora" or "velora_config" => value.ValueKind == JsonValueKind.Null,
                _ => false
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.PeftSettings failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void CheckPeftPair(string name, int[] shape, Dictionary<string, JsonElement> tensors,
        int rank, HashSet<string> targets, HashSet<string> missing)
    {
        try
        {
            const string prefix = "base_model.model.";
            const string left = ".lora_A.weight";
            const string right = ".lora_B.weight";
            var first = name.EndsWith(left, StringComparison.Ordinal);
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || name.Length <= prefix.Length + left.Length ||
                (!first && !name.EndsWith(right, StringComparison.Ordinal)) || shape[first ? 0 : 1] != rank ||
                !tensors.ContainsKey(name[..^left.Length] + (first ? right : left)))
                throw new InvalidDataException("Expected paired PEFT LoRA weights with the configured rank.");
            if (!first) return;
            var module = name.AsSpan()[prefix.Length..^left.Length];
            if (module[0] == '.' || module[^1] == '.' || module.Contains("..", StringComparison.Ordinal))
                throw new InvalidDataException("Invalid PEFT module name.");
            // PEFT matches literal names and dot-separated suffixes, including a short target such as q_proj.
            var lookup = targets.GetAlternateLookup<ReadOnlySpan<char>>();
            while (!lookup.Contains(module))
            {
                var dot = module.IndexOf('.');
                if (dot < 0) throw new InvalidDataException("PEFT weight has no matching target module.");
                module = module[(dot + 1)..];
            }
            missing.GetAlternateLookup<ReadOnlySpan<char>>().Remove(module);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.CheckPeftPair failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
