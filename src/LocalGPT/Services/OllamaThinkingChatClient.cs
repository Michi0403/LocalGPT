using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.Formatting;
using Microsoft.Extensions.AI;
using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services;

/// <summary>
/// Represents an Ollama thinking chat application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public sealed partial class OllamaThinkingChatClient : IChatClient
{
    /// <summary>Whether ordinary inference uses an allocation fitted to its payload rather than a benchmark allocation.</summary>
    private readonly bool fitContextToRequest;

    // DXAIChat reparses the accumulated Markdown snapshot for every streamed update.
    // Coalescing very small provider deltas into a ~20 FPS presentation cadence prevents
    // long answers from building a render backlog while preserving genuinely live output.
    /// <summary>
    /// Defines the streaming presentation batch characters constant used by <see cref="OllamaThinkingChatClient"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const int StreamingPresentationBatchCharacters = 96;
    /// <summary>
    /// Defines the streaming presentation max latency milliseconds constant used by <see cref="OllamaThinkingChatClient"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const int StreamingPresentationMaxLatencyMilliseconds = 45;
    private readonly McpAccessService? toolScopes;

    private async Task<(int Rounds, int Calls)> ReadToolLimitsAsync(Guid? conversationId, CancellationToken token)
    {
        try
        {
            if (!automaticToolsEnabled) return (0, 0);
            (int? Rounds, int? Calls) limits = toolScopes is null ? default :
                await toolScopes.ReadToolLimitsAsync(conversationId, token).ConfigureAwait(false);
            return (limits.Rounds ?? councilRuntime.OllamaMaximumAutomaticToolRounds,
                limits.Calls ?? councilRuntime.OllamaMaximumAutomaticToolCalls);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaThinkingChatClient.ReadToolLimitsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Rejects the entire next batch before routing any part of it through the registry.</summary>
    private string? CheckToolBudget(long rounds, long calls, int requested, int roundLimit, int callLimit)
    {
        try
        {
            if ((roundLimit == 0 || rounds < roundLimit) && (callLimit == 0 || requested <= callLimit - calls))
                return null;

            var reason = roundLimit > 0 && rounds >= roundLimit ? "round limit" : "call limit";
            logger.LogWarning("Stopped automatic Ollama tools at the {Reason} after {Rounds} rounds and {Calls} requests. Rejected {Requested} more.",
                reason, rounds, calls, requested);
            string Display(int value) => value == 0 ? "unlimited" : value.ToString();
            return $"LocalGPT reached the automatic tool {reason} ({rounds}/{Display(roundLimit)} rounds, {calls}/{Display(callLimit)} calls). " +
                $"The next batch of {requested} was skipped. Review earlier results before continuing.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OllamaThinkingChatClient.CheckToolBudget failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Gets the operator-configured tool-result character ceiling from database-backed runtime policy.</summary>
    /// <value>The max tool result characters value exposed by <see cref="OllamaThinkingChatClient"/>.</value>
    private int MaxToolResultCharacters => councilRuntime.OllamaMaximumToolResultCharacters;

    /// <summary>
    /// Stores the internal JSON options state used by <see cref="OllamaThinkingChatClient"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions jsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Stores the HTTP client dependency used by <see cref="OllamaThinkingChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly HttpClient http;
    /// <summary>
    /// Stores the internal model state used by <see cref="OllamaThinkingChatClient"/> while executing its surrounding workflow.
    /// </summary>
    private readonly string model;
    /// <summary>
    /// Stores the internal keep alive state used by <see cref="OllamaThinkingChatClient"/> while executing its surrounding workflow.
    /// </summary>
    private readonly string keepAlive;
    private readonly CouncilContextDelivery? contextDelivery;
    /// <summary>
    /// Stores the internal context length state used by <see cref="OllamaThinkingChatClient"/> while executing its surrounding workflow.
    /// </summary>
    private readonly int? contextLength;
    /// <summary>
    /// Stores the internal num GPU state used by <see cref="OllamaThinkingChatClient"/> while executing its surrounding workflow.
    /// </summary>
    private readonly int? numGpu;
    /// <summary>
    /// Stores the logger used by <see cref="OllamaThinkingChatClient"/> to record operational diagnostics without coupling callers to logging details.
    /// </summary>
    private readonly ILogger logger;
    /// <summary>
    /// Stores the internal provider options state used by <see cref="OllamaThinkingChatClient"/> while executing its surrounding workflow.
    /// </summary>
    private readonly OllamaCoreOptions providerOptions;
    /// <summary>
    /// Stores the chat response formatter factory dependency used by <see cref="OllamaThinkingChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IChatResponseFormatterFactory formatterFactory;
    /// <summary>
    /// Stores the chat protocol resolver dependency used by <see cref="OllamaThinkingChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IChatProtocolResolver protocolResolver;
    /// <summary>
    /// Stores the prompt config service dependency used by <see cref="OllamaThinkingChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IPromptConfigService? promptConfigService;
    /// <summary>
    /// Stores the DevExpress AI function registry dependency used by <see cref="OllamaThinkingChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IDxAiFunctionRegistry? functionRegistry;
    private readonly IDxAiFunctionCatalogService? functionCatalog;
    /// <summary>
    /// Stores the DevExpress AI function call recovery service dependency used by <see cref="OllamaThinkingChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IDxAiFunctionCallRecoveryService? functionCallRecovery;
    /// <summary>
    /// Stores the internal automatic tools enabled state used by <see cref="OllamaThinkingChatClient"/> while executing its surrounding workflow.
    /// </summary>
    private readonly bool automaticToolsEnabled;
    /// <summary>Stores an optional exact registered-function allow-list for provider-native automatic tools.</summary>
    private readonly HashSet<string>? automaticFunctionAllowList;
    /// <summary>Stores the current scoped chat/project identity so provider-native tool calls resolve conversation-owned resources such as ASCII games.</summary>
    private readonly IChatSessionContext? sessionContext;
    /// <summary>Immutable Council project binding captured when this provider client was opened.</summary>
    private readonly CouncilExecutionIdentity? councilExecutionIdentity;
    /// <summary>
    /// Stores the internal throw on failure state used by <see cref="OllamaThinkingChatClient"/> while executing its surrounding workflow.
    /// </summary>
    private readonly bool throwOnFailure;
    /// <summary>
    /// Stores the council runtime service dependency used by <see cref="OllamaThinkingChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly CouncilRuntimeService councilRuntime;

    /// <summary>
    /// Initializes a new <see cref="OllamaThinkingChatClient"/> instance and captures the dependencies or initial state required by its Ollama thinking chat workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="councilRuntime">Council runtime service dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="keepAlive">Keep alive value supplied to the Ollama thinking chat operation and used when producing its result.</param>
    /// <param name="contextLength">Context length value supplied to the Ollama thinking chat operation and used when producing its result.</param>
    /// <param name="timeout">Timeout value supplied to the Ollama thinking chat operation and used when producing its result.</param>
    /// <param name="numGpu">Num gpu value supplied to the Ollama thinking chat operation and used when producing its result.</param>
    /// <param name="formatterFactory">Chat response formatter factory dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="protocolResolver">Chat protocol resolver dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="promptConfigService">Prompt config service dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="functionCatalog">Persisted AI exposure policy for advertised and recovered tools.</param>
    /// <param name="functionRegistry">Devexpress ai function registry dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="functionCallRecovery">Devexpress ai function call recovery service dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="enableAutomaticTools">Value indicating whether enable automatic tools should apply to this operation.</param>
    /// <param name="throwOnFailure">Value indicating whether throw on failure should apply to this operation.</param>
    /// <param name="automaticFunctionAllowList">Optional native-function preference/allow-list. Null or empty advertises all registered automatic-safe functions; a nonempty list advertises the named functions. The Council policy determines whether names are preferences or a strict boundary.</param>
    /// <param name="sessionContext">Optional scoped chat/project identity propagated into provider-native automatic DXFunction calls.</param>
    /// <param name="fitContextToRequest">Whether to use the smallest measured allocation within the selected road for normal inference.</param>
    /// <param name="contextDelivery">Captures the actual body of each Council HTTP call, including corrective turns.</param>
    /// <param name="councilExecutionIdentity">Run-owned project binding, when this client runs inside a Council phase.</param>
    /// <param name="toolScopes">Local chat and participant overrides for automatic function rounds and calls.</param>
    public OllamaThinkingChatClient(
        OllamaCoreOptions options,
        ILogger logger,
        CouncilRuntimeService councilRuntime,
        string? keepAlive = null,
        int? contextLength = null,
        TimeSpan? timeout = null,
        int? numGpu = null,
        IChatResponseFormatterFactory? formatterFactory = null,
        IChatProtocolResolver? protocolResolver = null,
        IPromptConfigService? promptConfigService = null,
        IDxAiFunctionRegistry? functionRegistry = null,
        IDxAiFunctionCallRecoveryService? functionCallRecovery = null,
        bool enableAutomaticTools = true,
        bool throwOnFailure = false,
        IReadOnlyCollection<string>? automaticFunctionAllowList = null,
        IChatSessionContext? sessionContext = null,
        bool fitContextToRequest = false,
        CouncilExecutionIdentity? councilExecutionIdentity = null, CouncilContextDelivery? contextDelivery = null,
        IDxAiFunctionCatalogService? functionCatalog = null, McpAccessService? toolScopes = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        this.toolScopes = toolScopes;
        this.contextDelivery = contextDelivery;
        this.functionCatalog = functionCatalog;
        this.fitContextToRequest = fitContextToRequest;
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        this.councilRuntime = councilRuntime ?? throw new ArgumentNullException(nameof(councilRuntime));
        providerOptions = options;
        this.formatterFactory = formatterFactory
            ?? throw new ArgumentNullException(nameof(formatterFactory));
        this.protocolResolver = protocolResolver
            ?? throw new ArgumentNullException(nameof(protocolResolver));
        this.promptConfigService = promptConfigService
            ?? throw new ArgumentNullException(nameof(promptConfigService));
        this.functionRegistry = functionRegistry;
        this.functionCallRecovery = functionCallRecovery;
        automaticToolsEnabled = enableAutomaticTools;
        this.sessionContext = sessionContext;
        this.councilExecutionIdentity = councilExecutionIdentity;
        this.automaticFunctionAllowList = automaticFunctionAllowList is { Count: > 0 }
            ? automaticFunctionAllowList.Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : null;
        this.throwOnFailure = throwOnFailure;

        model = string.IsNullOrWhiteSpace(options.ModelName)
            ? throw new ArgumentException("An Ollama model name is required.", nameof(options))
            : options.ModelName.Trim();
        this.keepAlive = string.IsNullOrWhiteSpace(keepAlive) ? "10m" : keepAlive.Trim();
        this.contextLength = contextLength;
        this.numGpu = numGpu;

        var endpoint = options.Uri?.TrimEnd('/');
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var baseAddress) ||
            (baseAddress.Scheme != Uri.UriSchemeHttp && baseAddress.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("An absolute HTTP(S) Ollama endpoint is required.", nameof(options));
        }

        http = new HttpClient
        {
            BaseAddress = baseAddress,
            Timeout = timeout ?? TimeSpan.FromMinutes(10)
        };
    }

    /// <summary>
    /// Retrieves response for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="messages">Chat message dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The chat response produced by the operation.</returns>
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var chatSession = sessionContext?.Snapshot();
            var conversation = await CreateConversationAsync(messages, cancellationToken).ConfigureAwait(false);
            var automaticToolTrace = new StringBuilder();
            OllamaChatResponse? response = null;

            var (roundLimit, callLimit) = await ReadToolLimitsAsync(chatSession?.ConversationId, cancellationToken).ConfigureAwait(false);
            long calls = 0;
            for (long round = 0; roundLimit == 0 || round <= roundLimit; round++)
            {
                var preparedResponse = await SendAsync(conversation, options, stream: false, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(preparedResponse.PreflightFailure))
                {
                    // Retain the existing failure channel for unrelated request preparation
                    // errors. A heuristic context estimate no longer emits this failure.
                    return CreateFailureResponse(automaticToolTrace.ToString() +
                        preparedResponse.PreflightFailure + (round > 0 ? ";priorToolActivity=true;" : string.Empty));
                }
                response = preparedResponse.Response;
                if (response is null)
                {
                    if (throwOnFailure)
                        throw new InvalidOperationException($"Ollama model '{model}' returned no response.");
                    return CreateFailureResponse("Ollama returned no response. Verify that the selected model is available and the local runtime is healthy.");
                }

                if (!automaticToolsEnabled)
                    break;

                var toolCalls = response.Message?.ToolCalls;
                if (toolCalls is not { Count: > 0 } && response.Message is { Content.Length: > 0 } message && functionCallRecovery is not null)
                {
                    var recovered = functionCallRecovery.Recover(message.Content, automaticInvocation: true);
                    if (recovered.Recognized)
                    {
                        toolCalls = ToOllamaToolCalls(recovered.Calls);
                        message.Content = recovered.VisibleContent;
                        message.ToolCalls = toolCalls;
                    }
                }
                if (toolCalls is not { Count: > 0 })
                    break;

                if (CheckToolBudget(round, calls, toolCalls.Count, roundLimit, callLimit) is { } stop)
                    return CreateFailureResponse(automaticToolTrace.ToString() + stop);
                calls += toolCalls.Count;

                conversation.Add(CloneMessage(response.Message!));
                foreach (var call in toolCalls)
                    automaticToolTrace.Append(BuildOllamaFunctionCallTrace(call));
                var nonStreamingToolResults = await AppendAutomaticToolResultsAsync(conversation, toolCalls, chatSession, cancellationToken).ConfigureAwait(false);
                foreach (var trace in nonStreamingToolResults)
                    automaticToolTrace.Append(trace);
            }

            if (response is null)
            {
                if (throwOnFailure)
                    throw new InvalidOperationException($"Ollama model '{model}' returned no response.");
                return CreateFailureResponse("Ollama returned no response. Verify that the selected model is available and the local runtime is healthy.");
            }

            // JSON consumers must receive the final payload without HTML or thinking markup.
            if (ResponseSchema(options).HasValue)
                return new ChatResponse(new ChatMessage(ChatRole.Assistant, response.Message?.Content ?? string.Empty));
            var responseContents = await CreateContentsAsync(response, cancellationToken).ConfigureAwait(false);
            if (automaticToolTrace.Length > 0)
                responseContents.Insert(0, new TextContent(automaticToolTrace.ToString()));
            return new ChatResponse(new ChatMessage(ChatRole.Assistant, responseContents));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ollama non-streaming response failed for model {Model}.", model);
            if (throwOnFailure)
                throw;
            return CreateFailureResponse($"Ollama model '{model}' could not complete the response. Review LocalGPT application logs and verify the local runtime.");
        }
    }

    /// <summary>
    /// Retrieves streaming response for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="messages">Chat message dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The i async enumerable chat response update produced by the operation.</returns>
    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var operationId = Guid.NewGuid();
        using var operationScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["OperationId"] = operationId,
            ["Operation"] = "OllamaStreamingChat",
            ["Model"] = model
        });

        try
        {
            var chatSession = sessionContext?.Snapshot();
            var missingFinalAnswerNotice = await GetPromptAsync("MissingFinalAnswerNotice", cancellationToken).ConfigureAwait(false);
            var protocol = protocolResolver.Resolve(providerOptions);
            var conversation = await CreateConversationAsync(messages, cancellationToken).ConfigureAwait(false);
            var recovery = automaticToolsEnabled ? functionCallRecovery : null;

            var (roundLimit, callLimit) = await ReadToolLimitsAsync(chatSession?.ConversationId, cancellationToken).ConfigureAwait(false);
            long calls = 0;
            for (long round = 0; roundLimit == 0 || round <= roundLimit; round++)
            {
                var formatter = formatterFactory.Create(protocol, missingFinalAnswerNotice);
                var preparedRequest = await CreateRequestAsync(conversation, options, stream: true, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(preparedRequest.PreflightFailure))
                {
                    // Keep the existing structured preparation-failure channel.
                    // Estimated context overflow is never returned through it.
                    yield return CreateStreamingUpdate(preparedRequest.PreflightFailure +
                        (round > 0 ? ";priorToolActivity=true;" : string.Empty));
                    yield break;
                }
                var request = preparedRequest.Request!;

                var waitingUpdate = councilRuntime.OllamaThinkingChatClientCreateStreamingStatusUpdate(
                    $"LocalGPT is preparing the request for Ollama model {model}. Waiting for the local runtime to accept the stream...",
                    logger);
                if (waitingUpdate is not null)
                    yield return waitingUpdate;

                var transport = await SendRequestWithToolFallbackAsync(
                        request,
                        HttpCompletionOption.ResponseHeadersRead,
                        cancellationToken)
                    .ConfigureAwait(false);
                if (transport.PreflightFailure is not null)
                {
                    yield return CreateStreamingUpdate(transport.PreflightFailure +
                        (round > 0 ? ";priorToolActivity=true;" : string.Empty));
                    yield break;
                }
                using var response = transport.Response!;

                await councilRuntime.OllamaThinkingChatClientEnsureSuccessOrThrowAsync(response, cancellationToken, logger)
                    .ConfigureAwait(false);

                var acceptedUpdate = councilRuntime.OllamaThinkingChatClientCreateStreamingStatusUpdate(
                    "Ollama accepted the request. Waiting for streamed model output...",
                    logger);
                if (acceptedUpdate is not null)
                    yield return acceptedUpdate;

                var toolCalls = new List<OllamaToolCall>();
                var assistantContent = new StringBuilder();
                var assistantThinking = new StringBuilder();
                var pendingContent = new StringBuilder();
                var pendingVisiblePresentation = new StringBuilder();
                var pendingThinkingPresentation = new StringBuilder();
                var presentationFlushClock = Stopwatch.StartNew();
                var contentModeDecided = false;
                var bufferPotentialFunctionText = false;

                var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredStreamAsyncDisposal = stream.ConfigureAwait(false);
                using var reader = new StreamReader(stream);

                var streamReadCanceled = false;
                while (true)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        streamReadCanceled = true;
                        break;
                    }
                    string? line = null;
                    try
                    {
                        line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        // StreamReader surfaces token cancellation from framework code as TaskCanceledException.
                        // Keep that expected control-flow exception inside the provider adapter so Visual Studio
                        // does not classify a normal Council timeout/round interruption as user-unhandled.
                        // The caller still owns the same token and checks it immediately after enumeration.
                        streamReadCanceled = true;
                    }
                    catch (HttpIOException) when (cancellationToken.IsCancellationRequested)
                    {
                        // Some transports report the same canceled read as an HTTP I/O abort instead.
                        // Normalize it to the same clean iterator completion path.
                        streamReadCanceled = true;
                    }
                    if (streamReadCanceled || line is null)
                        break;
                    if (string.IsNullOrWhiteSpace(line))
                        continue;

                    OllamaChatResponse? chunk;
                    try
                    {
                        chunk = JsonSerializer.Deserialize<OllamaChatResponse>(line, jsonOptions);
                    }
                    catch (JsonException ex)
                    {
                        logger.LogDebug(ex, "Ignored a malformed Ollama streaming frame for model {Model}.", model);
                        continue;
                    }

                    if (chunk?.PromptEvalCount is not null || chunk?.EvalCount is not null)
                        logger.LogInformation("Ollama observed token usage for {Model} at {Provider}: prompt {PromptTokens}, output {OutputTokens}, allocated context {Context}.",
                            model, http.BaseAddress?.Authority, chunk?.PromptEvalCount, chunk?.EvalCount, request.Options?.NumCtx);
                    if (automaticToolsEnabled && chunk?.Message?.ToolCalls is { Count: > 0 } chunkCalls)
                        toolCalls.AddRange(chunkCalls);

                    // Whitespace can arrive as its own streamed token. Dropping whitespace-only chunks here
                    // joins words across token boundaries (for example "from0" instead of "from 0") in visible thinking.
                    if (!string.IsNullOrEmpty(chunk?.Message?.Thinking))
                    {
                        if (pendingVisiblePresentation.Length > 0)
                        {
                            foreach (var text in formatter.AppendContent(pendingVisiblePresentation.ToString()))
                                yield return CreateStreamingUpdate(text);
                            pendingVisiblePresentation.Clear();
                            presentationFlushClock.Restart();
                        }

                        assistantThinking.Append(chunk.Message.Thinking);
                        pendingThinkingPresentation.Append(chunk.Message.Thinking);
                        if (pendingThinkingPresentation.Length >= StreamingPresentationBatchCharacters
                            || presentationFlushClock.ElapsedMilliseconds >= StreamingPresentationMaxLatencyMilliseconds)
                        {
                            foreach (var text in formatter.AppendThinking(pendingThinkingPresentation.ToString()))
                                yield return CreateStreamingUpdate(text);
                            pendingThinkingPresentation.Clear();
                            presentationFlushClock.Restart();
                        }
                    }

                    if (!string.IsNullOrEmpty(chunk?.Message?.Content))
                    {
                        if (pendingThinkingPresentation.Length > 0)
                        {
                            foreach (var text in formatter.AppendThinking(pendingThinkingPresentation.ToString()))
                                yield return CreateStreamingUpdate(text);
                            pendingThinkingPresentation.Clear();
                            presentationFlushClock.Restart();
                        }

                        assistantContent.Append(chunk.Message.Content);
                        if (!contentModeDecided)
                        {
                            pendingContent.Append(chunk.Message.Content);
                            if (!string.IsNullOrWhiteSpace(pendingContent.ToString()))
                            {
                                bufferPotentialFunctionText = recovery?.LooksLikeStructuredFunctionCall(pendingContent.ToString()) == true;
                                contentModeDecided = true;
                                if (!bufferPotentialFunctionText)
                                {
                                    pendingVisiblePresentation.Append(pendingContent.ToString());
                                    pendingContent.Clear();
                                }
                            }
                        }
                        else if (bufferPotentialFunctionText)
                        {
                            pendingContent.Append(chunk.Message.Content);
                        }
                        else
                        {
                            pendingVisiblePresentation.Append(chunk.Message.Content);
                        }

                        if (!bufferPotentialFunctionText
                            && pendingVisiblePresentation.Length > 0
                            && (pendingVisiblePresentation.Length >= StreamingPresentationBatchCharacters
                                || presentationFlushClock.ElapsedMilliseconds >= StreamingPresentationMaxLatencyMilliseconds))
                        {
                            foreach (var text in formatter.AppendContent(pendingVisiblePresentation.ToString()))
                                yield return CreateStreamingUpdate(text);
                            pendingVisiblePresentation.Clear();
                            presentationFlushClock.Restart();
                        }
                    }
                }

                if (streamReadCanceled)
                {
                    logger.LogDebug(
                        "Ollama streaming read for model {Model} observed requested cancellation and returned control to the Council caller without leaking a framework TaskCanceledException.",
                        model);
                    yield break;
                }

                if (pendingThinkingPresentation.Length > 0)
                {
                    foreach (var text in formatter.AppendThinking(pendingThinkingPresentation.ToString()))
                        yield return CreateStreamingUpdate(text);
                    pendingThinkingPresentation.Clear();
                }
                if (pendingVisiblePresentation.Length > 0)
                {
                    foreach (var text in formatter.AppendContent(pendingVisiblePresentation.ToString()))
                        yield return CreateStreamingUpdate(text);
                    pendingVisiblePresentation.Clear();
                }

                toolCalls = DeduplicateToolCalls(toolCalls);
                if (toolCalls.Count == 0 && bufferPotentialFunctionText && recovery is not null)
                {
                    var recovered = recovery.Recover(assistantContent.ToString(), automaticInvocation: true);
                    if (recovered.Recognized)
                    {
                        pendingContent.Clear();
                        toolCalls = ToOllamaToolCalls(recovered.Calls);
                        assistantContent.Clear();
                        assistantContent.Append(recovered.VisibleContent);
                        if (!string.IsNullOrWhiteSpace(recovered.VisibleContent))
                        {
                            foreach (var text in formatter.AppendContent(recovered.VisibleContent))
                                yield return CreateStreamingUpdate(text);
                        }
                        var recoveryUpdate = councilRuntime.OllamaThinkingChatClientCreateStreamingStatusUpdate(
                            $"LocalGPT recovered {toolCalls.Count} structured DX function call(s) from provider text and routed them through the normal function policy.",
                            logger);
                        if (recoveryUpdate is not null)
                            yield return recoveryUpdate;
                    }
                }
                else if (toolCalls.Count == 0
                    && recovery is not null
                    && assistantContent.Length > 0
                    && recovery.RecoverTagged(assistantContent.ToString(), automaticInvocation: true) is { Recognized: true } taggedRecovery)
                {
                    // The model wrote the explicit tag after prose, so the first-chunk gate above did not buffer it.
                    // The prose was already streamed; keep it out of re-emission and only route the calls through the registry.
                    toolCalls = ToOllamaToolCalls(taggedRecovery.Calls);
                    assistantContent.Clear();
                    assistantContent.Append(taggedRecovery.VisibleContent);
                    var taggedRecoveryUpdate = councilRuntime.OllamaThinkingChatClientCreateStreamingStatusUpdate(
                        $"LocalGPT recovered {toolCalls.Count} tagged DX function call(s) written after prose and routed them through the normal function policy.",
                        logger);
                    if (taggedRecoveryUpdate is not null)
                        yield return taggedRecoveryUpdate;
                }
                else if (toolCalls.Count == 0
                    && recovery is not null
                    && string.IsNullOrWhiteSpace(assistantContent.ToString())
                    && assistantThinking.Length > 0
                    && recovery.RecoverTagged(assistantThinking.ToString(), automaticInvocation: true) is { Recognized: true } thinkingRecovery)
                {
                    // Some models (gemma4:26b) write the complete explicit call tag into the thinking channel and never
                    // emit an answer. Route it through the normal registry and approval policy instead of losing the work.
                    toolCalls = ToOllamaToolCalls(thinkingRecovery.Calls);
                    var thinkingRecoveryUpdate = councilRuntime.OllamaThinkingChatClientCreateStreamingStatusUpdate(
                        $"LocalGPT recovered {toolCalls.Count} tagged DX function call(s) the model wrote only in its thinking and routed them through the normal function policy.",
                        logger);
                    if (thinkingRecoveryUpdate is not null)
                        yield return thinkingRecoveryUpdate;
                }
                if (toolCalls.Count == 0)
                {
                    if (pendingContent.Length > 0)
                    {
                        foreach (var text in formatter.AppendContent(pendingContent.ToString()))
                            yield return CreateStreamingUpdate(text);
                    }
                    foreach (var text in formatter.Complete())
                        yield return CreateStreamingUpdate(text);
                    yield break;
                }

                if (CheckToolBudget(round, calls, toolCalls.Count, roundLimit, callLimit) is { } stop)
                {
                    foreach (var text in formatter.Complete())
                        yield return CreateStreamingUpdate(text);
                    yield return CreateStreamingUpdate("\n\n" + stop);
                    yield break;
                }
                // Keep tool panels outside thinking. Otherwise their closing tags prematurely
                // terminate the thinking filter and leak the remaining text into the next handoff.
                foreach (var text in formatter.CompleteToolTurn())
                    yield return CreateStreamingUpdate(text);
                calls += toolCalls.Count;

                conversation.Add(new OllamaChatMessage
                {
                    Role = "assistant",
                    Content = assistantContent.ToString(),
                    Thinking = assistantThinking.Length == 0 ? null : assistantThinking.ToString(),
                    ToolCalls = toolCalls
                });

                var eligibleFunctions = await GetAutomaticFunctionsAsync(cancellationToken, includeUnlisted: true).ConfigureAwait(false);
                foreach (var call in toolCalls)
                {
                    var registryName = ResolveRegistryFunctionName(call.Function.Name, eligibleFunctions);
                    var toolUpdate = councilRuntime.OllamaThinkingChatClientCreateStreamingStatusUpdate(
                        registryName is null
                            ? $"Ollama requested unknown function {call.Function.Name}; LocalGPT will return a denied tool result."
                            : $"LocalGPT is routing policy-approved function {registryName} through the DX function registry...",
                        logger);
                    if (toolUpdate is not null)
                        yield return toolUpdate;
                    yield return CreateStreamingUpdate(BuildOllamaFunctionCallTrace(call));
                }

                var streamedToolResults = await AppendAutomaticToolResultsAsync(conversation, toolCalls, chatSession, cancellationToken).ConfigureAwait(false);
                foreach (var trace in streamedToolResults)
                    yield return CreateStreamingUpdate(trace);
            }
        }
        finally
        {
            logger.LogInformation("Ended Ollama streaming response for model {Model}.", model);
        }
    }

    /// <summary>
    /// Creates failure response for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="message">Message value supplied to the Ollama thinking chat operation and used when producing its result.</param>
    /// <returns>The chat response produced by the operation.</returns>
    private ChatResponse CreateFailureResponse(string message) {
    try
    {
        return new(new ChatMessage(ChatRole.Assistant, [new TextContent(message)]));
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(CreateFailureResponse)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(CreateFailureResponse)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves service for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="serviceType">Service type value supplied to the Ollama thinking chat operation and used when producing its result.</param>
    /// <param name="serviceKey">Service key value supplied to the Ollama thinking chat operation and used when producing its result.</param>
    /// <returns>The object produced by the operation.</returns>
    public object? GetService(Type serviceType, object? serviceKey = null) {
    try
    {
        return serviceType == typeof(HttpClient) ? http : null;
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(GetService)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(GetService)} failed.");
        throw;
    }
}

    /// <summary>
    /// Releases resources owned by <see cref="OllamaThinkingChatClient"/> and leaves the Ollama thinking chat workflow in a safely disposed state.
    /// </summary>
    public void Dispose() {
    try
    {
        // http.Dispose(); // Disabled: an in-flight Ollama stream may outlive the chat session. Restore only after transport leases track active sends.
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(Dispose)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(Dispose)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs send for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="messages">Ollama chat message dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="stream">Value indicating whether stream should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The Ollama chat response produced by the operation.</returns>
    private async Task<(OllamaChatResponse? Response, string? PreflightFailure)> SendAsync(
        IReadOnlyList<OllamaChatMessage> messages,
        ChatOptions? options,
        bool stream,
        CancellationToken cancellationToken)
    {
        try
        {
            var preparedRequest = await CreateRequestAsync(messages, options, stream, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(preparedRequest.PreflightFailure))
                return (null, preparedRequest.PreflightFailure);
            var request = preparedRequest.Request!;
            var transport = await SendRequestWithToolFallbackAsync(
                    request,
                    HttpCompletionOption.ResponseContentRead,
                    cancellationToken)
                .ConfigureAwait(false);
            if (transport.PreflightFailure is not null)
                return (null, transport.PreflightFailure);
            using var response = transport.Response!;

            await councilRuntime.OllamaThinkingChatClientEnsureSuccessOrThrowAsync(response, cancellationToken, logger)
                .ConfigureAwait(false);

            var providerResponse = await response.Content.ReadFromJsonAsync<OllamaChatResponse>(jsonOptions, cancellationToken).ConfigureAwait(false);
            if (providerResponse?.PromptEvalCount is not null || providerResponse?.EvalCount is not null)
                logger.LogInformation("Ollama observed token usage for {Model} at {Provider}: prompt {PromptTokens}, output {OutputTokens}, allocated context {Context}.",
                    model, http.BaseAddress?.Authority, providerResponse?.PromptEvalCount, providerResponse?.EvalCount, request.Options?.NumCtx);
            return (providerResponse, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Ollama request failed for model {Model}; streaming={Streaming}.", model, stream);
            // Transport failures follow existing provider policy; provider HTTP
            // context rejections are logged by the existing response validator.
            return (null, null);
        }
    }
}
