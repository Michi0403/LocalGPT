namespace LocalGPT.BusinessObjects;

/// <summary>
/// Database-backed sizing rules (runtime value <c>OllamaRequestBudgetPolicyJson</c>) that keep one native Ollama chat
/// request demand for diagnostics and optional context fitting, including conversation, native tools and output.
/// </summary>
public sealed class OllamaRequestBudgetPolicy
{
    /// <summary>Gets or sets the average number of prompt characters per token used for the conservative size estimate.</summary>
    /// <value>Characters per token; values outside 0.5-16 fall back to the built-in estimate.</value>
    public double CharactersPerToken { get; set; } = 3.2;

    internal double EffectiveCharactersPerToken => CharactersPerToken is > 0.5 and < 16 ? CharactersPerToken : 3.2;

    /// <summary>Gets or sets the extra output tokens reserved for model thinking when LocalGPT requests explicit thinking.</summary>
    /// <value>Thinking reserve added on top of the caller's visible-answer budget.</value>
    public int ThinkingReserveTokens { get; set; } = 2048;

    /// <summary>Gets or sets the tokens kept free between the estimated prompt plus output and the context window.</summary>
    /// <value>Safety margin in tokens.</value>
    public int ContextSafetyMarginTokens { get; set; } = 512;

    /// <summary>Gets or sets whether ordinary inference may shrink a configured context based on an approximate token estimate.</summary>
    /// <value>False preserves the complete selected road context; true opts into approximate context fitting.</value>
    public bool UseEstimatedContextFitting { get; set; } = false;

    /// <summary>Gets or sets the legacy context growth granularity retained for persisted policy compatibility.</summary>
    /// <value>Legacy growth step in tokens; requests no longer grow a selected hardware context.</value>
    public int ContextGrowthStepTokens { get; set; } = 1024;

    /// <summary>Gets or sets the legacy fitted-context ceiling retained for persisted policy compatibility.</summary>
    /// <value>Legacy fitted-context limit; it is retained for persisted policy compatibility.</value>
    public int MaximumFittedContextTokens { get; set; } = 32768;

    /// <summary>Gets or sets the context Ollama is assumed to use when LocalGPT sends no explicit context size.</summary>
    /// <value>Assumed provider default context in tokens.</value>
    public int AssumedProviderDefaultContextTokens { get; set; } = 4096;

    /// <summary>Gets or sets the upper bound for the number of predicted tokens (thinking plus visible answer).</summary>
    /// <value>Maximum output tokens.</value>
    public int MaximumOutputTokens { get; set; } = 262144;

    /// <summary>Gets or sets the smallest output a request is reduced to when prompt plus output would exceed the context ceiling.</summary>
    /// <value>Minimum fitted output tokens; rows saved before 7.1.9 without this field use 1024.</value>
    public int MinimumFittedOutputTokens { get; set; } = 1024;
}
