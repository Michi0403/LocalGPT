using LocalGPT.BusinessObjects;
using LocalGptConfigurationRoot = LocalGPT.BusinessObjects.ConfigurationRoot;
using LocalGPT.Interfaces;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services;

/// <summary>
/// Coordinates hugging face model catalog behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
/// <param name="httpClientFactory">Http client factory dependency used by the hugging face model catalog workflow to provide the corresponding application capability.</param>
/// <param name="options">Options containing the caller-supplied values that control this operation.</param>
/// <param name="runtimePolicy">Local gpt runtime policy data service dependency used by the hugging face model catalog workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class HuggingFaceModelCatalogService(
    IHttpClientFactory httpClientFactory,
    IOptionsMonitor<LocalGptConfigurationRoot> options,
    ILocalGptRuntimePolicyDataService runtimePolicy,
    ILogger<HuggingFaceModelCatalogService> logger) : IHuggingFaceModelCatalogService
{
    /// <summary>
    /// Performs search as part of the hugging face model catalog service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    public async Task<IReadOnlyList<HuggingFaceModelSearchResult>> SearchAsync(HuggingFaceModelSearchRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(request);
            var query = (request.Query ?? string.Empty).Trim();
            if (query.Length > 300)
                throw new ArgumentException("Hugging Face search query cannot exceed 300 characters.", nameof(request));
            var parameters = runtimePolicy.GetJson<HuggingFaceCatalogRuntimeParameters>("HuggingFaceCatalogRuntimeParametersJson");
            var limit = Math.Clamp(request.Limit, parameters.MinimumResults, parameters.MaximumResults);
            var apiLimit = request.Sort == HuggingFaceModelSort.RecentLiked ? parameters.MaximumResults : limit;
            var apiSort = request.Sort switch
            {
                HuggingFaceModelSort.Likes => "likes",
                HuggingFaceModelSort.Recent or HuggingFaceModelSort.RecentLiked => "lastModified",
                _ => "downloads"
            };
            var tokenName = options.CurrentValue.PythonCore?.HuggingFaceTokenEnvironmentVariable;
            var token = string.IsNullOrWhiteSpace(tokenName) ? null : Environment.GetEnvironmentVariable(tokenName.Trim());
            var client = httpClientFactory.CreateClient("LocalGPTHuggingFace");
            var route = $"https://huggingface.co/api/models?search={Uri.EscapeDataString(query)}&limit={apiLimit}&sort={apiSort}&direction=-1&full=true";
            var batches = await Task.WhenAll(GetPipelineTags(request.Capability).Select(pipelineTag =>
                SearchPageAsync(client, route, pipelineTag, token, request.Capability, cancellationToken))).ConfigureAwait(false);
            var results = batches.SelectMany(batch => batch)
                .DistinctBy(model => model.ModelId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (results.Count == 0 && query.Length > 0 && request.Capability != LocalAiCapability.Unknown)
            {
                // A repository can advertise its capability through tags or its name without setting a pipeline.
                results = await SearchPageAsync(client, route, null, token, request.Capability, cancellationToken).ConfigureAwait(false);
            }

            IEnumerable<HuggingFaceModelSearchResult> ordered;
            if (request.Sort == HuggingFaceModelSort.RecentLiked)
            {
                var cutoff = DateTime.UtcNow.AddDays(-Math.Clamp(request.RecentWindowDays, parameters.MinimumRecentWindowDays, parameters.MaximumRecentWindowDays));
                var recent = results.Where(item => item.LastModifiedUtc is not null && item.LastModifiedUtc >= cutoff).ToList();
                if (recent.Count > 0)
                    ordered = recent.OrderByDescending(item => item.Likes).ThenByDescending(item => item.LastModifiedUtc);
                else
                    ordered = results.OrderByDescending(item => item.LastModifiedUtc).ThenByDescending(item => item.Likes);
            }
            else if (request.Sort == HuggingFaceModelSort.Likes)
                ordered = results.OrderByDescending(item => item.Likes).ThenByDescending(item => item.Downloads);
            else if (request.Sort == HuggingFaceModelSort.Recent)
                ordered = results.OrderByDescending(item => item.LastModifiedUtc);
            else
                ordered = results.OrderByDescending(item => item.Downloads);

            var bounded = ordered.Take(limit).ToList();
            logger.LogInformation("Hugging Face metadata search returned {Count} compatible result(s) with sort {Sort}; query text and credentials were omitted from logs.", bounded.Count, request.Sort);
            return bounded;
        }
        catch (OperationCanceledException)
        {
            logger.LogDebug("Hugging Face metadata search was canceled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError("Hugging Face metadata search failed with {ExceptionType}.", exception.GetType().Name);
            throw;
        }
    }

    private string?[] GetPipelineTags(LocalAiCapability capability)
    {
        try
        {
            return capability switch
    {
        LocalAiCapability.ImageGeneration => ["text-to-image"],
        LocalAiCapability.ImageEditing => ["image-to-image"],
        LocalAiCapability.TextToVideo => ["text-to-video"],
        LocalAiCapability.ImageToVideo => ["image-to-video"],
        LocalAiCapability.SpeechRecognition => ["automatic-speech-recognition"],
        LocalAiCapability.SpeechSynthesis => ["text-to-speech"],
        LocalAiCapability.AudioGeneration => ["text-to-audio"],
        LocalAiCapability.ImageUnderstanding => ["image-text-to-text", "visual-question-answering"],
        LocalAiCapability.VideoUnderstanding => ["video-text-to-text", "video-classification"],
        LocalAiCapability.Embeddings => ["feature-extraction", "sentence-similarity"],
        _ => [null]
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HuggingFaceModelCatalogService.GetPipelineTags failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<List<HuggingFaceModelSearchResult>> SearchPageAsync(
        HttpClient client, string route, string? pipelineTag, string? token, LocalAiCapability capability,
        CancellationToken cancellationToken)
    {
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Get, pipelineTag is null
                ? route
                : $"{route}&pipeline_tag={Uri.EscapeDataString(pipelineTag)}");
            if (!string.IsNullOrWhiteSpace(token))
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            message.Headers.UserAgent.ParseAdd("LocalGPT/4.9.4");

            using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            var results = new List<HuggingFaceModelSearchResult>();
            if (document.RootElement.ValueKind != JsonValueKind.Array)
                return results;
            foreach (var item in document.RootElement.EnumerateArray())
                {
                    var modelId = GetString(item, "modelId");
                    if (string.IsNullOrWhiteSpace(modelId))
                        modelId = GetString(item, "id");
                    if (string.IsNullOrWhiteSpace(modelId))
                        continue;
                    var tags = item.TryGetProperty("tags", out var tagsNode) && tagsNode.ValueKind == JsonValueKind.Array
                        ? tagsNode.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String).Select(value => value.GetString() ?? string.Empty).Where(value => value.Length > 0).ToList()
                        : [];
                    var modelPipelineTag = GetString(item, "pipeline_tag");
                    var capabilities = DetectCapabilities(modelId, modelPipelineTag, tags);
                    if (capability != LocalAiCapability.Unknown && !capabilities.Contains(capability))
                        continue;
                    results.Add(new HuggingFaceModelSearchResult
                    {
                        ModelId = modelId,
                        Author = modelId.Contains('/') ? modelId[..modelId.IndexOf('/')] : string.Empty,
                        PipelineTag = modelPipelineTag,
                        LibraryName = GetString(item, "library_name"),
                        IsPrivate = GetBoolean(item, "private"),
                        IsGated = item.TryGetProperty("gated", out var gated) && gated.ValueKind is JsonValueKind.True or JsonValueKind.String,
                        Downloads = GetInt64(item, "downloads"),
                        Likes = (int)Math.Min(int.MaxValue, GetInt64(item, "likes")),
                        LastModifiedUtc = DateTime.TryParse(GetString(item, "lastModified"), out var modified) ? modified.ToUniversalTime() : null,
                        Tags = tags,
                        Capabilities = capabilities
                    });
                }
            return results;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HuggingFaceModelCatalogService.SearchPageAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs detect capabilities as part of the hugging face model catalog service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="modelId">Identifier of the model to use for this operation.</param>
    /// <param name="pipelineTag">Pipeline tag value supplied to the hugging face model catalog operation and used when producing its result.</param>
    /// <param name="tags">String dependency used by the hugging face model catalog workflow to provide the corresponding application capability.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<LocalAiCapability> DetectCapabilities(string modelId, string pipelineTag, IReadOnlyCollection<string> tags)
    {
    try
    {
            var evidence = string.Join(' ', new[] { modelId, pipelineTag }.Concat(tags)).ToLowerInvariant();
            var result = new HashSet<LocalAiCapability>();
            if (evidence.Contains("text-to-image") || evidence.Contains("image-generation") || evidence.Contains("diffusion") || evidence.Contains("flux") || evidence.Contains("qwen-image") || evidence.Contains("z-image"))
                result.Add(LocalAiCapability.ImageGeneration);
            if (evidence.Contains("image-to-image") || evidence.Contains("image-edit"))
                result.Add(LocalAiCapability.ImageEditing);
            if (evidence.Contains("text-to-video") || evidence.Contains("video-generation") || evidence.Contains("wan2") || evidence.Contains("wan-"))
                result.Add(LocalAiCapability.TextToVideo);
            if (evidence.Contains("image-to-video"))
                result.Add(LocalAiCapability.ImageToVideo);
            if (evidence.Contains("automatic-speech-recognition") || evidence.Contains("whisper") || evidence.Contains("speech-recognition") || evidence.Contains("asr"))
                result.Add(LocalAiCapability.SpeechRecognition);
            if (evidence.Contains("text-to-speech") || evidence.Contains("speech-synthesis"))
                result.Add(LocalAiCapability.SpeechSynthesis);
            if (evidence.Contains("text-to-audio") || evidence.Contains("audio-generation"))
                result.Add(LocalAiCapability.AudioGeneration);
            if (evidence.Contains("image-text-to-text") || evidence.Contains("visual-question-answering") || evidence.Contains("vision-language"))
                result.Add(LocalAiCapability.ImageUnderstanding);
            if (evidence.Contains("video-text-to-text") || evidence.Contains("video-classification") || evidence.Contains("video-understanding") || evidence.Contains("video-language"))
                result.Add(LocalAiCapability.VideoUnderstanding);
            if (evidence.Contains("feature-extraction") || evidence.Contains("sentence-similarity") || evidence.Contains("sentence-transformers") || evidence.Contains("embedding"))
                result.Add(LocalAiCapability.Embeddings);
            return result.OrderBy(value => value).ToList();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HuggingFaceModelCatalogService)}.{nameof(DetectCapabilities)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HuggingFaceModelCatalogService)}.{nameof(DetectCapabilities)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves string as part of the hugging face model catalog service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="element">Element value supplied to the hugging face model catalog operation and used when producing its result.</param>
    /// <param name="name">Name value supplied to the hugging face model catalog operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string GetString(JsonElement element, string name) {
    try
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HuggingFaceModelCatalogService)}.{nameof(GetString)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HuggingFaceModelCatalogService)}.{nameof(GetString)} failed.");
        throw;
    }
}
    /// <summary>
    /// Retrieves boolean as part of the hugging face model catalog service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="element">Element value supplied to the hugging face model catalog operation and used when producing its result.</param>
    /// <param name="name">Name value supplied to the hugging face model catalog operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool GetBoolean(JsonElement element, string name) {
    try
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HuggingFaceModelCatalogService)}.{nameof(GetBoolean)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HuggingFaceModelCatalogService)}.{nameof(GetBoolean)} failed.");
        throw;
    }
}
    /// <summary>
    /// Retrieves int64 as part of the hugging face model catalog service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="element">Element value supplied to the hugging face model catalog operation and used when producing its result.</param>
    /// <param name="name">Name value supplied to the hugging face model catalog operation and used when producing its result.</param>
    /// <returns>The long produced by the operation.</returns>
    private long GetInt64(JsonElement element, string name) {
    try
    {
        return element.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HuggingFaceModelCatalogService)}.{nameof(GetInt64)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HuggingFaceModelCatalogService)}.{nameof(GetInt64)} failed.");
        throw;
    }
}
}
