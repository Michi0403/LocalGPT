namespace LocalGPT.BusinessObjects;

/// <summary>Fixed, device-only account destinations, shared by setup, discovery and route resolution.</summary>
/// <param name="Kind">Stable provider identity.</param>
/// <param name="Name">Tab and chat label.</param>
/// <param name="Endpoint">Trusted HTTPS API root, without a trailing slash.</param>
internal sealed record OptionalProvider(string Kind, string Name, string Endpoint)
{
    /// <summary>Whether this account uses delegated sign-in.</summary>
    internal bool Plan => Kind == ProviderModelKinds.ChatGptPlan;

    /// <summary>Whether this endpoint uses the streaming Chat Completions protocol.</summary>
    internal bool Compatible => !Plan && Kind != ProviderModelKinds.Claude;
}

/// <summary>Immutable provider definitions for a local model resolver or setup session.</summary>
internal sealed class OptionalProviderCatalog
{
    /// <summary>Only these named providers use the separate protected account store.</summary>
    internal IReadOnlyList<OptionalProvider> All { get; } = Array.AsReadOnly<OptionalProvider>(
    [
        new(ProviderModelKinds.ChatGptPlan, "ChatGPT Plan", "https://api.openai.com/v1"),
        new(ProviderModelKinds.Claude, "Claude", "https://api.anthropic.com/v1"),
        new("deepseek", "DeepSeek", "https://api.deepseek.com"),
        new("qwen", "Qwen", "https://dashscope-intl.aliyuncs.com/compatible-mode/v1"),
        new("groq", "Groq", "https://api.groq.com/openai/v1"),
        new("mistral", "Mistral", "https://api.mistral.ai/v1"),
        new("openrouter", "OpenRouter", "https://openrouter.ai/api/v1")
    ]);
}
