using LocalGPT.BusinessObjects;
using System.Net.Http.Json;
using System.Collections.Concurrent;
using System.Text.Json;

namespace LocalGPT.Services
{
    /// <summary>
    /// Reads the Ollama-advertised model context for diagnostic guidance without overriding the caller's configured num_ctx.
    /// </summary>
    public sealed partial class CouncilRuntimeService
    {
        /// <summary>Process-local cache of the model maximum context per provider host and model; only successful lookups are stored.</summary>
        private readonly ConcurrentDictionary<string, (OllamaModelDetails Details, DateTimeOffset Expires)> ollamaModelDetails = new(StringComparer.OrdinalIgnoreCase);

        internal sealed record OllamaModelDetails(int? MaximumContextTokens, string[] Capabilities)
        {
            internal OllamaThinkingChoice[] Efforts { get; init; } = [];
            public bool? SupportsCompletion => Capabilities.Length == 0 ? null : Capabilities.Contains("completion", StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Reads only bounded, unambiguous options reported by the selected model.</summary>
        internal OllamaThinkingChoice[] ReadThinkingValues(JsonElement show)
        {
            try
            {
                if (!show.TryGetProperty("thinking", out var info) || info.ValueKind != JsonValueKind.Object ||
                    !info.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array ||
                    values.GetArrayLength() is 0 or > 16) return [];
                var choices = new List<OllamaThinkingChoice>();
                foreach (var item in values.EnumerateArray())
                {
                    if (item.ValueKind is JsonValueKind.False or JsonValueKind.True)
                        choices.Add(new(item.GetBoolean(), null));
                    else if (item.ValueKind == JsonValueKind.String && item.GetString() is { Length: > 0 and <= 48 } level &&
                        level.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.'))
                        choices.Add(new(null, level));
                }
                return choices.Any(option => option.Enabled != false) ? choices.Distinct().ToArray() : [];
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                serviceLogger.LogError("CouncilRuntimeService.ReadThinkingValues failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        private string ModelDetailsKey(Uri endpoint, string modelName)
        {
            try
            {
                return $"{endpoint.AbsoluteUri.TrimEnd('/')}|{modelName.Trim()}";
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                serviceLogger.LogError("CouncilRuntimeService.ModelDetailsKey failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        internal OllamaModelDetails? GetCachedOllamaModelDetails(Uri endpoint, string modelName)
        {
            try
            {
                return ollamaModelDetails.TryGetValue(ModelDetailsKey(endpoint, modelName), out var cached) &&
            cached.Expires > DateTimeOffset.UtcNow ? cached.Details : null;
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                serviceLogger.LogError("CouncilRuntimeService.GetCachedOllamaModelDetails failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        /// <summary>
        /// Returns the advertised context length Ollama reports for a model through <c>/api/show</c> (<c>model_info</c> key ending in the
        /// runtime value <c>OllamaModelContextLengthKeySuffix</c>). The answer is cached per host and model for the process.
        /// </summary>
        /// <param name="http">HTTP client of the calling chat client; its base address selects the Ollama host.</param>
        /// <param name="modelName">Ollama model name.</param>
        /// <param name="logger">Logger of the calling chat client.</param>
        /// <param name="cancellationToken">Cancellation token of the calling request.</param>
        /// <returns>The model maximum context in tokens, or <see langword="null"/> when it is unknown (lookup failed or no key found).</returns>
        public async Task<int?> OllamaThinkingChatClientResolveModelMaximumContextAsync(
            HttpClient http,
            string modelName,
            ILogger logger,
            CancellationToken cancellationToken)
        {
            try
            {
                return (await ResolveOllamaModelDetailsAsync(http, modelName, logger, cancellationToken).ConfigureAwait(false))?.MaximumContextTokens;
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                serviceLogger.LogError("CouncilRuntimeService.OllamaThinkingChatClientResolveModelMaximumContextAsync failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        internal async Task<OllamaModelDetails?> ResolveOllamaModelDetailsAsync(
            HttpClient http, string modelName, ILogger logger, CancellationToken cancellationToken)
        {
            try
            {
                if (http.BaseAddress is null || string.IsNullOrWhiteSpace(modelName))
                    return null;
                var cacheKey = ModelDetailsKey(http.BaseAddress, modelName);
                if (GetCachedOllamaModelDetails(http.BaseAddress, modelName) is { } cached)
                    return cached;

                var suffix = runtimePolicy.GetString("OllamaModelContextLengthKeySuffix");
                var timeoutSeconds = runtimePolicy.GetInt("OllamaModelDetailsLookupTimeoutSeconds");
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
                using var request = new HttpRequestMessage(HttpMethod.Post, "/api/show")
                {
                    Content = JsonContent.Create(new Dictionary<string, string> { ["model"] = modelName })
                };
                using var response = await http.SendAsync(request, linked.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    logger.LogInformation(
                        "Ollama did not return model details for {Model} (HTTP {Status}); its maximum context is unknown and the configured context is used.",
                        modelName, (int)response.StatusCode);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: linked.Token).ConfigureAwait(false);
                var root = document.RootElement;
                var capabilities = ReadOllamaCapabilities(root);
                int? maximumContext = null;
                if (root.TryGetProperty("model_info", out var modelInfo) && modelInfo.ValueKind == JsonValueKind.Object)
                {
                    var architecture = modelInfo.TryGetProperty("general.architecture", out var family) &&
                        family.ValueKind == JsonValueKind.String ? family.GetString() : null;
                    foreach (var property in modelInfo.EnumerateObject())
                    {
                        if (!property.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
                            property.Value.ValueKind != JsonValueKind.Number ||
                            !property.Value.TryGetInt32(out var contextLength) || contextLength <= 0)
                            continue;
                        maximumContext ??= contextLength;
                        if (architecture is not null && property.Name.Equals(architecture + suffix, StringComparison.OrdinalIgnoreCase))
                        {
                            maximumContext = contextLength;
                            break;
                        }
                    }
                }

                var efforts = ReadThinkingValues(root);
                // Older Ollama servers report a capability without a value list. Never replace an explicit list.
                if (!root.TryGetProperty("thinking", out _) && capabilities.Contains("thinking", StringComparer.OrdinalIgnoreCase))
                    efforts = modelName.StartsWith("gpt-oss:", StringComparison.OrdinalIgnoreCase) || modelName.Equals("gpt-oss", StringComparison.OrdinalIgnoreCase)
                        ? [new(null, "low"), new(null, "medium"), new(null, "high")]
                        : [new(false, null), new(true, null)];
                var details = new OllamaModelDetails(maximumContext, capabilities) { Efforts = efforts };
                ollamaModelDetails[cacheKey] = (details, DateTimeOffset.UtcNow.AddMinutes(10));
                return details;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not read the maximum context of Ollama model {Model}; it is treated as unknown and the configured context is used.", modelName);
                return null;
            }
        }

        internal string[] ReadOllamaCapabilities(JsonElement model)
        {
            try
            {
                if (model.ValueKind != JsonValueKind.Object ||
                    !model.TryGetProperty("capabilities", out var values) || values.ValueKind != JsonValueKind.Array)
                    return [];

                return values.EnumerateArray()
                    .Where(value => value.ValueKind == JsonValueKind.String)
                    .Select(value => value.GetString()!)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                serviceLogger.LogError("CouncilRuntimeService.ReadOllamaCapabilities failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }
    }
}
