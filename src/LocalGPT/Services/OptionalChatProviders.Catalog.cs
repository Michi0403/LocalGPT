using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Translates account catalog metadata into model-specific editor choices.</summary>
public sealed partial class OptionalChatProviders
{
    internal const string Astra = "gpt-6.3-astra";
    private OllamaThinkingChoice[] AstraChoices =>
        [new(null, "low"), new(null, "medium"), new(null, "high"), new(null, "xhigh"), new(null, "max")];

    /// <summary>Use only provider-reported model IDs. Unsupported or hidden entries cannot be activated.</summary>
    /// <param name="kind">Account catalog supplying the response.</param>
    /// <param name="root">Authenticated model-list response.</param>
    /// <returns>Distinct visible routes in provider order, with nonempty labels.</returns>
    internal Choice[] ReadCatalog(string kind, JsonElement root)
    {
        try
        {
            var plan = kind == ProviderModelKinds.ChatGptPlan;
            var choices = new List<Choice>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var model in root.GetProperty(plan ? "models" : "data").EnumerateArray())
            {
                if (model.ValueKind != JsonValueKind.Object ||
                    plan && (!model.TryGetProperty("visibility", out var visibility) || visibility.GetString() != "list") ||
                    !model.TryGetProperty(plan ? "slug" : "id", out var identity) || identity.ValueKind != JsonValueKind.String ||
                    identity.GetString() is not { Length: > 0 and <= 160 } id ||
                    id.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':' or '/')) || !seen.Add(id)) continue;
                var label = model.TryGetProperty("display_name", out var title) && title.ValueKind == JsonValueKind.String
                    ? title.GetString()?.Trim() : null;
                choices.Add(new(id, string.IsNullOrEmpty(label) || label == id ? id : $"{label} · {id}", ReadEfforts(kind, id, model)));
            }
            return choices.ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Invalid model catalog ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Only map controls the selected protocol can send. A reported list takes precedence over defaults.</summary>
    /// <param name="kind">Trusted transport identifier.</param>
    /// <param name="id">Exact authenticated model id.</param>
    /// <param name="model">Single catalog entry.</param>
    /// <returns>Typed choices, empty when support is unknown.</returns>
    private OllamaThinkingChoice[] ReadEfforts(string kind, string id, JsonElement model)
    {
        try
        {
            // These APIs publish levels per model, outside their /models responses. Never infer support from a prefix.
            if (kind is "groq" or "mistral")
            {
                string[] supported = (kind, id) switch
                {
                    ("groq", "openai/gpt-oss-20b" or "openai/gpt-oss-120b") => ["low", "medium", "high"],
                    ("groq", "qwen/qwen3.8-27b") => ["none", "low", "medium", "high"],
                    ("groq", "meta-models/muse-spark-open") => ["low", "medium", "high", "xhigh"],
                    ("mistral", "mistral-large-4" or "mistral-large-4-0") => ["low", "medium", "high"],
                    ("mistral", "mistral-small-2603" or "mistral-medium-3-5") => ["none", "high"],
                    ("mistral", "zai-glm-5-3" or "zai-glm-5-3-flash") => ["low", "high", "max"],
                    _ => []
                };
                return supported.Select(level => new OllamaThinkingChoice(null, level)).ToArray();
            }
            if (kind == "openrouter")
            {
                if (!model.TryGetProperty("reasoning", out var reasoning) || reasoning.ValueKind != JsonValueKind.Object ||
                    !reasoning.TryGetProperty("supported_efforts", out var advertised)) return [];
                var mandatory = reasoning.TryGetProperty("mandatory", out var required) && required.GetBoolean();
                // OpenRouter distinguishes an omitted control from null, which means all gateway levels.
                string[] gateway = ["none", "minimal", "low", "medium", "high", "xhigh", "max"];
                return gateway.Where(level => (!mandatory || level != "none") &&
                    (advertised.ValueKind == JsonValueKind.Null || advertised.EnumerateArray().Any(v =>
                        v.ValueKind == JsonValueKind.String && v.ValueEquals(level))))
                    .Select(level => new OllamaThinkingChoice(null, level)).ToArray();
            }
            if (kind == "qwen" && id is "qwen3.5-plus" or "qwen3.5-flash" or "qwen3.7-max" or "qwen3.7-plus" or
                "qwen3.8-max" or "qwen3.8-flash" or "qwen3.8-27b")
                return [new(false, null), new(true, null)];
            if (kind == ProviderModelKinds.Claude && model.TryGetProperty("capabilities", out var caps) &&
                caps.TryGetProperty("effort", out var claude) && claude.ValueKind == JsonValueKind.Object)
                return claude.EnumerateObject().Where(p => p.Name is "low" or "medium" or "high" or "xhigh" or "max" &&
                    p.Value.ValueKind == JsonValueKind.Object && p.Value.TryGetProperty("supported", out var supported) &&
                    supported.ValueKind == JsonValueKind.True).Select(p => new OllamaThinkingChoice(null, p.Name)).ToArray();
            JsonElement levels = default;
            if (kind == ProviderModelKinds.ChatGptPlan)
            {
                if (!model.TryGetProperty("supported_reasoning_levels", out levels) && id == Astra) return AstraChoices;
            }
            else if (kind == "deepseek" && model.TryGetProperty("effort", out var capability) && capability.ValueKind == JsonValueKind.Object)
                capability.TryGetProperty("supported_levels", out levels);
            if (levels.ValueKind != JsonValueKind.Array) return [];
            var choices = new List<OllamaThinkingChoice>();
            foreach (var item in levels.EnumerateArray())
            {
                var value = item.ValueKind == JsonValueKind.Object && item.TryGetProperty("effort", out var entry) ? entry : item;
                if (value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 and <= 32 } name &&
                    name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')) choices.Add(new(null, name));
            }
            return choices.Distinct().Take(16).ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Ignoring malformed reasoning metadata ({Type}).", ex.GetType().Name);
            return [];
        }
    }
}
