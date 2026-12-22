using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.Localization;
using Microsoft.Extensions.Options;
using ConfigurationRoot = LocalGPT.BusinessObjects.ConfigurationRoot;

namespace LocalGPT.Services;

/// <summary>Translates text through a specialist model on a configured local provider.</summary>
public sealed class LocalTextTranslationService(ILogger<LocalTextTranslationService> diagnosticLogger,
    IHttpClientFactory clients,
    IOptionsMonitor<ConfigurationRoot> configuration,
    ILocalGptRuntimePolicyDataService runtimePolicy,
    IRegexPatternService regexPatterns,
    ILocalGptLocalizationService localization)
{
    internal const int MaximumTextLength = 4000;
    internal const string CapabilityKey = "localgpt.text.translate";
    internal const string HttpClientName = "LocalGPTTranslation";
    private CultureInfo? MatchCulture(string language, IReadOnlyList<CultureInfo> availableCultures)
    {
        try
        {
            var exact = availableCultures.FirstOrDefault(culture => culture.Name.Equals(language, StringComparison.OrdinalIgnoreCase));
            if (exact is not null)
                return exact;

            var regionalMatches = availableCultures.Where(culture => culture.Parent.Name.Equals(language, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            return regionalMatches.Length == 1 ? regionalMatches[0] : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.MatchCulture failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Discovers a reachable translation model and returns a complete response for review.</summary>
    public async Task<LocalTextTranslationResult> TranslateAsync(
        string text, string sourceLanguage, string targetLanguage, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length > MaximumTextLength)
                throw new InvalidOperationException($"Select between 1 and {MaximumTextLength:N0} characters to translate.");
            cancellationToken.ThrowIfCancellationRequested();
            var availableCultures = localization.GetCompleteCultures().Select(CultureInfo.GetCultureInfo).ToArray();
            var sourceCulture = MatchCulture(sourceLanguage, availableCultures);
            var targetCulture = MatchCulture(targetLanguage, availableCultures);
            if (sourceCulture is null || targetCulture is null || sourceCulture.Equals(targetCulture))
                throw new InvalidOperationException("Choose two different supported languages.");

            var placeholderPatternName = runtimePolicy.GetString("TranslationPlaceholderRegexName");
            var placeholderPattern = await regexPatterns.GetRegexAsync(placeholderPatternName)
                ?? throw new InvalidOperationException("The configured translation placeholder regex is unavailable.");
            cancellationToken.ThrowIfCancellationRequested();

            sourceLanguage = sourceCulture.Name;
            targetLanguage = targetCulture.Name;
            var source = sourceCulture.EnglishName;
            var target = targetCulture.EnglishName;
            var placeholders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var sourceText = placeholderPattern.Replace(text, match =>
            {
                var token = "{LGPTTOKEN" + placeholders.Count.ToString(CultureInfo.InvariantCulture) + "}";
                if (match.Length == 0 || !string.Equals(placeholderPattern.Match(token).Value, token, StringComparison.Ordinal))
                    throw new InvalidOperationException("The translation placeholder regex must match complete placeholders and their generated markers.");
                placeholders.Add(token, match.Value);
                return token;
            });

            var prompt = $"You are a professional {source} ({sourceLanguage}) to {target} ({targetLanguage}) translator. "
                + $"Your goal is to accurately convey the meaning and nuances of the original {source} text while adhering to {target} grammar, vocabulary, and cultural sensitivities.\n"
                + (placeholders.Count > 0 ? "Copy every placeholder in braces unchanged into the translation.\n" : string.Empty)
                + $"Produce only the {target} translation, without any additional explanations or commentary. Please translate the following {source} text into {target}:\n\n\n{sourceText}";

            using var client = clients.CreateClient(HttpClientName);
            var hosts = GetConfiguredHosts(configuration.CurrentValue.AICore);
            var inventories = await Task.WhenAll(hosts.Select(host => DiscoverModelsAsync(client, host, cancellationToken)));
            var routes = inventories.SelectMany(inventory => inventory)
                .OrderByDescending(route => route.Host.PreferredModels.Contains(route.Model))
                .ToArray();
            if (routes.Length == 0)
                throw new InvalidOperationException("No TranslateGemma model is available. Install it on a configured Ollama or LM Studio host, then try again.");

            // Try each configured host before retrying another model on the same host.
            var attempts = routes.DistinctBy(route => route.Host)
                .Concat(routes.GroupBy(route => route.Host).SelectMany(group => group.Skip(1)));
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(TimeSpan.FromMinutes(3));
            var lostPlaceholders = false;
            foreach (var route in attempts)
            {
                if (budget.IsCancellationRequested)
                    break;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(budget.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(90));
                try
                {
                    var answer = await RequestTranslationAsync(client, route, prompt, timeout.Token);
                    if (string.IsNullOrWhiteSpace(answer))
                        continue;

                    var translated = answer.Trim();
                    if (placeholders.Count != 0)
                    {
                        var restored = RestorePlaceholders(translated, placeholders, placeholderPattern);
                        if (restored is null)
                        {
                            lostPlaceholders = true;
                            continue;
                        }
                        translated = restored;
                    }

                    return new(translated, route.Model, route.Host.IsOllama ? "Ollama" : "OpenAI-compatible");
                }
                catch (Exception exception) when (IsProviderFailure(exception, cancellationToken))
                {
                    // Provider errors can contain the submitted text. Keep them out of the work-item error.
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (lostPlaceholders)
                throw new InvalidOperationException("The available translation models returned no complete translation that preserved the placeholders. Try a shorter selection or check the provider in LocalGPT.");

            throw new InvalidOperationException("The available translation models returned no complete translation. Try a shorter selection or check the provider in LocalGPT.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.TranslateAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? RestorePlaceholders(string translation, Dictionary<string, string> placeholders, Regex placeholderPattern)
    {
        try
        {
            var remaining = new HashSet<string>(placeholders.Keys, placeholders.Comparer);
            foreach (Match match in placeholderPattern.Matches(translation))
            {
                if (!remaining.Remove(match.Value))
                    return null;
            }

            return remaining.Count == 0
                ? placeholderPattern.Replace(translation, match => placeholders[match.Value])
                : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.RestorePlaceholders failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private TranslationHost[] GetConfiguredHosts(AICoreOptions? options)
    {
        try
        {
            if (options is null)
                return [];

            var identity = new ProviderModelIdentity();
            var ollama = (options.OllamaCores ?? []).Prepend(options.OllamaCore)
                .Where(item => item is not null)
                .Select(item => (Endpoint: identity.NormalizeEndpoint(item.Uri), IsOllama: true, ApiKey: "", item.ModelName));
            var compatible = (options.ChatGPTLocalCores ?? []).Prepend(options.ChatGPTLocalCore)
                .Where(item => item is not null)
                .Select(item => (Endpoint: identity.NormalizeOpenAiCompatibleEndpoint(item.Endpoint), IsOllama: false, item.ApiKey, item.ModelName));
            return ollama.Concat(compatible)
                .Where(item => Uri.TryCreate(item.Endpoint, UriKind.Absolute, out var uri)
                    && (uri.Scheme is "http" or "https")
                    && uri.UserInfo.Length == 0 && uri.Query.Length == 0 && uri.Fragment.Length == 0)
                .GroupBy(item => (item.Endpoint, item.IsOllama, item.ApiKey))
                .Select(group => new TranslationHost(
                    new Uri(group.Key.Endpoint.TrimEnd('/') + "/"),
                    group.Key.IsOllama,
                    group.Key.ApiKey,
                    group.Select(item => item.ModelName).ToHashSet(StringComparer.OrdinalIgnoreCase)))
                .ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.GetConfiguredHosts failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<TranslationRoute[]> DiscoverModelsAsync(
        HttpClient client, TranslationHost host, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            try
            {
                using var request = CreateRequest(host, HttpMethod.Get, host.IsOllama ? "api/tags" : "models");
                using var response = await client.SendAsync(request, timeout.Token);
                if (!response.IsSuccessStatusCode)
                    return [];
                var data = await response.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
                if (data.ValueKind != JsonValueKind.Object
                    || !data.TryGetProperty(host.IsOllama ? "models" : "data", out var models)
                    || models.ValueKind != JsonValueKind.Array)
                    return [];
                return models.EnumerateArray()
                    .Select(model => host.IsOllama ? ReadString(model, "name") ?? ReadString(model, "model") : ReadString(model, "id"))
                    .OfType<string>()
                    .Where(IsTranslationModel)
                    .Distinct(StringComparer.Ordinal)
                    .Select(model => new TranslationRoute(host, model))
                    .ToArray();
            }
            catch (Exception exception) when (IsProviderFailure(exception, cancellationToken))
            {
                return [];
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.DiscoverModelsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsTranslationModel(string model)
    {
        try
        {
            var name = model[(model.LastIndexOf('/') + 1)..];
            return name.Equals("translategemma", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("translategemma:", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("translategemma-", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.IsTranslationModel failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string?> RequestTranslationAsync(
        HttpClient client, TranslationRoute route, string prompt, CancellationToken cancellationToken)
    {
        try
        {
            var messages = new[] { new { role = "user", content = prompt } };
            using var request = CreateRequest(route.Host, HttpMethod.Post, route.Host.IsOllama ? "api/chat" : "chat/completions");
            request.Content = route.Host.IsOllama
                ? JsonContent.Create(new { model = route.Model, messages, stream = false, options = new { num_ctx = 16384, num_predict = 4096, temperature = 0.1 } })
                : JsonContent.Create(new { model = route.Model, messages, stream = false, max_tokens = 4096, temperature = 0.1 });
            using var response = await client.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
                return null;
            var result = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            if (route.Host.IsOllama)
            {
                return ReadString(result, "done_reason") == "stop" && result.TryGetProperty("message", out var message)
                    ? ReadString(message, "content") : null;
            }
            if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("choices", out var choices)
                || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
                return null;
            var choice = choices[0];
            return ReadString(choice, "finish_reason") == "stop" && choice.TryGetProperty("message", out var completion)
                ? ReadString(completion, "content") : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.RequestTranslationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private HttpRequestMessage CreateRequest(TranslationHost host, HttpMethod method, string path)
    {
        try
        {
            var request = new HttpRequestMessage(method, new Uri(host.Endpoint, path));
            if (!string.IsNullOrWhiteSpace(host.ApiKey))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.ApiKey);
            return request;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.CreateRequest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsProviderFailure(Exception exception, CancellationToken cancellationToken)
    {
        try
        {
            return exception is HttpRequestException or JsonException or IOException
        || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.IsProviderFailure failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? ReadString(JsonElement value, string name)
    {
        try
        {
            return value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property)
            && property.ValueKind == JsonValueKind.String ? property.GetString() : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LocalTextTranslationService.ReadString failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record TranslationHost(Uri Endpoint, bool IsOllama, string ApiKey, HashSet<string> PreferredModels);
    private sealed record TranslationRoute(TranslationHost Host, string Model);
}

/// <summary>Translation and the model that produced it.</summary>
public sealed record LocalTextTranslationResult(string Text, string ModelName, string Provider);
