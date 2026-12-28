using System.Net.Http;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.Web.Virtualization;
using Microsoft.JSInterop;
using static Microsoft.AspNetCore.Components.Web.RenderMode;
using LocalGPT;
using LocalGPT.Components;
using LocalGPT.Components.Layout;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using DevExpress.Blazor;
using DevExpress.Blazor.Office;
using DevExpress.Blazor.RichEdit;
using DevExpress.Blazor.PivotTable;
using LocalGPT.Interfaces;
using Microsoft.Extensions.Options;
using DevExpress.AIIntegration.Blazor.Chat;
using Microsoft.Extensions.AI;
using Markdig;
using System.Dynamic;
using System.Globalization;
using LocalGPT.Components.Shared;
using Microsoft.AspNetCore.Components;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.WebUtilities;

namespace LocalGPT.Components.Pages
{
    /// <summary>
    /// Renders the chat Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
    /// </summary>
    public partial class Chat
    {
    /// <summary>
    /// Performs rebuild dynamic sessions for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    private void RebuildDynamicSessions()
    {
        try
        {
            if (ChatClientProvider is null)
                return;

            // Until the owner picks a provider in this circuit, prefer the one remembered from the last visit.
            var previousSelection = !hasUserSelectedSession && !string.IsNullOrWhiteSpace(rememberedProviderSessionName)
                ? rememberedProviderSessionName
                : ChatClientProvider.SelectedSession?.Name;
            var previousMessages = ChatClientProvider.AvailableChatClients
                .Where(filter => CouncilRuntime.IsDynamicSession(filter, Logger) ?? new())
                .ToDictionary(session => session.Name, session => session.Messages.ToList(), StringComparer.OrdinalIgnoreCase);

            foreach (var session in ChatClientProvider.AvailableChatClients.Where(filter => CouncilRuntime.IsDynamicSession(filter, Logger) ?? new()).ToList())
            {
                ChatClientProvider.AvailableChatClients.Remove(session);
                // session.Client.Dispose(); // Session-list refresh must not destroy a streaming Ollama transport.
            }

            foreach (var candidate in OllamaCandidates.Where(candidate => candidate.IsInstalled))
            {
                var needsOllamaRuntimeOverride = candidate.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
                    && ShouldAddRuntimeProfileSession();
                if (HasConfiguredSessionForModel(candidate) && !needsOllamaRuntimeOverride)
                    continue;

                var reference = candidate.ToReference();
                var client = ProviderModels.CreateChatClient(
                    reference,
                    keepAlive: "0s",
                    maxContextTokens: ResolveCouncilContextTokens(),
                    timeout: TimeSpan.FromMinutes(30),
                    ollamaNumGpu: candidate.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase)
                        ? ResolveOllamaNumGpu()
                        : null);
                var session = new ChatClientSession(Logger,
                    client,
                    CouncilRuntime.BuildDynamicSessionName(candidate, Logger),
                    candidate.Provider,
                    candidate.ModelName,
                    candidate.Endpoint);

                if (previousMessages.TryGetValue(session.Name, out var messages))
                    session.Messages.AddRange(messages);

                ChatClientProvider.AvailableChatClients.Add(session);
            }

            EnsureDiagnosticOllamaSession(previousMessages);

            var councilSession = new ChatClientSession(Logger,
                new CouncilChatClient(ServiceScopeFactory, CreateCouncilRequest, Logger, CouncilRuntime, CouncilText, Catalog, CouncilLiveSessions, CouncilRunConfigurations, ResolveCouncilDownloadUrl),
                Catalog.CouncilSessionName, "LocalGPT", "AI Council", Program.BaseUrl);
            if (previousMessages.TryGetValue(councilSession.Name, out var councilMessages))
                councilSession.Messages.AddRange(councilMessages);
            ChatClientProvider.AvailableChatClients.Add(councilSession);

            if (AutoStartCouncilStarter || !string.IsNullOrWhiteSpace(RequestedCouncilStarterKey))
            {
                ChatClientProvider.LockedSessionName = null;
                ChatClientProvider.SelectedSession = councilSession;
            }
            else if (!string.IsNullOrWhiteSpace(DiagnosticRequestedSessionName))
                BindDiagnosticSession(DiagnosticRequestedSessionName);
            else
                RestoreProviderSession(previousSelection);

            // A Council restore requested during startup (rejoin link, reconnect) waits for the Council session; it exists now.
            SchedulePendingCouncilChatRestore();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    private void RestoreProviderSession(string? previousSelection)
    {
        try
        {
            var provider = ChatClientProvider!;
            if (pendingSavedProvider is { } savedProvider && ActiveConversationId is not null
                && RejoinCouncilRunId is null && AttachedLiveCouncilRunId is null
                && provider.FindSavedProvider(savedProvider) is { } restored)
            {
                pendingSavedProvider = null;
                restored.Messages.Clear();
                restored.Messages.AddRange(canonicalConversationMessages);
                provider.SelectedSession = restored;
                memoryStatus = $"Restored saved chat with {restored.Name}.";
                return;
            }
            var preserved = provider.AvailableChatClients.FirstOrDefault(session =>
                session.Name.Equals(previousSelection, StringComparison.OrdinalIgnoreCase));
            if (hasUserSelectedSession && provider.SelectedSession is { } current)
            {
                // Retain the transcript during a discovery outage. Dispatch rejects detached sessions.
                if (preserved is not null && preserved.SelectionKey.Equals(current.SelectionKey, StringComparison.OrdinalIgnoreCase))
                {
                    if (!ReferenceEquals(current, preserved) && preserved.Messages.Count == 0)
                        preserved.Messages.AddRange(current.Messages);
                    provider.SelectedSession = preserved;
                }
                else
                    modelSelectionNotice = "The selected host is unavailable. Refresh providers or select another host to continue.";
                return;
            }

            var unavailable = IsUnavailableConfiguredOllamaSession(preserved);
            provider.SelectedSession = unavailable || preserved is null ? SelectReachableFallbackSession() : preserved;
            if (unavailable && provider.SelectedSession is not null)
            {
                modelSelectionNotice = $"The previously selected Ollama model is configured but not reachable. LocalGPT selected {provider.SelectedSession.Name} instead.";
                Logger.LogWarning("The previously configured Ollama session was unavailable during startup. Selected a fallback session.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.RestoreProviderSession failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }


    /// <summary>
    /// Determines whether unavailable configured Ollama session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="session">Session value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsUnavailableConfiguredOllamaSession(ChatClientSession? session)
    {
        try
        {
            if (session is null || !CouncilText.ContainsText(session.Provider, "Ollama"))
                return false;

            var resolved = new ProviderModelIdentity().ResolveEquivalentCandidate(session.SelectionKey, OllamaCandidates, out _);
            return resolved is null || !resolved.IsInstalled;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not determine whether the configured Ollama session is reachable.");
            return false;
        }
    }

    /// <summary>
    /// Performs select reachable fallback session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>The chat client session produced by the operation.</returns>
    private ChatClientSession? SelectReachableFallbackSession()
    {
        try
        {
            if (ChatClientProvider is null)
                return null;

            var defaults = ChatClientProvider.AvailableChatClients.Where(session => !session.RequiresExplicitSelection);
            return defaults.FirstOrDefault(session =>
                       CouncilText.StartsWithText(session.Name, Catalog.DetectedOllamaSessionPrefix))
                   ?? defaults.FirstOrDefault(session =>
                       !CouncilText.StartsWithText(session.Name, "Ollama — ") &&
                       !session.Name.Equals(Catalog.CouncilSessionName, StringComparison.OrdinalIgnoreCase))
                   ?? defaults.FirstOrDefault(session =>
                       session.Name.Equals(Catalog.CouncilSessionName, StringComparison.OrdinalIgnoreCase))
                   ?? defaults.FirstOrDefault();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not select a reachable fallback AI session.");
            return ChatClientProvider?.AvailableChatClients.FirstOrDefault(session => !session.RequiresExplicitSelection);
        }
    }

    /// <summary>
    /// Ensures diagnostic Ollama session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="previousMessages">Blazor chat message dependency used by the chat workflow to provide the corresponding application capability.</param>
    private void EnsureDiagnosticOllamaSession(IReadOnlyDictionary<string, List<BlazorChatMessage>> previousMessages)
    {
        try
        {
            if (ChatClientProvider is null ||
            string.IsNullOrWhiteSpace(DiagnosticRequestedSessionName) ||
            DiagnosticRequestedSessionName.Equals("council", StringComparison.OrdinalIgnoreCase) ||
            FindRequestedDiagnosticSession(DiagnosticRequestedSessionName) is not null)
            {
                return;
            }

            // A diagnostic URL must not introduce a new host or pick the first discovered provider.
            var identity = new ProviderModelIdentity();
            var endpoint = identity.NormalizeEndpoint(DiagnosticOllamaEndpoint);
            if (endpoint.Length == 0 || identity.LooksProviderQualified(DiagnosticRequestedSessionName) ||
                diagnosticSelectionKey is not null ||
                (!endpoint.Equals(identity.NormalizeEndpoint(OllamaEndpoint), StringComparison.Ordinal) &&
                 !OllamaCandidates.Any(candidate =>
                    candidate.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase) &&
                    candidate.IsConfigured && endpoint.Equals(identity.NormalizeEndpoint(candidate.Endpoint), StringComparison.Ordinal))))
                return;

            var session = new ChatClientSession(Logger,
                new OllamaThinkingChatClient(
                    new OllamaCoreOptions { Uri = endpoint, ModelName = DiagnosticRequestedSessionName },
                    Logger,
                    CouncilRuntime,
                    keepAlive: "0s",
                        contextLength: ResolveCouncilContextTokens(),
                        timeout: TimeSpan.FromMinutes(30),
                        numGpu: ResolveOllamaNumGpu(),
                        formatterFactory: ChatResponseFormatterFactory,
                        protocolResolver: ChatProtocolResolver,
                        promptConfigService: PromptConfigService,
                        functionRegistry: DxAiFunctionRegistry,
                        functionCatalog: DxAiFunctionCatalog,
                        sessionContext: SessionContext, toolScopes: ToolScopes),
                $"{Catalog.DetectedOllamaSessionPrefix}{DiagnosticRequestedSessionName} @ {CouncilText.TrimEndpoint(endpoint, Logger)}", "Ollama", DiagnosticRequestedSessionName, endpoint);

            if (previousMessages.TryGetValue(session.Name, out var messages))
                session.Messages.AddRange(messages);

            ChatClientProvider.AvailableChatClients.Add(session);
            modelStatus = $"Diagnostic Ollama session created for {DiagnosticRequestedSessionName} at {endpoint}.";
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    /// <summary>
    /// Creates council request for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>The multi model council request produced by the operation.</returns>
    private MultiModelCouncilRequest CreateCouncilRequest()
    {
        try
        {
            // Do not create a fresh Council request on behalf of a disposed chat circuit.
            if (isDisposed || componentLifetimeToken.IsCancellationRequested)
                throw new OperationCanceledException(componentLifetimeToken);
            EnsureRequiredAsciiSurfaceState();
            if (showGameConsole)
            {
                // A Council request factory can run outside the Blazor renderer. Updating the
                // popup flag alone does not render the required game until the user clicks it.
                TaskRunner.Run(nameof(Chat), "OpenRequiredAsciiCouncilSurface", async cancellationToken =>
                {
                    if (cancellationToken.IsCancellationRequested || isDisposed)
                        return;
                    await InvokeAsync(() =>
                    {
                        if (!isDisposed)
                            StateHasChanged();
                    }).ConfigureAwait(false);
                }, componentLifetimeToken);
            }
            SavePreparationConfiguration();
            var selectedModels = DiagnosticCouncilModelNames.Count > 0
            ? DiagnosticCouncilModelNames
            : SelectedCouncilModelNames;
            var identity = new ProviderModelIdentity();
            var selectedProviderModels = selectedModels
                .Select(value => identity.ResolveEquivalentCandidate(value, OllamaCandidates, out _))
                .Where(candidate => candidate is not null)
                .Select(candidate => candidate!.ToReference())
                .GroupBy(model => model.SelectionKey, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
            var selectedEndpoint = selectedProviderModels
                .FirstOrDefault(model => model.ProviderKind.Equals(ProviderModelKinds.Ollama, StringComparison.OrdinalIgnoreCase))
                ?.Endpoint;

            ActiveConversationId ??= Guid.NewGuid();
            SessionContext.SetConversation(ActiveConversationId);

            var request = new MultiModelCouncilRequest
            {
                ChatSession = SessionContext.Snapshot(),
                ModelNames = (CouncilRuntime.OrderCouncilModelsForLoad(selectedModels, Logger) ?? new List<string>()).ToList(),
                ModelSelections = selectedProviderModels,
                UnavailableModelSelections = (DiagnosticCouncilModelNames.Count > 0
                    ? DiagnosticCouncilModelNames
                        .Where(value => new ProviderModelIdentity().LooksProviderQualified(value))
                        .Where(value => !selectedProviderModels.Any(model => model.SelectionKey.Equals(value, StringComparison.OrdinalIgnoreCase)))
                        .Where(value => !IsSelectionEndpointStillConfigured(value))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList()
                    : BlockingUnavailableCouncilSelections.ToList()),
                BaseUri = selectedEndpoint,
                MaxRounds = Math.Clamp(CouncilCritiqueRounds, 0, 3),
                KeyaccountReviewEnabled = KeyaccountReviewEnabled,
                KeyaccountContinuationLimit = Math.Clamp(KeyaccountContinuationRounds, 0, 100),
                KeyaccountExpectedArtifacts = Math.Clamp(KeyaccountExpectedArtifacts, 0, 100000),
                ChatFileFormats = requestedFiles.ToArray(),
                MaxOutputTokens = ResolveCouncilOutputTokens(),
                MaxParallelModels = Math.Max(1, CouncilMaxParallelModels),
                AllowParallelHardwareRoads = CouncilAllowParallelHardwareRoads,
                ResourceLoadPercent = Math.Clamp((int)Math.Round(CouncilResourceLoadPercent / 5d) * 5, 0, 100),
                ModelRoutes = CreateProviderQualifiedCouncilRoutes(),
                MaxContextTokens = ResolveCouncilContextTokens(),
                ModelTimeoutSeconds = Math.Clamp(CouncilModelTimeoutSeconds, 30, 1800),
                OllamaKeepAlive = "0s",
                OllamaNumGpu = ResolveOllamaNumGpu(),
                IncludeMemory = IncludeCouncilMemory,
                SaveToMemory = true,
                GenerateImplementationArtifact = GenerateCouncilArtifacts,
                Title = $"DXAiChat AI Council · {CouncilTeams.FirstOrDefault(team => team.Key == SelectedCouncilTeamKey)?.DisplayName ?? SelectedCouncilTeamKey}",
                UseOrganicCouncilWorkflow = true,
                CouncilTeamKey = SelectedCouncilTeamKey,
                PreserveSelectedTeam = CouncilTeamExplicitlySelected,
                ModelPresetId = SelectedModelPreset?.Id,
                HardwarePerformancePresetId = SelectedHardwarePerformancePreset?.Id,
                ProjectId = SessionContext.ProjectId,
                CreateProjectForRun = CreateProjectPerCouncilRun
            };

            var runtimeConfiguration = CouncilRunConfigurations.Ensure(request, request.ModelNames);
            ApplyCouncilRunConfigurationSnapshot(runtimeConfiguration);
            AttachedLiveCouncilRunId = request.RunId;
            RejoinCouncilRunId = request.RunId;
            SelectedCouncilRunId = request.RunId;
            ownsLiveCouncilStream = true;
            request.BrowserAssignment = ChatClientProvider?.TakeBrowser(Catalog.CouncilSessionName);
            return request;
        }
        catch (OperationCanceledException ex) when (isDisposed || componentLifetimeToken.IsCancellationRequested)
        {
            Logger.LogDebug(ex, "Council request preparation was canceled because the Chat circuit ended; no Council run was started.");
            throw;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Operation {Operation} failed; request and generated payloads were omitted from logs.", "Exception");
            if (!isDisposed)
                Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            // A fabricated empty request can silently select another team or model pool.
            // CouncilChatClient handles a failed request factory without starting a run.
            throw;
        }

    }

    /// <summary>
    /// Parses model routes for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="json">Json value supplied to the chat operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<OneWireCouncilModelRoute> ParseModelRoutes(string? json)
    {
        try
        {
            Logger.LogDebug("Component method Chat.ProviderRuntime.ParseModelRoutes completed.");
            if (string.IsNullOrWhiteSpace(json))
                return [];
            try
            {
                return JsonSerializer.Deserialize<List<OneWireCouncilModelRoute>>(json) ?? [];
            }
            catch (JsonException)
            {
                return [];
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.ParseModelRoutes failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Resolves council download URL for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="downloadUrl">Download url value supplied to the chat operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveCouncilDownloadUrl(string downloadUrl)
    {
        try
        {
            return NavigationManager.ToAbsoluteUri(downloadUrl).ToString();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            return downloadUrl;
        }
    }

    /// <summary>
    /// Applies diagnostic query options for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="selectSession">Value indicating whether select session should apply to this operation.</param>
    private void ApplyDiagnosticQueryOptions(bool selectSession)
    {
        try
        {
            if (ChatClientProvider is null)
                return;

            var query = QueryHelpers.ParseQuery(NavigationManager.ToAbsoluteUri(NavigationManager.Uri).Query);
            if (query.TryGetValue("diagCouncilMaxOutputTokens", out var maxTokens) &&
                int.TryParse(maxTokens.ToString(), out var parsedMaxTokens))
            {
                CouncilMaxOutputTokens = Math.Clamp(parsedMaxTokens, Catalog.MinCouncilOutputTokens, Catalog.MaxCouncilOutputTokens);
            }

            if (query.TryGetValue("diagCouncilMaxContextTokens", out var maxContext) &&
                int.TryParse(maxContext.ToString(), out var parsedMaxContext))
            {
                CouncilMaxContextTokens = Math.Clamp(parsedMaxContext, Catalog.MinCouncilContextTokens, Catalog.MaxCouncilContextTokens);
            }

            if (query.TryGetValue("diagMaxOutputTokens", out var maxOutputTokens) &&
                int.TryParse(maxOutputTokens.ToString(), out var parsedMaxOutputTokens))
            {
                ChatClientProvider.ForcedMaxOutputTokens = Math.Clamp(parsedMaxOutputTokens, 64, 262144);
            }

            if (query.TryGetValue("diagMaxPromptCharacters", out var maxPromptCharacters) &&
                int.TryParse(maxPromptCharacters.ToString(), out var parsedMaxPromptCharacters))
            {
                ChatClientProvider.ForcedMaxPromptCharacters = Math.Clamp(parsedMaxPromptCharacters, 512, 1_000_000);
            }

            if (query.TryGetValue("diagSkipBootstrap", out var skipBootstrap) &&
                bool.TryParse(skipBootstrap.ToString(), out var parsedSkipBootstrap))
            {
                ChatClientProvider.SuppressBootstrapContext = parsedSkipBootstrap;
            }

            if (query.TryGetValue("diagOllamaMode", out var ollamaMode))
            {
                var mode = ollamaMode.ToString();
                if (CouncilRuntime.TryIsSupportedOllamaMode(mode, Logger) ?? false)
                    OllamaAccelerationMode = mode;
            }

            if (query.TryGetValue("diagGpuLayers", out var gpuLayers) &&
                int.TryParse(gpuLayers.ToString(), out var parsedGpuLayers))
            {
                LimitedGpuLayers = Math.Clamp(parsedGpuLayers, 1, 99);
            }

            if (query.TryGetValue("diagCpuOnly", out var cpuOnly) &&
                bool.TryParse(cpuOnly.ToString(), out var parsedCpuOnly))
            {
                OllamaAccelerationMode = parsedCpuOnly ? Catalog.OllamaModeSafeCpu : Catalog.OllamaModeAutoGpu;
            }

            if (query.TryGetValue("diagCouncilIncludeMemory", out var includeMemory) &&
                bool.TryParse(includeMemory.ToString(), out var parsedIncludeMemory))
            {
                IncludeCouncilMemory = parsedIncludeMemory;
            }

            // Artifact generation is never changed from a URL; it keeps the chat configuration value
            // (on by default, opt-out in the chat UI).

            if (query.TryGetValue("diagCouncilModels", out var councilModels))
            {
                DiagnosticCouncilModelNames = CouncilText.ParseModelNames(councilModels.ToString(), Logger).ToList();
                SelectedCouncilModelNames = DiagnosticCouncilModelNames.ToList();
            }

            if (query.TryGetValue("diagFreshChat", out var freshChat) &&
                bool.TryParse(freshChat.ToString(), out var parsedFreshChat))
            {
                UseFreshDiagnosticChat = parsedFreshChat;
                if (parsedFreshChat)
                    AutoLoadLatestConversation = false;
            }

            if (query.TryGetValue("diagSession", out var sessionValue))
            {
                if (!string.Equals(DiagnosticRequestedSessionName, sessionValue.ToString(), StringComparison.OrdinalIgnoreCase))
                    diagnosticSelectionKey = null;
                DiagnosticRequestedSessionName = sessionValue.ToString();
            }

            if (query.TryGetValue("diagOllamaEndpoint", out var endpointValue))
            {
                var endpoint = endpointValue.ToString();
                if (!string.IsNullOrWhiteSpace(endpoint))
                {
                    if (!string.Equals(DiagnosticOllamaEndpoint, endpoint.TrimEnd('/'), StringComparison.Ordinal))
                        diagnosticSelectionKey = null;
                    DiagnosticOllamaEndpoint = endpoint.TrimEnd('/');
                }
            }

            if (!selectSession || string.IsNullOrWhiteSpace(DiagnosticRequestedSessionName))
                return;

            BindDiagnosticSession(DiagnosticRequestedSessionName);

            if (DiagnosticCouncilModelNames.Count > 0)
                modelStatus = $"Diagnostic council model override: {CouncilText.FormatInlineNameList(DiagnosticCouncilModelNames)}. LocalGPT will not auto-select a different council member for this run.";
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    // Once a short name resolves, keep that host even if only a different host remains after refresh.
    private string? diagnosticSelectionKey;

    private void BindDiagnosticSession(string requestedSession)
    {
        try
        {
            var selected = FindRequestedDiagnosticSession(requestedSession);
            var provider = ChatClientProvider!;
            provider.SelectedSession = selected;
            provider.LockedSessionName = selected?.Name;
            if (selected is null)
            {
                modelSelectionNotice = "The diagnostic model and host are unavailable or ambiguous. Select an exact route.";
                modelStatus = modelSelectionNotice;
                return;
            }
            diagnosticSelectionKey = selected.SelectionKey;
            modelStatus = $"Diagnostic session locked to {selected.Name}.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.BindDiagnosticSession failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private ChatClientSession? FindRequestedDiagnosticSession(string requestedSession)
    {
        try
        {
            var identity = new ProviderModelIdentity();
            var endpoint = identity.NormalizeEndpoint(DiagnosticOllamaEndpoint);
            var matches = ModelsList.Where(session =>
            {
                if (requestedSession.Equals("council", StringComparison.OrdinalIgnoreCase))
                    return session.Name.Equals(Catalog.CouncilSessionName, StringComparison.OrdinalIgnoreCase);
                if (endpoint.Length > 0 && (!session.Provider.Equals("Ollama", StringComparison.OrdinalIgnoreCase) ||
                    !endpoint.Equals(identity.NormalizeEndpoint(session.Endpoint), StringComparison.Ordinal)))
                    return false;
                if (diagnosticSelectionKey is not null)
                    return session.SelectionKey.Equals(diagnosticSelectionKey, StringComparison.OrdinalIgnoreCase);
                return session.Name.Equals(requestedSession, StringComparison.OrdinalIgnoreCase)
                    || session.SelectionKey.Equals(requestedSession, StringComparison.OrdinalIgnoreCase)
                    || identity.ModelNamesEquivalent(session.ModelName, requestedSession);
            }).ToList();
            if (matches.Count == 1)
                return matches[0];
            if (matches.Select(session => session.SelectionKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1)
                return null;

            // A CPU/runtime override can add a dynamic client for the same configured route.
            var dynamicMatches = matches.Where(session => CouncilRuntime.IsDynamicSession(session, Logger) == true).ToList();
            return dynamicMatches.Count == 1 ? dynamicMatches[0] : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.FindRequestedDiagnosticSession failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs should add runtime profile session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool ShouldAddRuntimeProfileSession()
    {
        try
        {
            if (!OllamaAccelerationMode.Equals(Catalog.OllamaModeAutoGpu, StringComparison.OrdinalIgnoreCase))
                return true;

            var query = QueryHelpers.ParseQuery(NavigationManager.ToAbsoluteUri(NavigationManager.Uri).Query);
            return query.ContainsKey("diagCpuOnly") || query.ContainsKey("diagOllamaMode");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            return false;
        }
    }

    /// <summary>
    /// Performs clear selected session for fresh start for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    private void ClearSelectedSessionForFreshStart()
    {
        try
        {
            if (ChatClientProvider?.SelectedSession is null)
                return;

            ChatClientProvider.SelectedSession.Messages.Clear();
            PendingLiveCouncilUserMessages.Clear();
            ActiveConversationId = null;
            SessionContext.SetConversation(null);
            SelectedConversation = null;
            FeedbackTargets.Clear();
            SavedFeedback.Clear();
            SelectedFeedbackSortOrder = null;
            FeedbackComment = string.Empty;
            feedbackStatus = string.Empty;
            lastSavedSignature = string.Empty;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");

        }
    }

    /// <summary>
    /// Determines whether configured session for model for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="candidate">Candidate value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool HasConfiguredSessionForModel(MultiModelCouncilModelCandidate candidate)
    {
        try
        {
            return ChatClientProvider?.AvailableChatClients.Any(session =>
                !(CouncilRuntime.IsDynamicSession(session, Logger) ?? false)
                && session.SelectionKey.Equals(candidate.SelectionKey, StringComparison.OrdinalIgnoreCase)) == true;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Checking a provider-qualified configured session failed.");
            Notifier.ShowError(toastName, "The provider model session could not be checked. See local logs for details.", "Provider check failed");
            return false;
        }
    }





    /// <summary>
    /// Resolves Ollama num GPU for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>The int produced by the operation.</returns>
    private int? ResolveOllamaNumGpu()
    {
        try
        {
            if (string.Equals(
                OllamaAccelerationMode,
                Catalog.OllamaModeSafeCpu,
                StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (string.Equals(
                OllamaAccelerationMode,
                Catalog.OllamaModeLimitedGpu,
                StringComparison.OrdinalIgnoreCase))
            {
                return Math.Clamp(LimitedGpuLayers, 1, 99);
            }

            return null;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            return 0;
        }

    }

    /// <summary>
    /// Resolves council output tokens for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>The int produced by the operation.</returns>
    private int ResolveCouncilOutputTokens()
    {
        try
        {
            return Math.Clamp(CouncilMaxOutputTokens, Catalog.MinCouncilOutputTokens, Catalog.MaxCouncilOutputTokens);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            return 0;
        }
    }


    /// <summary>
    /// Resolves council context tokens for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>The int produced by the operation.</returns>
    private int ResolveCouncilContextTokens()
    {
        try
        {
            return Math.Clamp(CouncilMaxContextTokens, Catalog.MinCouncilContextTokens, Catalog.MaxCouncilContextTokens);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            return 0;
        }
    }



    /// <summary>
    /// Handles the Ollama acceleration mode changed lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="e">E value supplied to the chat operation and used when producing its result.</param>
    private void OnOllamaAccelerationModeChanged(ChangeEventArgs e)
    {
        try
        {
            var requestedMode = Convert.ToString(e.Value) ?? Catalog.OllamaModeAutoGpu;
            if (!CouncilRuntime.TryIsSupportedOllamaMode(requestedMode, Logger) ?? false)
                requestedMode = Catalog.OllamaModeAutoGpu;

            OllamaAccelerationMode = requestedMode;
            if (DxAiChat is not null)
                SaveMessagesForSelectedSession(DxAiChat.SaveMessages());

            RebuildDynamicSessions();
            if (string.Equals(
                OllamaAccelerationMode,
                Catalog.OllamaModeSafeCpu,
                StringComparison.OrdinalIgnoreCase))
            {
                modelStatus = "Ollama acceleration: Safe CPU. LocalGPT sends num_gpu=0.";
            }
            else if (string.Equals(
                OllamaAccelerationMode,
                Catalog.OllamaModeLimitedGpu,
                StringComparison.OrdinalIgnoreCase))
            {
                modelStatus = $"Ollama acceleration: Limited GPU. LocalGPT sends num_gpu={Math.Clamp(LimitedGpuLayers, 1, 99)}.";
            }
            else
            {
                modelStatus = "Ollama acceleration: Auto GPU. LocalGPT lets Ollama choose GPU offload.";
            }

            SavePreparationConfiguration();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    }
}
