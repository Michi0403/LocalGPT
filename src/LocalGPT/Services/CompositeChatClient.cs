using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.Extensions.AI;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
namespace LocalGPT.Services;

/// <summary>
/// Represents a composite chat application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public class CompositeChatClient : IChatClient
{
    // This instance belongs to one chat circuit. Never look up a "last active" browser.
    private BrowserAssignment? pendingBrowser;

    internal void ArmBrowser(BrowserAssignment assignment)
    {
        try
        {
            Interlocked.Exchange(ref pendingBrowser, assignment)?.Dispose();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            _logger.LogError("CompositeChatClient.ArmBrowser failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void DetachBrowser(BrowserAssignment assignment)
    {
        try
        {
            Interlocked.CompareExchange(ref pendingBrowser, null, assignment);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            _logger.LogError("CompositeChatClient.DetachBrowser failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal BrowserAssignment? TakeBrowser(string route)
    {
        try
        {
            var job = Volatile.Read(ref pendingBrowser);
            return job != null && job.Matches(route) &&
                ReferenceEquals(Interlocked.CompareExchange(ref pendingBrowser, null, job), job) ? job : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            _logger.LogError("CompositeChatClient.TakeBrowser failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

      /// <summary>
      /// Gets the available chat clients collection maintained or exposed by this composite chat instance for downstream processing.
      /// </summary>
      /// <value>The available chat clients value exposed by <see cref="CompositeChatClient"/>.</value>
      public List<ChatClientSession> AvailableChatClients { get; }
    /// <summary>
    /// Gets or sets the selected session value that forms part of the composite chat state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The selected session value exposed by <see cref="CompositeChatClient"/>.</value>
    public ChatClientSession? SelectedSession { get; set; }

    /// <summary>Match chat session names and scheduled provider keys. A legacy model name must identify a single host.</summary>
    internal ChatClientSession? FindSavedProvider(string provider)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(provider))
                return null;
            var named = AvailableChatClients.FirstOrDefault(session => string.Equals(session.Name, provider, StringComparison.OrdinalIgnoreCase));
            if (named is not null)
                return named;
            var matches = AvailableChatClients.Where(session => string.Equals(session.SelectionKey, provider, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(session.ModelName, provider, StringComparison.OrdinalIgnoreCase))
                .Take(2).ToArray();
            return matches.Length == 1 ? matches[0] : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            _logger.LogError("CompositeChatClient.FindSavedProvider failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Gets or sets the locked session name value that forms part of the composite chat state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The locked session name value exposed by <see cref="CompositeChatClient"/>.</value>
    public string? LockedSessionName { get; set; }
    /// <summary>
    /// Gets or sets the forced max output tokens value that forms part of the composite chat state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The forced max output tokens value exposed by <see cref="CompositeChatClient"/>.</value>
    public int? ForcedMaxOutputTokens { get; set; }
    /// <summary>
    /// Gets or sets the forced max prompt characters value that forms part of the composite chat state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The forced max prompt characters value exposed by <see cref="CompositeChatClient"/>.</value>
    public int? ForcedMaxPromptCharacters { get; set; }
    /// <summary>
    /// Gets or sets a value indicating whether suppress bootstrap context applies to the composite chat state.
    /// </summary>
    /// <value>The suppress bootstrap context value exposed by <see cref="CompositeChatClient"/>.</value>
    public bool SuppressBootstrapContext { get; set; }
    /// <summary>
    /// Stores the logger used by <see cref="CompositeChatClient"/> to record operational diagnostics without coupling callers to logging details.
    /// </summary>
    private readonly ILogger _logger;
    /// <summary>
    /// Stores the AI feature report service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IAiFeatureReportService? _featureReportService;
    /// <summary>
    /// Stores the AI context bootstrap service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IAiContextBootstrapService? _bootstrapService;
    /// <summary>
    /// Stores the council knowledge service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly ICouncilKnowledgeService? _knowledgeService;
    /// <summary>
    /// Stores the chat upload workspace service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IChatUploadWorkspaceService? _chatUploadWorkspaces;
    /// <summary>
    /// Stores the prompt config service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IPromptConfigService? _promptConfigService;
    /// <summary>
    /// Stores the variable store service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IVariableStoreService? _variableStoreService;
    /// <summary>
    /// Stores the system variable definition service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly ISystemVariableDefinitionService _systemVariables;
    /// <summary>
    /// Stores the council runtime service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly CouncilRuntimeService _councilRuntime;
    /// <summary>
    /// Stores the council text service dependency used by <see cref="CompositeChatClient"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly CouncilTextService _councilText;
    /// <summary>
    /// Stores circuit-scoped ASCII presentation state so provider prompts can discover whether the shared terminal is open without coupling this client to the browser component.
    /// </summary>
    private readonly IChatAsciiExperienceState _asciiExperience;
    private readonly IChatSessionContext _sessionContext;

    /// <summary>
    /// Initializes a new <see cref="CompositeChatClient"/> instance and captures the dependencies or initial state required by its composite chat workflow.
    /// </summary>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="featureReportService">Ai feature report service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="bootstrapService">Ai context bootstrap service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="knowledgeService">Council knowledge service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="chatUploadWorkspaces">Chat upload workspace service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="promptConfigService">Prompt config service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="variableStoreService">Variable store service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="systemVariables">System variable definition service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="councilRuntime">Council runtime service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="councilText">Council text service dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="asciiExperience">Circuit-scoped ASCII presentation state used to tell providers whether the shared terminal is open and whether optional ASCII fun is enabled.</param>
    /// <param name="chatClients">Chat clients value supplied to the composite chat operation and used when producing its result.</param>
    /// <param name="sessionContext">Supplies the owning Chat when saving a native attachment.</param>
    public CompositeChatClient(
        ILogger logger,
        IAiFeatureReportService? featureReportService,
        IAiContextBootstrapService? bootstrapService,
        ICouncilKnowledgeService? knowledgeService,
        IChatUploadWorkspaceService? chatUploadWorkspaces,
        IPromptConfigService? promptConfigService,
        IVariableStoreService? variableStoreService,
        ISystemVariableDefinitionService systemVariables,
        CouncilRuntimeService councilRuntime,
        CouncilTextService councilText,
        IChatAsciiExperienceState asciiExperience,
        IChatSessionContext sessionContext,
        params ChatClientSession[] chatClients)
    {

        AvailableChatClients = chatClients.ToList();
        SelectedSession = AvailableChatClients.FirstOrDefault(session => !session.RequiresExplicitSelection);
        _logger = logger;
        _featureReportService = featureReportService;
        _bootstrapService = bootstrapService;
        _knowledgeService = knowledgeService;
        _chatUploadWorkspaces = chatUploadWorkspaces;
        _promptConfigService = promptConfigService;
        _variableStoreService = variableStoreService;
        _systemVariables = systemVariables ?? throw new ArgumentNullException(nameof(systemVariables));
        _councilRuntime = councilRuntime ?? throw new ArgumentNullException(nameof(councilRuntime));
        _councilText = councilText ?? throw new ArgumentNullException(nameof(councilText));
        _asciiExperience = asciiExperience ?? throw new ArgumentNullException(nameof(asciiExperience));
        _sessionContext = sessionContext;
    }

    /// <summary>
    /// Retrieves response for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="messages">Chat message dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The chat response produced by the operation.</returns>
    public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = new CancellationToken())
    {
        try
        {

            var selectedSession = ResolveSelectedSession();
            if (selectedSession is null)
                return CreateFailureResponse(UnavailableSessionNotice);

            var enrichedMessages = await AddBootstrapContextOffDispatcherAsync(messages, selectedSession.Client is not CouncilChatClient, cancellationToken).ConfigureAwait(false);
            var resolvedOptions = await ApplyDefaultOptionsAsync(selectedSession, options, cancellationToken).ConfigureAwait(false);
            return await GetResponseAndReportAsync(selectedSession, enrichedMessages, resolvedOptions, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Chat response failed for the selected session.");
            return CreateFailureResponse("The selected AI session could not complete the response. Review LocalGPT application logs and verify the configured provider.");
        }
    }

    /// <summary>
    /// Retrieves streaming response for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="messages">Chat message dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The i async enumerable chat response update produced by the operation.</returns>
    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        CancellationToken cancellationToken = new CancellationToken())
    {
        try
        {

            var selectedSession = ResolveSelectedSession();
            if (selectedSession is null)
                return CreateFailureUpdates(UnavailableSessionNotice);

            return GetStreamingResponseAndReportAsync(selectedSession, messages, options, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Streaming chat could not start for the selected session.");
            return CreateFailureUpdates("The selected AI session could not start streaming. Review LocalGPT application logs and verify the configured provider.");
        }
    }

    /// <summary>
    /// Creates failure response for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="message">Message value supplied to the composite chat operation and used when producing its result.</param>
    /// <returns>The chat response produced by the operation.</returns>
    private ChatResponse CreateFailureResponse(string message) {
    try
    {
        return new(new ChatMessage(ChatRole.Assistant, [new TextContent(message)]));
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(CompositeChatClient)}.{nameof(CreateFailureResponse)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(CompositeChatClient)}.{nameof(CreateFailureResponse)} failed.");
        throw;
    }
}

    /// <summary>
    /// Creates failure updates for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="message">Message value supplied to the composite chat operation and used when producing its result.</param>
    /// <returns>The i async enumerable chat response update produced by the operation.</returns>
    private async IAsyncEnumerable<ChatResponseUpdate> CreateFailureUpdates(string message)
    {
        try
        {
            yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent(message)]);
            await Task.CompletedTask.ConfigureAwait(false);
        }
        finally
        {
            _logger.LogTrace("CompositeChatClient.CreateFailureUpdates enumeration ended.");
        }
    }

    /// <summary>
    /// Determines whether connection refused for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="exception">Exception value supplied to the composite chat operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsConnectionRefused(Exception exception)
    {
    try
    {
            for (Exception? current = exception; current is not null; current = current.InnerException)
            {
                if (current is System.Net.Sockets.SocketException socketException
                    && socketException.SocketErrorCode == System.Net.Sockets.SocketError.ConnectionRefused)
                    return true;
                if (current.Message.Contains("connection refused", StringComparison.OrdinalIgnoreCase)
                    || current.Message.Contains("Verbindung verweigert", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(CompositeChatClient)}.{nameof(IsConnectionRefused)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(CompositeChatClient)}.{nameof(IsConnectionRefused)} failed.");
        throw;
    }
}

    /// <summary>
    /// Releases resources owned by <see cref="CompositeChatClient"/> and leaves the composite chat workflow in a safely disposed state.
    /// </summary>
    public void Dispose()
    {
        try
        {
            for (int i = 0; i < AvailableChatClients.Count; i++)
            {
                try
                {
                    // AvailableChatClients[i].Client.Dispose(); // Retired sessions can still own active Ollama stream enumerators.
                    AvailableChatClients[i].Messages.Clear();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not fully dispose composite chat resources.");
               
                }

            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, $"Error in Dispose {ex.ToString()}");
        }

    }
    /// <summary>
    /// Retrieves service for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="serviceType">Service type value supplied to the composite chat operation and used when producing its result.</param>
    /// <param name="serviceKey">Service key value supplied to the composite chat operation and used when producing its result.</param>
    /// <returns>The object produced by the operation.</returns>
    public object? GetService(Type serviceType, object? serviceKey = null)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(serviceType);
            if (serviceType.IsInstanceOfType(this))
                return this;
            return ResolveSelectedSession()?.Client.GetService(serviceType, serviceKey);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(CompositeChatClient)}.{nameof(GetService)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(CompositeChatClient)}.{nameof(GetService)} failed.");
        throw;
    }
}


    /// <summary>
    /// Applies default options for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="session">The captured provider session for this request.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The chat options produced by the operation.</returns>
    private async Task<ChatOptions> ApplyDefaultOptionsAsync(
        ChatClientSession session, ChatOptions? options,
        CancellationToken cancellationToken)
    {
        try
        {
            options = options?.Clone() ?? new ChatOptions();
            if (session.Reasoning is { } choice)
            {
                options.AdditionalProperties ??= new AdditionalPropertiesDictionary();
                options.AdditionalProperties.TryAdd(OllamaThinkingChoice.Option, choice);
            }
            if (options.MaxOutputTokens.HasValue)
                return options;

            if (ForcedMaxOutputTokens.HasValue)
            {
                options.MaxOutputTokens = ForcedMaxOutputTokens.Value;
                return options;
            }

            if (_variableStoreService is not null)
            {
                try
                {
                    options.MaxOutputTokens = await _variableStoreService
                        .GetAsync<int>(_systemVariables.DefaultMaxOutputTokens.Name, cancellationToken)
                        .ConfigureAwait(false);
                    return options;
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "DefaultMaxOutputTokens could not be read from the system-variable store. The emergency default will be used.");
                }
            }

            options.MaxOutputTokens = _systemVariables.DefaultMaxOutputTokens.DefaultValue;
            return options;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            _logger.LogError("CompositeChatClient.ApplyDefaultOptionsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private const string UnavailableSessionNotice =
        "No request was sent. Refresh the provider list and choose one available model and host.";

    /// <summary>
    /// Resolves the selected session at dispatch, including after a provider refresh.
    /// </summary>
    /// <returns>The chat client session produced by the operation.</returns>
    private ChatClientSession? ResolveSelectedSession()
    {
    try
    {
            if (!string.IsNullOrWhiteSpace(LockedSessionName))
            {
                var matches = AvailableChatClients.Where(session =>
                    session.Name.Equals(LockedSessionName, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
                if (matches.Count == 1)
                {
                    SelectedSession = matches[0];
                    return matches[0];
                }

                _logger.LogWarning("The locked chat session is missing or ambiguous. No provider was selected.");
                return null;
            }

            var selected = SelectedSession;
            return selected is not null && AvailableChatClients.Contains(selected) ? selected : null;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            _logger.LogDebug(__serviceMethodException, $"Service method {nameof(CompositeChatClient)}.{nameof(ResolveSelectedSession)} was canceled.");
        else
            _logger.LogError(__serviceMethodException, $"Service method {nameof(CompositeChatClient)}.{nameof(ResolveSelectedSession)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves response and report for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="session">Session value supplied to the composite chat operation and used when producing its result.</param>
    /// <param name="messages">Chat message dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The chat response produced by the operation.</returns>
    private async Task<ChatResponse> GetResponseAndReportAsync(
        ChatClientSession session,
        IEnumerable<ChatMessage> messages,
        ChatOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            using var browser = session.Client is CouncilChatClient ? null : TakeBrowser(session.Name);
            var replies = browser?.Start(cancellationToken);
            var response = await session.Client.GetResponseAsync(messages, options, cancellationToken).ConfigureAwait(false);
            if (session.Client is not CouncilChatClient)
                await WriteMissingFeatureReportIfNeededAsync(session.Name, response.Text, cancellationToken).ConfigureAwait(false);
            await WriteKnowledgeRequestsIfNeededAsync(session.Name, response.Text, cancellationToken).ConfigureAwait(false);
            if (browser != null && replies != null)
                response.Messages.Add(new ChatMessage(ChatRole.Assistant, await browser.JoinChatAsync(replies, cancellationToken).ConfigureAwait(false)));
            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Chat response and reporting failed for locked session {LockedSessionName} and selected session {SelectedSessionName}.",
                LockedSessionName,
                SelectedSession?.Name);
            return CreateFailureResponse("The AI response could not be completed or post-processed. Review LocalGPT application logs and try again.");
        }
        
    }

    /// <summary>
    /// Retrieves streaming response and report for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="session">Session value supplied to the composite chat operation and used when producing its result.</param>
    /// <param name="messages">Chat message dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The i async enumerable chat response update produced by the operation.</returns>
    private async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAndReportAsync(
        ChatClientSession session,
        IEnumerable<ChatMessage> messages,
        ChatOptions? options,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<ChatMessage>? enrichedMessages = null;
            ChatOptions? resolvedOptions = null;
            string? startupFailure = null;
            try
            {
                enrichedMessages = await AddBootstrapContextOffDispatcherAsync(messages, session.Client is not CouncilChatClient, cancellationToken).ConfigureAwait(false);
                resolvedOptions = await ApplyDefaultOptionsAsync(session, options, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                yield break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not prepare streaming chat for session {SessionName}.", session.Name);
                startupFailure = "The selected AI session could not prepare the streaming request. Review LocalGPT application logs and verify the configured provider.";
            }

            if (startupFailure is not null)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent(startupFailure)]);
                yield break;
            }

            ArgumentNullException.ThrowIfNull(enrichedMessages);
            ArgumentNullException.ThrowIfNull(resolvedOptions);
            using var browser = session.Client is CouncilChatClient ? null : TakeBrowser(session.Name);
            var replies = browser?.Start(cancellationToken);
            var responseText = new StringBuilder();
            var sawProviderStatus = false;
            string? streamFailure = null;
            var updates = session.Client
                .GetStreamingResponseAsync(enrichedMessages, resolvedOptions, cancellationToken)
                .GetAsyncEnumerator(cancellationToken);
            try
            {
                while (true)
                {
                    ChatResponseUpdate update;
                    try
                    {
                        if (!await updates.MoveNextAsync().ConfigureAwait(false))
                            break;
                        update = updates.Current;
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        yield break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Streaming chat failed for session {SessionName}.", session.Name);
                        streamFailure = "The selected AI session stopped streaming unexpectedly. Review LocalGPT application logs and verify the configured provider.";
                        break;
                    }

                    var isProviderStatus = _councilRuntime.IsLocalGptStreamingStatusUpdate(update.Text, _logger);
                    sawProviderStatus |= isProviderStatus;
                    if (!isProviderStatus)
                        responseText.Append(update.Text);
                    yield return update;
                    foreach (var trace in _councilRuntime.BuildUserVisibleProviderTrace(update, _logger))
                    {
                        responseText.Append(trace);
                        yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent(trace)]);
                    }
                }
            }
            finally
            {
                try
                {
                    await updates.DisposeAsync().ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    _logger.LogDebug("Streaming enumerator disposal completed during requested cancellation for session {SessionName}.", session.Name);
                }
                catch (ObjectDisposedException)
                {
                    _logger.LogDebug("Streaming enumerator for session {SessionName} was already disposed during teardown.", session.Name);
                }
            }

            if (streamFailure is not null && responseText.Length == 0 && !cancellationToken.IsCancellationRequested)
            {
                _logger.LogInformation("Retrying streaming chat once for session {SessionName} because the first attempt produced no output.", session.Name);
                yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent("The provider did not answer. LocalGPT is retrying once…")]);
                await Task.Delay(TimeSpan.FromMilliseconds(750), cancellationToken).ConfigureAwait(false);
                streamFailure = null;
                var retryUpdates = session.Client
                    .GetStreamingResponseAsync(enrichedMessages, resolvedOptions, cancellationToken)
                    .GetAsyncEnumerator(cancellationToken);
                try
                {
                    while (true)
                    {
                        ChatResponseUpdate update;
                        try
                        {
                            if (!await retryUpdates.MoveNextAsync().ConfigureAwait(false))
                                break;
                            update = retryUpdates.Current;
                        }
                        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                        {
                            yield break;
                        }
                        catch (Exception retryException)
                        {
                            _logger.LogError(retryException, "Streaming retry failed for session {SessionName}.", session.Name);
                            streamFailure = IsConnectionRefused(retryException)
                                ? "The selected local AI provider is not running or refused the connection. Start Ollama/LM Studio, then refresh models and retry."
                                : "The selected AI session failed twice. Review LocalGPT application logs and the provider health settings.";
                            break;
                        }

                        var isProviderStatus = _councilRuntime.IsLocalGptStreamingStatusUpdate(update.Text, _logger);
                        sawProviderStatus |= isProviderStatus;
                        if (!isProviderStatus)
                            responseText.Append(update.Text);
                        yield return update;
                        foreach (var trace in _councilRuntime.BuildUserVisibleProviderTrace(update, _logger))
                        {
                            responseText.Append(trace);
                            yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent(trace)]);
                        }
                    }
                }
                finally
                {
                    try
                    {
                        await retryUpdates.DisposeAsync().ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                    {
                        _logger.LogDebug("Retry streaming enumerator disposal completed during requested cancellation for session {SessionName}.", session.Name);
                    }
                    catch (ObjectDisposedException)
                    {
                        _logger.LogDebug("Retry streaming enumerator for session {SessionName} was already disposed during teardown.", session.Name);
                    }
                }
            }

            if (streamFailure is not null)
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent(streamFailure)]);
                yield break;
            }
            if (cancellationToken.IsCancellationRequested)
                yield break;

            var text = responseText.ToString();
            if (sawProviderStatus && string.IsNullOrWhiteSpace(text))
            {
                yield return new ChatResponseUpdate(ChatRole.Assistant, [new TextContent("The provider closed the stream without returning an answer.")]);
                yield break;
            }
            try
            {
                if (session.Client is not CouncilChatClient)
                    await WriteMissingFeatureReportIfNeededAsync(session.Name, text, cancellationToken).ConfigureAwait(false);
                await WriteKnowledgeRequestsIfNeededAsync(session.Name, text, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            if (browser != null && replies != null && !cancellationToken.IsCancellationRequested)
                yield return new ChatResponseUpdate(ChatRole.Assistant,
                    [new TextContent(await browser.JoinChatAsync(replies, cancellationToken).ConfigureAwait(false))]);
        }
        finally
        {
            _logger.LogTrace("CompositeChatClient.GetStreamingResponseAndReportAsync enumeration ended.");
        }
    }

    /// <summary>
    /// Writes missing feature report if needed for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="source">Source value supplied to the composite chat operation and used when producing its result.</param>
    /// <param name="responseText">Response text value supplied to the composite chat operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task WriteMissingFeatureReportIfNeededAsync(string source, string responseText, CancellationToken cancellationToken)
    {
        try
        {
            if (_featureReportService is null)
                return;

            var path = await _featureReportService.WriteIfMissingFeatureReportAsync(source, responseText, cancellationToken).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(path))
                _logger.LogInformation("AI missing feature report written: {Path}", path);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not process a missing-feature report for source {Source}.", source);
        }

    }

    /// <summary>
    /// Writes knowledge requests if needed for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="source">Source value supplied to the composite chat operation and used when producing its result.</param>
    /// <param name="responseText">Response text value supplied to the composite chat operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task WriteKnowledgeRequestsIfNeededAsync(string source, string responseText, CancellationToken cancellationToken)
    {
        try
        {
            if (_knowledgeService is null || string.IsNullOrWhiteSpace(responseText))
                return;

            foreach (var entry in _councilText.ParseKnowledgeRequests(source, responseText, _logger) ?? new List<CouncilKnowledgeEntry>())
            {
                var saved = await _knowledgeService.SaveEntryAsync(entry, cancellationToken).ConfigureAwait(false);
                _logger.LogInformation("AI requested unapproved knowledge entry {KnowledgeEntryId} from {Source}.", saved.Id, source);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not process knowledge requests for source {Source}.", source);
        }
    }




    /// <summary>
    /// Runs <see cref="AddBootstrapContextAsync"/> on the thread pool so the Blazor renderer dispatcher stays free while a chat or Council request is prepared.
    /// </summary>
    /// <remarks>
    /// The enrichment reads SQLite (memory, knowledge, prompts, application logs), can extract and hash uploaded archives,
    /// and recursively scans build output for debug symbols. Microsoft.Data.Sqlite and several file APIs complete their
    /// "async" methods synchronously, so awaiting the enrichment directly executes it on the dispatcher that invoked the
    /// chat client. While the dispatcher is blocked, ASP.NET Core cannot claim pending .NET-to-JS streams within their
    /// 10-second window (CircuitHost.TryClaimPendingStream) and terminates the circuit before any Council run starts.
    /// The work stays awaited and cancellation-aware; only its starting thread changes.
    /// </remarks>
    /// <param name="messages">Chat message dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The enriched message collection produced by <see cref="AddBootstrapContextAsync"/>.</returns>
    /// <param name="singleChat">Whether the pinned route targets a single model.</param>
    private Task<IReadOnlyList<ChatMessage>> AddBootstrapContextOffDispatcherAsync(IEnumerable<ChatMessage> messages, bool singleChat, CancellationToken cancellationToken)
    {
        try
        {
            // Materialize on the caller's thread: the source enumerable may belong to the DevExpress chat control.
            var messageSnapshot = messages.ToList();
            var conversationId = _sessionContext.ConversationId;
            var outgoingUploads = _sessionContext.TakeOutgoingUploads(conversationId);
            return Task.Run(() => AddBootstrapContextAsync(messageSnapshot, conversationId, outgoingUploads, singleChat, cancellationToken), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not schedule chat request enrichment off the renderer dispatcher.");
            throw;
        }
    }

    /// <summary>Retains the original turn shape across local guidance injection and prompt budgeting, in memory only.</summary>
    /// <param name="messages">Bounded messages delivered to the selected client.</param>
    /// <param name="singleUserText">Original text only for one plain user turn without attachments.</param>
    internal sealed class PreparedHistory(IReadOnlyList<ChatMessage> messages, string? singleUserText)
        : System.Collections.ObjectModel.ReadOnlyCollection<ChatMessage>(messages.ToArray())
    {
        /// <summary>Checks that budgeting preserved the complete turn and only local system guidance precedes it.</summary>
        internal bool HasIntactUserTurn =>
            singleUserText is not null && Count > 0 &&
            this[^1] is { Role: var role, Contents: [TextContent text] } && role == ChatRole.User &&
            text.Text == singleUserText && this.Take(Count - 1).All(message => message.Role == ChatRole.System);
    }

    /// <summary>
    /// Adds bootstrap context for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="messages">Chat message dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    /// <param name="conversationId">Owning Chat captured before leaving the renderer dispatcher.</param>
    /// <param name="outgoingUploads">Native attachment metadata captured from the composer.</param>
    /// <param name="singleChat">Whether to include text attachment evidence on user turns.</param>
    private async Task<IReadOnlyList<ChatMessage>> AddBootstrapContextAsync(IEnumerable<ChatMessage> messages, Guid? conversationId, IReadOnlyList<ChatUploadWorkspaceInputFile> outgoingUploads, bool singleChat, CancellationToken cancellationToken)
    {
        try
        {
            var messageList = messages.ToList();
            // After budgeting, a longer conversation can look identical to a fresh user turn.
            var originalText = outgoingUploads.Count == 0 &&
                messageList is [{ Role: var role, Contents: [TextContent text] }] && role == ChatRole.User
                ? text.Text : null;
            var uploadWorkspacePrompt = await SaveUploadedMessageContentAsync(messageList, conversationId, outgoingUploads, cancellationToken).ConfigureAwait(false);
            if (singleChat)
                _councilText.PrepareChatTextAttachments(messageList, outgoingUploads, ForcedMaxPromptCharacters, _logger, cancellationToken);

            var runtimeDecisionPolicy = _promptConfigService is null
                ? string.Empty
                : await _promptConfigService
                    .GetPromptAsync("RuntimeDecisionPolicy", cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

            var codeGenerationPolicy = _promptConfigService is null
                ? string.Empty
                : await _promptConfigService.GetPromptAsync("CodeGenerationChangeReviewPolicy", cancellationToken: cancellationToken).ConfigureAwait(false);
            var learningRoundPolicy = _promptConfigService is null
                ? string.Empty
                : await _promptConfigService.GetPromptAsync("LearningRoundPolicy", cancellationToken: cancellationToken).ConfigureAwait(false);
            var codeGenerationRoutingPolicy = _promptConfigService is null
                ? string.Empty
                : await _promptConfigService.GetPromptAsync("CodeGenerationFunctionRoutingPolicy", cancellationToken: cancellationToken).ConfigureAwait(false);

            var systemMessages = new List<ChatMessage>();
            _councilText.AddOptionalSystemMessage(systemMessages, _asciiExperience.BuildModelGuidance(), _logger);
            _councilText.AddOptionalSystemMessage(systemMessages, runtimeDecisionPolicy, _logger);
            _councilText.AddOptionalSystemMessage(systemMessages, codeGenerationPolicy, _logger);
            _councilText.AddOptionalSystemMessage(systemMessages, learningRoundPolicy, _logger);
            _councilText.AddOptionalSystemMessage(systemMessages, codeGenerationRoutingPolicy, _logger);
            if (!SuppressBootstrapContext && _bootstrapService is not null)
            {
                var bootstrapPrompt = await _bootstrapService.BuildBootstrapPromptAsync(cancellationToken, includeRecentWorkspaces: conversationId is null).ConfigureAwait(false);
                if (!string.IsNullOrWhiteSpace(bootstrapPrompt))
                    systemMessages.Add(new ChatMessage(ChatRole.System, bootstrapPrompt));
            }

            _councilText.AddOptionalSystemMessage(systemMessages, uploadWorkspacePrompt, _logger);
            var bounded = _councilRuntime.LimitPromptSize([.. systemMessages, .. messageList], _logger, ForcedMaxPromptCharacters);
            return new PreparedHistory(bounded, string.IsNullOrWhiteSpace(uploadWorkspacePrompt) ? originalText : null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not add bootstrap context to the chat request.");
            return new PreparedHistory(messages.ToList(), null);
        }
       
    }


    /// <summary>
    /// Persists uploaded message content for <see cref="CompositeChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding composite chat workflow.
    /// </summary>
    /// <param name="messages">Chat message dependency used by the composite chat workflow to provide the corresponding application capability.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    /// <param name="conversationId">Owning Chat for the native attachment.</param>
    /// <param name="outgoingUploads">Native attachment metadata captured from the composer.</param>
    private async Task<string> SaveUploadedMessageContentAsync(
        IReadOnlyList<ChatMessage> messages,
        Guid? conversationId,
        IReadOnlyList<ChatUploadWorkspaceInputFile> outgoingUploads,
        CancellationToken cancellationToken)
    {
        try
        {
            if (_chatUploadWorkspaces is null)
                return string.Empty;

            var latestUserMessage = messages.LastOrDefault(message => message.Role == ChatRole.User);
            if (latestUserMessage is null)
                return string.Empty;

            var files = _councilText.ExtractUploadFiles(latestUserMessage, _logger);
            ArgumentNullException.ThrowIfNull(files);
            var fileList = files.ToList();
            if (fileList.Count == 0)
                return string.Empty;

            // DxAIChat can drop the filename when translating its upload to DataContent.
            // Match the bytes before applying metadata captured for this submission.
            if (outgoingUploads.Count > 0)
            {
                var unmatchedUploads = outgoingUploads.ToList();
                for (var index = 0; index < fileList.Count; index++)
                {
                    var file = fileList[index];
                    var originalIndex = unmatchedUploads.FindIndex(upload => upload.Data.Span.SequenceEqual(file.Data.Span));
                    if (originalIndex < 0)
                        continue;

                    var original = unmatchedUploads[originalIndex];
                    fileList[index] = file with
                    {
                        Name = original.Name,
                        ContentType = string.IsNullOrWhiteSpace(original.ContentType) ? file.ContentType : original.ContentType
                    };
                    unmatchedUploads.RemoveAt(originalIndex);
                }
            }

            try
            {
                var result = await _chatUploadWorkspaces.CreateWorkspaceAsync(
                    latestUserMessage.Text ?? string.Empty,
                    fileList,
                    cancellationToken,
                    conversationId).ConfigureAwait(false);
                _logger.LogInformation(
                    "Created DXAiChat native attachment workspace {WorkspaceName} with {FileCount} files.",
                    result.WorkspaceName,
                    result.FileCount);

                return _councilText.BuildUploadWorkspaceSystemPrompt(result, _logger);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not create DXAiChat native attachment workspace.");
                return "LocalGPT upload workspace creation failed. Tell the user the uploaded files could not be saved, then continue only with the visible prompt.";
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not persist uploaded chat-message content.");
            return string.Empty;
        }
    }
    
}
