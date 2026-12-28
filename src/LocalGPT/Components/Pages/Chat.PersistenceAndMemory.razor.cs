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
    /// Refreshes model presets after benchmark for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="appliedPreset">Applied preset value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RefreshModelPresetsAfterBenchmarkAsync(CouncilModelPreset appliedPreset)
    {
        try
        {
        ModelPresets = (await ModelPresetService.GetPresetsAsync().ConfigureAwait(false)).ToList();
        SelectedModelPreset = ModelPresets.FirstOrDefault(item => item.Id == appliedPreset.Id) ?? appliedPreset;
        ModelPresetName = SelectedModelPreset.Name;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.RefreshModelPresetsAfterBenchmarkAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Persists messages for selected session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="saveMessages">Blazor chat message dependency used by the chat workflow to provide the corresponding application capability.</param>
    private void SaveMessagesForSelectedSession(IEnumerable<BlazorChatMessage> saveMessages)
    {
        try
        {
            if (ChatClientProvider?.SelectedSession != null)
            {
                var mergedMessages = saveMessages.ToList();
                foreach (var pending in PendingLiveCouncilUserMessages)
                {
                    if (!mergedMessages.Any(message =>
                        message.Role == pending.Role &&
                        string.Equals(message.Text, pending.Text, StringComparison.Ordinal)))
                    {
                        mergedMessages.Add(pending);
                    }
                }

                canonicalConversationMessages.Clear();
                canonicalConversationMessages.AddRange(mergedMessages);
                ChatClientProvider.SelectedSession.Messages.Clear();
                ChatClientProvider.SelectedSession.Messages.AddRange(mergedMessages);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }

    }

    /// <summary>
    /// Loads selected session messages for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    private void LoadSelectedSessionMessages()
    {
        try
        {
            if (ChatClientProvider?.SelectedSession is not null && DxAiChat is not null)
            {
                // A live/rejoined Council owns its message collection. Never substitute an older cross-provider
                // canonical cache while that run is attached; doing so can visually erase the Council transcript
                // immediately after the user sends another message.
                var liveCouncilAttached = AttachedLiveCouncilRunId is not null || RejoinCouncilRunId is not null;
                var messages = !liveCouncilAttached && ReuseContextWhenSwitching && canonicalConversationMessages.Count > 0
                    ? canonicalConversationMessages
                    : ChatClientProvider.SelectedSession.Messages;
                DxAiChat.LoadMessages(messages);
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    /// <summary>
    /// Persists current conversation for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task SaveCurrentConversationAsync()
    {
        try
        {
            await PersistCurrentConversationAsync(force: true, showToast: true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }

    }

    /// <summary>
    /// Loads latest conversation for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task LoadLatestConversationAsync()
    {
        try
        {
            await LoadLatestConversationIntoSessionAsync(loadIntoDxChat: true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }


    }

    /// <summary>
    /// Loads selected conversation for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task LoadSelectedConversationAsync()
    {
        try
        {
            if (SelectedConversation is not null)
                await LoadSavedConversationAsync(SelectedConversation).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Loading the selected saved chat failed.");
            Notifier.ShowError(toastName, "The selected saved chat could not be loaded. See local application logs for technical details.", "Recall chat failed");
        }
    }

    /// <summary>
    /// Handles the saved conversation selection changed async lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task OnSavedConversationSelectionChangedAsync(ChangeEventArgs args)
    {
        try
        {
            if (!Guid.TryParse(args.Value?.ToString(), out var conversationId))
                return;

            SelectedConversation = SavedConversations.FirstOrDefault(item => item.Id == conversationId);
            if (SelectedConversation is not null)
                await LoadSavedConversationAsync(SelectedConversation).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Selecting a saved chat from the complete memory list failed.");
            Notifier.ShowError(toastName, "The saved chat could not be selected. See local application logs for technical details.", "Recall chat failed");
        }
    }

    /// <summary>
    /// Loads latest conversation into session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="loadIntoDxChat">Value indicating whether load into DevExpress chat should apply to this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task LoadLatestConversationIntoSessionAsync(bool loadIntoDxChat)
    {
        try
        {
            if (SavedConversations.Count == 0)
                return;

            await LoadSavedConversationAsync(SavedConversations[0], saveCurrentFirst: false, loadIntoDxChat).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }


    }

    /// <summary>
    /// Loads saved conversation for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="conversation">Conversation value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task LoadSavedConversationAsync(ChatMemoryConversationSummary? conversation)
    {
        try
        {
            await LoadSavedConversationAsync(conversation, saveCurrentFirst: true, loadIntoDxChat: true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    /// <summary>
    /// Loads saved conversation for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="conversation">Conversation value supplied to the chat operation and used when producing its result.</param>
    /// <param name="saveCurrentFirst">Value indicating whether save current first should apply to this operation.</param>
    /// <param name="loadIntoDxChat">Value indicating whether load into DevExpress chat should apply to this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task LoadSavedConversationAsync(ChatMemoryConversationSummary? conversation, bool saveCurrentFirst, bool loadIntoDxChat)
    {
        try
        {
            return conversation is null ? Task.CompletedTask : RestoreConversationAsync(conversation.Id, saveCurrentFirst, loadIntoDxChat);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.LoadSavedConversationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? pendingSavedProvider;

    private async Task RestoreConversationAsync(Guid conversationId, bool saveCurrentFirst, bool loadIntoDxChat)
    {
        try
        {
            if (ChatClientProvider is null)
                return;

            try
            {
                if (saveCurrentFirst)
                    await PersistCurrentConversationAsync(force: true, showToast: false).ConfigureAwait(false);

                isMemoryBusy = true;
                var snapshot = await ChatMemory.LoadConversationAsync(conversationId, componentLifetimeToken).ConfigureAwait(false);
                if (isDisposed)
                    return;
                if (snapshot is null)
                {
                    memoryStatus = "The requested saved conversation is unavailable.";
                    await InvokeAsync(() => Notifier.ShowWarning(toastName, memoryStatus, "Chat memory"));
                    return;
                }
                // A saved Council message can hold only its run marker (process restart, second window). Complete it from the
                // live transcript or the durable spool so the chat box shows the Council and the conversation can continue here.
                var loadedMessages = MaterializeCouncilMessages(snapshot.Messages);

                // Provider discovery follows the first interactive render. A restored conversation
                // takes precedence over both the remembered provider and the empty default Council.
                if (ChatClientProvider.AvailableChatClients.Count == 0)
                    await InvokeAsync(RebuildDynamicSessions);
                var restoredSession = ChatClientProvider.FindSavedProvider(snapshot.ProviderName);
                pendingSavedProvider = restoredSession is null ? snapshot.ProviderName : null;
                restoredSession ??= ChatClientProvider.SelectedSession is { RequiresExplicitSelection: false } retained ? retained : null;
                restoredSession ??= ChatClientProvider.AvailableChatClients.FirstOrDefault(session => !session.RequiresExplicitSelection);
                if (restoredSession is null)
                {
                    memoryStatus = "The saved chat is ready, but no AI provider session is currently available. Configure a provider and recall it again.";
                    return;
                }

                hasUserSelectedSession = true;
                ChatClientProvider.SelectedSession = restoredSession;
                ActiveConversationId = snapshot.Id;
                SessionContext.Restore(new ChatSessionContextSnapshot(
                    snapshot.Id,
                    snapshot.ProjectId,
                    snapshot.ProjectVersionId,
                    SessionContext.ApplicationVersion));
                await LoadSelectedChatProjectDetailsAsync(snapshot.ProjectId).ConfigureAwait(false);
                SelectedConversation = SavedConversations.FirstOrDefault(item => item.Id == snapshot.Id);
                if (SelectedConversation is null)
                {
                    SelectedConversation = new(snapshot.Id, snapshot.Title, snapshot.ProviderName,
                        snapshot.CreatedAtUtc, snapshot.UpdatedAtUtc, snapshot.Messages.Count)
                    {
                        ProjectId = snapshot.ProjectId, ProjectVersionId = snapshot.ProjectVersionId,
                        ApplicationVersion = snapshot.ApplicationVersion
                    };
                    SavedConversations.Insert(0, SelectedConversation);
                }
                canonicalConversationMessages.Clear();
                canonicalConversationMessages.AddRange(loadedMessages);
                restoredSession.Messages.Clear();
                restoredSession.Messages.AddRange(loadedMessages);
                // Signature of the stored messages: a completed Council message is written back by the next regular save.
                lastSavedSignature = CouncilText.CreateMessageSignature(snapshot.Messages, Logger);
                memoryStatus = string.Equals(restoredSession.Name, snapshot.ProviderName, StringComparison.OrdinalIgnoreCase)
                    ? $"Loaded chat: {snapshot.Title} · restored {restoredSession.Name}"
                    : $"Loaded legacy chat: {snapshot.Title} · continued with {restoredSession.Name}";
                SavedFeedback = (await ChatMemory.GetMessageFeedbackAsync(snapshot.Id).ConfigureAwait(false)).ToList();

                if (loadIntoDxChat)
                {
                    await InvokeAsync(() =>
                    {
                        if (DxAiChat is not null)
                            DxAiChat.LoadMessages(loadedMessages);
                    }).ConfigureAwait(false);
                }

                RefreshFeedbackTargets();
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Could not restore the saved conversation.");
                Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            }
            finally
            {
                isMemoryBusy = false;
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }

    }

    /// <summary>
    /// Persists current conversation for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="force">Value indicating whether force should apply to this operation.</param>
    /// <param name="showToast">Value indicating whether show toast should apply to this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task PersistCurrentConversationAsync(bool force, bool showToast)
    {
        try
        {
            var messages = await CaptureCurrentMessagesAsync().ConfigureAwait(false);
            if (messages.Count == 0)
                return;

            // Database, project-context and memory refresh work deliberately runs outside the
            // renderer synchronization context. Only the synchronous DevExpress message capture
            // above is renderer-affine. This keeps the supervised 12-second auto-save from
            // periodically monopolizing the interactive circuit.
            await PersistMessagesAsync(messages, force, showToast).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }

    /// <summary>
    /// Performs capture current messages for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<IReadOnlyList<BlazorChatMessage>> CaptureCurrentMessagesAsync()
    {
        try
        {
        if (isDisposed)
            return [];

        List<BlazorChatMessage> captured = [];
        await InvokeAsync(() =>
        {
            if (DxAiChat is null)
                return;

            captured = DxAiChat.SaveMessages().ToList();
            MergeAuthoritativeLiveCouncilMessage(captured);
            SaveMessagesForSelectedSession(captured);
        }).ConfigureAwait(false);

        return captured;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.CaptureCurrentMessagesAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs merge authoritative live council message for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="captured">Captured value supplied to the chat operation and used when producing its result.</param>
    private void MergeAuthoritativeLiveCouncilMessage(List<BlazorChatMessage> captured)
    {
        try
        {
        if (AttachedLiveCouncilRunId is not Guid runId || ChatClientProvider?.SelectedSession is null)
            return;

        var marker = $"{LiveCouncilMessageMarkerPrefix}{runId:N} -->";
        var authoritative = ChatClientProvider.SelectedSession.Messages.FirstOrDefault(message =>
            message.Role == ChatMessageRole.Assistant
            && CouncilText.ContainsText(message.Text, marker, StringComparison.Ordinal));
        if (authoritative is null)
            return;

        var capturedIndex = captured.FindIndex(message =>
            message.Role == ChatMessageRole.Assistant
            && CouncilText.ContainsText(message.Text, marker, StringComparison.Ordinal));
        if (capturedIndex >= 0)
            captured[capturedIndex] = authoritative;
        else
            captured.Add(authoritative);

        foreach (var pending in PendingLiveCouncilUserMessages)
        {
            if (!captured.Any(message =>
                message.Role == pending.Role
                && string.Equals(message.Text, pending.Text, StringComparison.Ordinal)))
            {
                captured.Add(pending);
            }
        }
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.MergeAuthoritativeLiveCouncilMessage failed.");
            throw;
        }
    }

    /// <summary>Serializes writes to the active Chat ID so concurrent saves cannot fork one conversation.</summary>
    private readonly SemaphoreSlim chatConversationSaveGate = new(1, 1);

    /// <summary>
    /// Persists messages for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="messages">Blazor chat message dependency used by the chat workflow to provide the corresponding application capability.</param>
    /// <param name="force">Value indicating whether force should apply to this operation.</param>
    /// <param name="showToast">Value indicating whether show toast should apply to this operation.</param>
    /// <param name="expectedCouncilRunId">Exact live run that still owns this projection when saving a follow-up.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task PersistMessagesAsync(IReadOnlyList<BlazorChatMessage> messages, bool force, bool showToast, Guid? expectedCouncilRunId = null)
    {
        try
        {
            if (ChatClientProvider?.SelectedSession is null || messages.Count == 0)
                return;

            await chatConversationSaveGate.WaitAsync().ConfigureAwait(false);
            try
            {
            if (ChatClientProvider.SelectedSession is not { } session
                || (expectedCouncilRunId is Guid expectedRunId && AttachedLiveCouncilRunId != expectedRunId))
                return;

            var signature = CouncilText.CreateMessageSignature(messages, Logger);
            if (!force && signature == lastSavedSignature)
                return;

            try
            {
                isMemoryBusy = true;
                var savedConversationId = await ChatMemory.SaveConversationAsync(
                    session.Name,
                    messages,
                    ActiveConversationId).ConfigureAwait(false);
                if (expectedCouncilRunId is Guid requestedRunId && AttachedLiveCouncilRunId != requestedRunId)
                    return;
                if (savedConversationId is not Guid persistedId)
                {
                    memoryStatus = "The conversation could not be saved. See local application logs.";
                    return;
                }

                ActiveConversationId = persistedId;
                SessionContext.SetConversation(persistedId);
                lastSavedSignature = signature;
                // Publish immediately; the next render is not guaranteed before a circuit dies.
                if (!isDisposed && interactiveAttached)
                {
                    try
                    {
                        await InvokeAsync(() => JS.InvokeVoidAsync("localGptReconnect.setConversation", persistedId.ToString()).AsTask()).ConfigureAwait(false);
                        lastReconnectConversationId = persistedId;
                    }
                    catch (JSDisconnectedException)
                    {
                        Logger.LogDebug("Saved Chat {ConversationId}; browser recovery bridge is disconnected.", persistedId);
                    }
                    catch (TaskCanceledException)
                    {
                        Logger.LogDebug("Saved Chat {ConversationId}; browser recovery publication was cancelled.", persistedId);
                    }
                    catch (JSException exception)
                    {
                        Logger.LogDebug(exception, "Saved Chat {ConversationId}; recovery identity will be republished after render.", persistedId);
                    }
                }
                RefreshFeedbackTargets(messages);
                await RefreshMemoryAsync().ConfigureAwait(false);
                memoryStatus = $"Memory saved at {DateTime.Now:t}.";

                if (showToast)
                    Notifier.ShowSuccess(toastName, "Chat saved to SQLite memory.", "Memory saved");
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "PersistMessagesAsync failed: {Message}", ex.Message);
                if (showToast)
                    Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
            }
            finally
            {
                isMemoryBusy = false;
            }
            }
            finally
            {
                chatConversationSaveGate.Release();
            }
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not persist the current conversation; message content was omitted from logs.");
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }

    }

    /// <summary>
    /// Refreshes memory for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous memory refresh.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RefreshMemoryAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            Guid? activeConversationId = null;
            await InvokeAsync(() => activeConversationId = ActiveConversationId).ConfigureAwait(false);
            var conversations = (await ChatMemory
                .GetConversationsAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false)).ToList();
            var thoughts = (await ChatMemory
                .GetRecentThoughtsAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false)).ToList();
            var feedback = activeConversationId is Guid id
                ? (await ChatMemory.GetMessageFeedbackAsync(id, cancellationToken).ConfigureAwait(false)).ToList()
                : new List<ChatMessageFeedbackSnapshot>();

            await InvokeAsync(() =>
            {
                SavedConversations = conversations;
                RecentThoughts = thoughts;
                if (activeConversationId is Guid id)
                {
                    SelectedConversation = SavedConversations.FirstOrDefault(conversation => conversation.Id == id);
                    SavedFeedback = feedback;
                }
                else
                {
                    SelectedConversation = SavedConversations.FirstOrDefault();
                    SavedFeedback.Clear();
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || isDisposed)
        {
            Logger.LogDebug("Chat memory refresh was cancelled during component teardown.");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "UI operation failed; user and model content were omitted from logs.");
            await InvokeAsync(() => Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed")).ConfigureAwait(false);
        }

    }

    /// <summary>
    /// Gets the selected chat project value value that forms part of the chat state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The selected chat project value value exposed by <see cref="Chat"/>.</value>
    private string SelectedChatProjectValue => SessionContext.ProjectId?.ToString() ?? string.Empty;

    /// <summary>
    /// Gets the selected chat project version value value that forms part of the chat state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The selected chat project version value value exposed by <see cref="Chat"/>.</value>
    private string SelectedChatProjectVersionValue => SessionContext.ProjectVersionId?.ToString() ?? string.Empty;

    /// <summary>
    /// Gets the selected feedback sort order value value that forms part of the chat state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The selected feedback sort order value value exposed by <see cref="Chat"/>.</value>
    private string SelectedFeedbackSortOrderValue => SelectedFeedbackSortOrder?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>
    /// Loads chat projects for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous project refresh.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task LoadChatProjectsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
        Guid? selectedProjectId = null;
        await InvokeAsync(() => selectedProjectId = SessionContext.ProjectId).ConfigureAwait(false);
        var projects = (await ProjectService
            .GetProjectsAsync(cancellationToken: cancellationToken)
            .ConfigureAwait(false)).ToList();
        var selectedDetails = selectedProjectId is Guid id
            ? await ProjectService.GetProjectAsync(id, cancellationToken).ConfigureAwait(false)
            : null;
        cancellationToken.ThrowIfCancellationRequested();
        await InvokeAsync(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            ChatProjects = projects;
            if (SessionContext.ProjectId == selectedProjectId)
                SelectedChatProjectDetails = selectedDetails;
        }).ConfigureAwait(false);

        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Logger.LogDebug("Chat project loading cancelled by its owning operation.");
            throw;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.LoadChatProjectsAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Loads selected chat project details for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="projectId">Identifier of the project to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous project-details refresh.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task LoadSelectedChatProjectDetailsAsync(Guid? projectId, CancellationToken cancellationToken = default)
    {
        try
        {
        var selectedDetails = projectId is Guid id
            ? await ProjectService.GetProjectAsync(id, cancellationToken).ConfigureAwait(false)
            : null;
        await InvokeAsync(() => SelectedChatProjectDetails = selectedDetails).ConfigureAwait(false);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.LoadSelectedChatProjectDetailsAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Handles the chat project changed async lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task OnChatProjectChangedAsync(ChangeEventArgs args)
    {
        try
        {
        if (!Guid.TryParse(Convert.ToString(args.Value, CultureInfo.InvariantCulture), out var projectId))
        {
            SessionContext.SetProject(null, null);
            SelectedChatProjectDetails = null;
            memoryStatus = "Chat is not linked to a project.";
        }
        else
        {
            await LoadSelectedChatProjectDetailsAsync(projectId).ConfigureAwait(false);
            var currentVersion = SelectedChatProjectDetails?.Versions.FirstOrDefault(version => version.IsCurrent)
                ?? SelectedChatProjectDetails?.Versions.OrderByDescending(version => version.CreatedAtUtc).FirstOrDefault();
            SessionContext.SetProject(projectId, currentVersion?.Id);
            memoryStatus = currentVersion is null
                ? "Chat linked to project; no saved project version selected."
                : $"Chat linked to {SelectedChatProjectDetails!.Project.Name} {currentVersion.Version}.";
        }

        if (ActiveConversationId is not null)
            await PersistCurrentConversationAsync(force: true, showToast: false).ConfigureAwait(false);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.OnChatProjectChangedAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Handles the chat project version changed async lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task OnChatProjectVersionChangedAsync(ChangeEventArgs args)
    {
        try
        {
        if (SessionContext.ProjectId is not Guid projectId || SelectedChatProjectDetails is null)
            return;

        Guid? versionId = Guid.TryParse(Convert.ToString(args.Value, CultureInfo.InvariantCulture), out var parsed)
            ? parsed
            : null;
        if (versionId is Guid id && SelectedChatProjectDetails.Versions.All(version => version.Id != id))
            return;

        SessionContext.SetProject(projectId, versionId);
        var selectedVersion = versionId is Guid selectedId
            ? SelectedChatProjectDetails.Versions.First(version => version.Id == selectedId)
            : null;
        memoryStatus = selectedVersion is null
            ? $"Chat linked to {SelectedChatProjectDetails.Project.Name}; exact version unspecified."
            : $"Chat linked to {SelectedChatProjectDetails.Project.Name} {selectedVersion.Version}.";

        if (ActiveConversationId is not null)
            await PersistCurrentConversationAsync(force: true, showToast: false).ConfigureAwait(false);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.OnChatProjectVersionChangedAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Refreshes feedback targets for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    private void RefreshFeedbackTargets()
    {
        try
        {
            RefreshFeedbackTargets(DxAiChat?.SaveMessages().ToList() ?? []);
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.RefreshFeedbackTargets failed.");
            throw;
        }
    }

    /// <summary>
    /// Refreshes feedback targets for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="messages">Blazor chat message dependency used by the chat workflow to provide the corresponding application capability.</param>
    private void RefreshFeedbackTargets(IReadOnlyList<BlazorChatMessage> messages)
    {
        try
        {
        FeedbackTargets = messages
            .Select((message, sortOrder) => new { message, sortOrder })
            .Where(item => item.message.Role == ChatMessageRole.Assistant && !string.IsNullOrWhiteSpace(item.message.Text))
            .Select(item => new ChatFeedbackTarget(
                item.sortOrder,
                $"#{item.sortOrder + 1}: {CouncilText.BuildFeedbackPreview(item.message.Text, Logger)}"))
            .ToList();

        if (FeedbackTargets.Count == 0)
        {
            SelectedFeedbackSortOrder = null;
            FeedbackComment = string.Empty;
            return;
        }

        if (SelectedFeedbackSortOrder is not int selected || FeedbackTargets.All(target => target.SortOrder != selected))
            SelectedFeedbackSortOrder = FeedbackTargets[^1].SortOrder;

        LoadFeedbackEditor();
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.RefreshFeedbackTargets failed.");
            throw;
        }
    }

    /// <summary>
    /// Handles the feedback target changed lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the chat operation and used when producing its result.</param>
    private void OnFeedbackTargetChanged(ChangeEventArgs args)
    {
        try
        {
            SelectedFeedbackSortOrder = int.TryParse(
                Convert.ToString(args.Value, CultureInfo.InvariantCulture),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var sortOrder)
                ? sortOrder
                : null;
            LoadFeedbackEditor();
            Logger.LogDebug($"{nameof(OnFeedbackTargetChanged)} selected feedback target {SelectedFeedbackSortOrderValue}.");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, $"{nameof(OnFeedbackTargetChanged)} failed while changing the feedback target.");
            ComponentActivity.RecordFailure(nameof(Chat), nameof(OnFeedbackTargetChanged), exception);
            Notifier.ShowError(toastName, "The feedback target could not be changed. See local logs for details.", "Feedback selection failed");
        }
    }

    /// <summary>
    /// Loads feedback editor for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    private void LoadFeedbackEditor()
    {
        try
        {
            var existing = SelectedFeedbackSortOrder is int sortOrder
                ? SavedFeedback.FirstOrDefault(item => item.SortOrder == sortOrder)
                : null;
            FeedbackComment = existing?.Comment ?? string.Empty;
            Logger.LogDebug($"{nameof(LoadFeedbackEditor)} loaded feedback metadata for target {SelectedFeedbackSortOrderValue}; comment content was omitted from logs.");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, $"{nameof(LoadFeedbackEditor)} failed while loading feedback metadata; comment content was omitted from logs.");
            ComponentActivity.RecordFailure(nameof(Chat), nameof(LoadFeedbackEditor), exception);
            Notifier.ShowError(toastName, "The saved feedback could not be loaded. See local logs for details.", "Feedback load failed");
        }
    }

    /// <summary>
    /// Performs clear selected feedback for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task ClearSelectedFeedbackAsync()
    {
        try
        {
            Logger.LogDebug($"{nameof(ClearSelectedFeedbackAsync)} is clearing the selected feedback rating.");
            await RecordSelectedFeedbackAsync(null).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, $"{nameof(ClearSelectedFeedbackAsync)} failed while clearing the selected feedback rating.");
            ComponentActivity.RecordFailure(nameof(Chat), nameof(ClearSelectedFeedbackAsync), exception);
            Notifier.ShowError(toastName, "The feedback rating could not be cleared. See local logs for details.", "Feedback clear failed");
        }
    }

    /// <summary>
    /// Performs record selected feedback for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="isPositive">Is positive value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RecordSelectedFeedbackAsync(bool? isPositive)
    {
        try
        {
        if (SelectedFeedbackSortOrder is not int sortOrder)
            return;

        await PersistCurrentConversationAsync(force: true, showToast: false).ConfigureAwait(false);
        if (ActiveConversationId is not Guid conversationId)
        {
            feedbackStatus = "Save the conversation before recording feedback.";
            return;
        }

        var saved = await ChatMemory.RecordMessageFeedbackAsync(
            conversationId,
            sortOrder,
            isPositive,
            FeedbackComment,
            CancellationToken.None).ConfigureAwait(false);
        if (!saved)
        {
            feedbackStatus = "The selected assistant response is no longer available.";
            return;
        }

        SavedFeedback = (await ChatMemory.GetMessageFeedbackAsync(conversationId).ConfigureAwait(false)).ToList();
        feedbackStatus = isPositive switch
        {
            true => "Helpful rating saved locally.",
            false => "Not-helpful rating saved locally.",
            _ => "Rating cleared; comment retained if supplied."
        };
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.RecordSelectedFeedbackAsync failed.");
            throw;
        }
    }


    /// <summary>
    /// Starts initial model refresh for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    private void StartInitialModelRefresh()
    {
        try
        {
            if (initialModelRefreshStarted || isDisposed || !interactiveAttached || !chatControlInitialized)
                return;

            initialModelRefreshStarted = true;
            TaskRunner.Run(
                nameof(Chat),
                "InitialModelRefresh",
                async cancellationToken =>
                {
                    try
                    {
                        if (cancellationToken.IsCancellationRequested || isDisposed)
                            return;
                        await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
                        if (cancellationToken.IsCancellationRequested || isDisposed)
                            return;
                        await DiscoverAndApplyOllamaModelsAsync(showToast: false, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || isDisposed)
                    {
                        Logger.LogDebug("Initial Chat model refresh stopped during navigation or shutdown.");
                    }
                    catch (Exception ex)
                    {
                        Logger.LogWarning(ex, "Initial Chat model refresh failed; configured sessions remain available.");
                        ComponentActivity.RecordFailure(nameof(Chat), "InitialModelRefresh", ex);
                        await InvokeAsync(() => Notifier.ShowWarning(toastName, "Local model refresh failed. Configured sessions remain available; see local logs for details.", "Model refresh warning")).ConfigureAwait(false);
                    }
                },
                componentLifetimeToken);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not schedule the initial Chat model refresh.");
            ComponentActivity.RecordFailure(nameof(Chat), nameof(StartInitialModelRefresh), ex);
            Notifier.ShowError(toastName, "The initial model refresh could not be scheduled. See local logs for details.", "Model refresh error");
        }
    }

    /// <summary>
    /// Starts auto save loop for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    private void StartAutoSaveLoop()
    {
        try
        {
        if (autoSaveStarted || !interactiveAttached || !chatControlInitialized || isDisposed)
            return;

        autoSaveStarted = true;
        TaskRunner.Run(
            nameof(Chat),
            "AutoSaveLoop",
            AutoSaveLoopAsync,
            componentLifetimeToken);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.PersistenceAndMemory.StartAutoSaveLoop failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs wait for auto save interval for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private async Task<bool> WaitForAutoSaveIntervalAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (cancellationToken.IsCancellationRequested)
            {
                Logger.LogDebug($"{nameof(WaitForAutoSaveIntervalAsync)} observed cancellation before waiting.");
                return false;
            }

            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = cancellationToken.Register(state =>
                ((TaskCompletionSource<bool>)state!).TrySetResult(true), cancelled);
            var delay = Task.Delay(TimeSpan.FromSeconds(12));
            var completed = await Task.WhenAny(delay, cancelled.Task).ConfigureAwait(false);
            var shouldContinue = completed == delay && !cancellationToken.IsCancellationRequested;
            Logger.LogDebug($"{nameof(WaitForAutoSaveIntervalAsync)} completed with continuation state {shouldContinue}.");
            return shouldContinue;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, $"{nameof(WaitForAutoSaveIntervalAsync)} failed while supervising the auto-save interval.");
            ComponentActivity.RecordFailure(nameof(Chat), nameof(WaitForAutoSaveIntervalAsync), exception);
            Notifier.ShowError(toastName, "Auto-save supervision failed. See local logs for details.", "Auto-save error");
            return false;
        }
    }

    /// <summary>
    /// Performs auto save loop for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task AutoSaveLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (await WaitForAutoSaveIntervalAsync(cancellationToken).ConfigureAwait(false))
            {
                if (isDisposed)
                    break;

                try
                {
                    // Do not call the synchronous DevExpress SaveMessages API for a brand-new empty
                    // control. That work has no persistence value and can contend with the control's
                    // first client-side render. Once a session contains data or has a persisted ID,
                    // the normal supervised auto-save path remains active.
                    var hasPersistableState = ActiveConversationId is not null
                        || (ChatClientProvider?.SelectedSession?.Messages.Count ?? 0) > 0;
                    if (!hasPersistableState)
                        continue;

                    await PersistCurrentConversationAsync(force: false, showToast: false).ConfigureAwait(false);
                    autoSaveFailureNotified = false;
                }
                catch (ObjectDisposedException) when (isDisposed)
                {
                    break;
                }
                catch (InvalidOperationException) when (isDisposed || cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Logger.LogWarning(ex, "Chat memory auto-save failed; conversation content was omitted from logs.");
                    ComponentActivity.RecordFailure(nameof(Chat), "AutoSaveConversation", ex);
                    if (!autoSaveFailureNotified)
                    {
                        autoSaveFailureNotified = true;
                        Notifier.ShowWarning(toastName, "Chat auto-save failed. Your current screen remains available; review local logs before closing the conversation.", "Auto-save warning");
                    }
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.AutoSaveLoopAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    }
}
