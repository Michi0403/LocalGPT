using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.Formatting;
using Microsoft.Extensions.AI;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services;

/// <summary>
/// Represents an Ollama thinking chat application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public sealed partial class OllamaThinkingChatClient
{
    internal const string PreferVisibleAnswerOption = "LocalGPT.Ollama.PreferVisibleAnswer";

    private JsonElement? ResponseSchema(ChatOptions? options)
    {
        try
        {
            return !automaticToolsEnabled && options?.ResponseFormat is ChatResponseFormatJson json ? json.Schema : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaThinkingChatClient.ResponseSchema failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Creates conversation for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="messages">Chat message dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<List<OllamaChatMessage>> CreateConversationAsync(
        IEnumerable<ChatMessage> messages,
        CancellationToken cancellationToken)
    {
    try
    {
            var toolNames = new Dictionary<string, string>(StringComparer.Ordinal);
            var mappedMessages = messages
                .SelectMany(message => ToOllamaMessages(message, toolNames))
                .Where(message => !string.IsNullOrWhiteSpace(message.Content) ||
                    message.ToolCalls is { Count: > 0 } || message.Images is { Count: > 0 } ||
                    message.Role == "tool")
                .ToList();

            if (protocolResolver.Resolve(providerOptions) == ChatResponseProtocol.Harmony)
            {
                var harmonyPrompt = await GetPromptAsync("HarmonyResponseProtocol", cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(harmonyPrompt))
                    AddSystemPrompt(mappedMessages, harmonyPrompt);
                else
                    logger.LogWarning("Harmony protocol is selected for model {Model}, but its database prompt is unavailable.", model);
            }

            return mappedMessages;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(CreateConversationAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(CreateConversationAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Creates request for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="messages">Ollama chat message dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="stream">Value indicating whether stream should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>Prepared request; estimated context demand is logged rather than treated as a provider failure.</returns>
    private async Task<(OllamaChatRequest? Request, string? PreflightFailure)> CreateRequestAsync(
        IReadOnlyList<OllamaChatMessage> messages,
        ChatOptions? options,
        bool stream,
        CancellationToken cancellationToken)
    {
    try
    {
            cancellationToken.ThrowIfCancellationRequested();
            var requestMessages = messages.Select(CloneMessage).ToList();
            bool? think = councilRuntime.OllamaThinkingChatClientShouldSkipExplicitThinking(http.BaseAddress, model, logger) ? null : true;
            var tools = await BuildAutomaticToolsAsync(cancellationToken).ConfigureAwait(false);
            if (preferCompactToolCatalog && automaticFunctionAllowList is null && tools is { Count: > 48 })
                tools = GetDiscoveryBrokerTools(tools) ?? tools;
            var modelDetails = await councilRuntime.ResolveOllamaModelDetailsAsync(http, model, logger, cancellationToken).ConfigureAwait(false);
            if (modelDetails?.SupportsCompletion == false)
                return (null, $"Ollama reports {string.Join(", ", modelDetails.Capabilities)} capability. {model} does not support chat");
            OllamaThinkingChoice? effort = null;
            if (options?.AdditionalProperties?.TryGetValue(OllamaThinkingChoice.Option, out var selection) == true &&
                selection is OllamaThinkingChoice choice)
            {
                if (modelDetails?.Efforts.Contains(choice) != true)
                    throw new InvalidOperationException("The selected thinking effort is unavailable on the current model.");
                effort = choice;
                think = choice.Enabled ?? true;
            }
            if (effort is null && think == true && modelDetails?.Capabilities.Contains("thinking", StringComparer.OrdinalIgnoreCase) == true &&
                options?.AdditionalProperties?.TryGetValue(PreferVisibleAnswerOption, out var preferVisibleAnswer) == true &&
                preferVisibleAnswer is true)
            {
                think = false;
            }
            var modelMaximumContext = modelDetails?.MaximumContextTokens;
            var requestedOutput = options?.MaxOutputTokens ?? councilRuntime.OllamaThinkingChatClientDefaultOutputTokens;
            // Ollama may truncate an overlong prompt, and thinking counts against num_predict.
            // Estimate the complete request to guide safe compaction, but never reject it locally.
            var budget = councilRuntime.OllamaThinkingChatClientResolveRequestBudget(
                contextLength,
                requestedOutput,
                think == true,
                MeasureRequestCharacters(requestMessages, tools),
                model,
                logger,
                modelMaximumContext);
            // Only provider reasoning from completed, non-tool assistant turns is expendable.
            // Never remove a user's correction, a system instruction, a tool receipt or a
            // currently active tool transaction to make an otherwise oversized request fit.
            if (budget.PromptExceedsMaximum)
            {
                var lastUserIndex = requestMessages.FindLastIndex(message => message.Role == "user");
                var compactedTurns = 0;
                for (var index = 0; index < lastUserIndex && budget.PromptExceedsMaximum; index++)
                {
                    var message = requestMessages[index];
                    if (message.Role != "assistant" || string.IsNullOrWhiteSpace(message.Content) ||
                        string.IsNullOrEmpty(message.Thinking) || message.ToolCalls is { Count: > 0 })
                        continue;
                    message.Thinking = null;
                    compactedTurns++;
                    budget = councilRuntime.OllamaThinkingChatClientResolveRequestBudget(
                        contextLength, requestedOutput, think == true,
                        MeasureRequestCharacters(requestMessages, tools), model, logger, modelMaximumContext);
                }
                if (compactedTurns > 0)
                    logger.LogInformation("Compacted provider-only reasoning from {Count} completed assistant turns for {Model}; original conversation and tool evidence are unchanged.",
                        compactedTurns, model);
            }

            // Strict scopes never contain the broker. Where it is already allowed,
            // its complete directory still reaches the preferred functions.
            var beforeToolTransaction = requestMessages.All(message =>
                message.Role != "tool" && message.ToolCalls is not { Count: > 0 });
            if (budget.PromptExceedsMaximum && tools is { Count: > 0 } &&
                (automaticFunctionAllowList is null || fitContextToRequest && beforeToolTransaction))
            {
                var compactTools = GetDiscoveryBrokerTools(tools);
                if (compactTools is not null)
                {
                    tools = compactTools;
                    budget = councilRuntime.OllamaThinkingChatClientResolveRequestBudget(
                        contextLength, requestedOutput, think == true,
                        MeasureRequestCharacters(requestMessages, tools), model, logger, modelMaximumContext);
                }
            }
            if (fitContextToRequest && budget.PromptExceedsMaximum && beforeToolTransaction &&
                tools is { Count: > 0 } &&
                GetDiscoveryBrokerTools(tools, brokerOnly: true) is { } brokerOnlyTools)
            {
                tools = brokerOnlyTools;
                budget = councilRuntime.OllamaThinkingChatClientResolveRequestBudget(
                    contextLength, requestedOutput, think == true,
                    MeasureRequestCharacters(requestMessages, tools), model, logger, modelMaximumContext);
            }
            if (tools is { Count: 0 })
                tools = null;
            if (fitContextToRequest && budget.PromptExceedsMaximum && budget.NumCtx is not null)
            {
                var (fitted, thinkingTokens) = councilRuntime.FitOllamaRequestOutput(budget, requestedOutput, think == true, model, logger);
                if (effort is null && fitted.NumPredict != budget.NumPredict && think == true && thinkingTokens == 0)
                    think = false;
                budget = fitted;
            }
            // A serialized-byte estimate cannot prove an Ollama tokenizer/context failure.
            // Keep the useful compacting and broker steps above, but never turn the
            // remaining estimate into a synthetic provider rejection. The exact request
            // and the caller-selected num_ctx are presented to Ollama for its decision.
            if (budget.PromptExceedsMaximum)
                logger.LogInformation(
                    "Sending Ollama request for {Model} despite an estimated context overflow: estimated {Required}, configured {Configured}, advertised {Advertised}. Ollama owns the actual fit decision.",
                    model, budget.RequiredContextTokens,
                    budget.NumCtx?.ToString() ?? "provider default",
                    modelMaximumContext?.ToString() ?? "unknown");
            return (new OllamaChatRequest
            {
                ProjectContext = contextDelivery,
                Model = model,
                Stream = stream,
                Format = stream ? null : ResponseSchema(options),
                Think = effort is null ? think : null,
                Effort = effort,
                KeepAlive = keepAlive,
                Messages = requestMessages,
                Tools = tools,
                ContextCeiling = budget.NumCtx,
                Options = new OllamaRequestOptions
                {
                    NumPredict = budget.NumPredict,
                    NumCtx = budget.NumCtx,
                    NumGpu = numGpu,
                    Temperature = options?.Temperature
                }
            }, null);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(CreateRequestAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(CreateRequestAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Measures the characters Ollama renders into the prompt for this request: message text, previous thinking,
    /// tool-call arguments and the serialized native tool schemas.
    /// </summary>
    /// <param name="requestMessages">Messages sent with the request.</param>
    /// <param name="tools">Native tool definitions attached to the request, if any.</param>
    /// <returns>Total prompt characters used for the context estimate.</returns>
    private long MeasureRequestCharacters(IReadOnlyList<OllamaChatMessage> requestMessages, IReadOnlyList<OllamaToolDefinition>? tools)
    {
        try
        {
            // Measure the actual serialized message and schema shape, including roles,
            // separators, tool names, arguments and any image payloads. This is still
            // an estimate, not the provider's tokenizer or multimodal token count.
            var measurementOptions = new JsonSerializerOptions(jsonOptions)
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };
            long system = 0, user = 0, other = 0;
            foreach (var message in requestMessages)
            {
                var size = Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(message, measurementOptions));
                if (message.Role == "system") system += size;
                else if (message.Role == "user") user += size;
                else other += size;
            }
            var schema = tools is { Count: > 0 } ? Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(tools, measurementOptions)) : 0;
            logger.LogInformation("Ollama payload size for {Model}: system {SystemChars}, user/task {UserChars}, assistant/tool history {OtherChars}, schemas {SchemaChars}, tools {ToolCount}; estimated decoded JSON UTF-8 sizes, no payload contents.",
                model, system, user, other, schema, tools?.Count ?? 0);
            return system + user + other + schema + requestMessages.Count + 2;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not measure the Ollama request size for model {Model}; an unmeasured request will not be sent.", model);
            throw;
        }
    }

}
