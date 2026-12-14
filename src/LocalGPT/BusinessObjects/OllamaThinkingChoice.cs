using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>One advertised Ollama thinking value. A named level retains its exact spelling and JSON type.</summary>
public sealed record OllamaThinkingChoice(bool? Enabled, string? Level)
{
    internal const string Option = "LocalGPT.OllamaThinkingChoice";
    [JsonIgnore] public string Label => Level is null ? Enabled == true ? "On" : "Off" : $"Level · {Level}";
    [JsonIgnore] internal JsonElement Value => Level is null
        ? JsonSerializer.SerializeToElement(Enabled)
        : JsonSerializer.SerializeToElement(Level);
}

/// <summary>Matches a measured setting to the provider, endpoint, model name and available revision.</summary>
public sealed record HardwareThinkingSetting(string SelectionKey, string RevisionDigest, OllamaThinkingChoice Effort);
