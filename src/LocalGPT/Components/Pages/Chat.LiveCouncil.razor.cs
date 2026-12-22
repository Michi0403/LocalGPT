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
    /// <summary>Short-lived user-visible continuation upload stage, cleared as soon as the message is queued.</summary>
    private string liveCouncilUploadStatus = string.Empty;

    /// <summary>Explicitly opened archived Council evidence, separate from the active streamed Chat.</summary>
    private CouncilSpoolerSnapshot? openedCouncilArchive;
    private IReadOnlyList<ProviderModelBenchmarkStoredEvidence> storedBenchmarkArchives = [];
    private Guid? openedBenchmarkAuditRunId;
    /// <summary>Selected expanded step, keeping the default display bounded.</summary>
    private int? openedCouncilEvidenceStep;

    /// <summary>Changes the selected Council run without attaching to an unrelated session.</summary>
    /// <param name="value">Selected run identifier.</param>
    /// <returns>UI update.</returns>
    private async Task SelectCouncilSessionAsync(string value)
    {
        try
        {
            SelectedCouncilRunId = Guid.TryParse(value, out var runId) ? runId : null;
            openedCouncilArchive = null;
            openedBenchmarkAuditRunId = null;
            openedCouncilEvidenceStep = null;
            LoadCouncilRunConfiguration(SelectedCouncilRunId);
            // Selecting a run IS a transcript selection: restore its exact chat and evidence
            // without requiring a second button click, including completed runs.
            if (SelectedCouncilRunId is not null)
                await OpenSelectedCouncilHistoryAsync().ConfigureAwait(false);
            else
            {
                // An explicit user deselection is different from an uninitialized circuit.
                // Detach only this browser's selection: the server-owned run is never canceled.
                RejoinCouncilRunId = null;
                AttachedLiveCouncilRunId = null;
                attachedLiveCouncilSnapshot = null;
                await InvokeAsync(() => JS.InvokeVoidAsync("localGptReconnect.clearCouncilRun").AsTask()).ConfigureAwait(false);
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.SelectCouncilSessionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Loads exact persisted Council evidence and attaches the live transcript if it still exists.</summary>
    /// <returns>UI update.</returns>
    private async Task OpenSelectedCouncilHistoryAsync()
    {
        try
        {
            if (SelectedCouncilRunId is not Guid runId) return;
            var liveSession = CouncilLiveSessions.GetSummary(runId);
            var receipt = await LoadCouncilHistoryReceiptAsync(runId, includeBenchmark: liveSession?.IsRunning != true).ConfigureAwait(false);
            if (isDisposed || SelectedCouncilRunId != runId)
                return;
            if (receipt is null && liveSession is null)
            {
                Notifier.ShowWarning(toastName, "The selected run is no longer retained.", "Council history");
                return;
            }
            openedCouncilArchive = receipt;
            openedCouncilEvidenceStep = null;
            RejoinCouncilRunId = runId;
            // A live run may not have written its first durable spool checkpoint yet.
            // Attach to its authoritative in-memory transcript regardless of that timing.
            if (liveSession is not null)
            {
                var attached = await AttachToLiveCouncilSessionAsync(runId, reloadChatControl: true).ConfigureAwait(false);
                if (RejoinCouncilRunId != runId)
                    return;
                if (!attached)
                {
                    Logger.LogWarning("Selected Council {RunId} has a live transcript but this circuit could not attach; retaining durable evidence.", runId);
                    if (receipt is not null)
                        await RestoreCouncilChatFromSpoolAsync(runId, receipt).ConfigureAwait(false);
                }
            }
            else if (receipt is not null)
            {
                // Completed runs have no live attachment snapshot. Restoring only the evidence panel
                // leaves DxAIChat empty after a full reload even though the Council spool survived.
                await RestoreCouncilChatFromSpoolAsync(runId, receipt).ConfigureAwait(false);
            }
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.OpenSelectedCouncilHistoryAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<CouncilSpoolerSnapshot?> LoadCouncilHistoryReceiptAsync(Guid runId, bool includeBenchmark = true)
    {
        var receipt = CouncilSpooler.GetSnapshot(runId);
        if (receipt is not null || !includeBenchmark)
            return receipt;
        try
        {
            return await NativeNutsHistory.LoadTranscriptAsync(runId, componentLifetimeToken).ConfigureAwait(false)
                ?? await BenchmarkHistory.LoadStoredTranscriptAsync(runId, componentLifetimeToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (componentLifetimeToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception)
        {
            Logger.LogWarning(exception, "Could not read archived benchmark transcript {RunId}.", runId);
            return null;
        }
    }

    /// <summary>
    /// Restores a recorded Council into the chat box so the conversation can be continued there (with the Council or, through
    /// "reuse context when switching", with another session). The saved SQLite chat is preferred because it carries the user's own
    /// follow-up messages; its Council message is then completed from the best durable source (see <see cref="MaterializeCouncilMessages"/>).
    /// Without a saved chat the conversation is rebuilt from the selected durable spool. SQLite is not changed here; the next regular
    /// save stores the completed message in the same conversation.
    /// </summary>
    /// <param name="runId">Selected Council run.</param>
    /// <param name="receipt">Durable spool snapshot of that run.</param>
    /// <returns>A task that completes when the chat box shows the restored conversation.</returns>
    private async Task RestoreCouncilChatFromSpoolAsync(Guid runId, CouncilSpoolerSnapshot receipt)
    {
        if (isDisposed || !IsCouncilAttachmentRequested(runId) || ChatClientProvider is null || receipt.RunId != runId)
        {
            Logger.LogInformation("Council {RunId} chat restore skipped: the chat circuit or provider list is not ready.", runId);
            return;
        }
        try
        {
            var councilSession = ChatClientProvider.AvailableChatClients.FirstOrDefault(session =>
                string.Equals(session.Name, Catalog.CouncilSessionName, StringComparison.OrdinalIgnoreCase));
            if (councilSession is null)
            {
                // On startup a rejoin can arrive before the provider sessions are built. Remember it; the session rebuild resumes it.
                pendingCouncilChatRestoreRunId = runId;
                Logger.LogInformation("Council {RunId} chat restore deferred until the provider sessions (including the Council session) are ready.", runId);
                return;
            }

            var marker = $"{LiveCouncilMessageMarkerPrefix}{runId:N} -->";
            ChatMemoryConversationSnapshot? saved = null;

            // An explicitly requested conversation is an identity, never an instruction to load
            // the latest unrelated chat. Verify that its assistant marker belongs to this run.
            var preferredIds = new[] { RequestedRejoinConversationId, ActiveConversationId }
                .Where(id => id.HasValue).Select(id => id!.Value).Distinct();
            foreach (var conversationId in preferredIds)
            {
                var candidate = await ChatMemory.LoadConversationAsync(conversationId, componentLifetimeToken).ConfigureAwait(false);
                if (candidate is not null && HasCouncilRunMarker(candidate, marker))
                {
                    saved = candidate;
                    break;
                }
            }

            if (saved is null)
            {
                var conversationId = await ChatMemory.FindCouncilConversationIdAsync(
                    marker, councilSession.Name, componentLifetimeToken).ConfigureAwait(false);
                if (conversationId is Guid id)
                    saved = await ChatMemory.LoadConversationAsync(id, componentLifetimeToken).ConfigureAwait(false);
            }

            // Build the UI payload off the renderer: completing a Council message can create a multi-megabyte string.
            var sourceMessages = saved?.Messages.ToList() ?? BuildCouncilSpoolChatConversation(receipt, marker);
            var restoredMessages = MaterializeCouncilMessages(sourceMessages, receipt);
            var originalCouncilCharacters = sourceMessages.Where(message => message.Role == ChatMessageRole.Assistant).Sum(message => message.Text?.Length ?? 0);
            var restoredCouncilCharacters = restoredMessages.Where(message => message.Role == ChatMessageRole.Assistant).Sum(message => message.Text?.Length ?? 0);
            var applied = false;
            await InvokeAsync(() =>
            {
                if (isDisposed || !IsCouncilAttachmentRequested(runId) || DxAiChat is null
                    || (AttachedLiveCouncilRunId == runId && CouncilLiveSessions.GetSummary(runId)?.IsRunning == true))
                    return;
                // Do not merge messages from a different run or provider into this Council.
                councilSession.Messages.Clear();
                councilSession.Messages.AddRange(restoredMessages);
                ChatClientProvider.SelectedSession = councilSession;
                hasUserSelectedSession = true;
                AttachedLiveCouncilRunId = null;
                attachedLiveCouncilSnapshot = null;
                RejoinCouncilRunId = runId;
                canonicalConversationMessages.Clear();
                canonicalConversationMessages.AddRange(restoredMessages);
                ActiveConversationId = saved?.Id;
                if (saved is not null)
                    SessionContext.Restore(new ChatSessionContextSnapshot(
                        saved.Id, saved.ProjectId, saved.ProjectVersionId, SessionContext.ApplicationVersion));
                else
                    SessionContext.SetConversation(null);
                SelectedConversation = SavedConversations.FirstOrDefault(item => item.Id == saved?.Id);
                // The signature of the *stored* messages: when the Council message was completed, the next regular save
                // writes the completed version into the same SQLite conversation, so the chat stays complete after the spool is gone.
                lastSavedSignature = CouncilText.CreateMessageSignature(saved is not null ? sourceMessages : restoredMessages, Logger);
                memoryStatus = receipt.IsProviderBenchmark
                    ? $"Restored benchmark {ShortCouncilRunId(runId)} from its saved evidence."
                    : saved is not null
                    ? $"Restored saved Council chat {ShortCouncilRunId(runId)} and full evidence. You can continue the conversation here."
                    : $"Restored Council {ShortCouncilRunId(runId)} from its saved evidence. You can continue the conversation here.";
                DxAiChat.LoadMessages(councilSession.Messages);
                RefreshFeedbackTargets(restoredMessages);
                applied = true;
                StateHasChanged();
            }).ConfigureAwait(false);
            if (applied)
            {
                if (pendingCouncilChatRestoreRunId == runId)
                    pendingCouncilChatRestoreRunId = null;
                Logger.LogInformation(
                    "Restored Council {RunId} into Chat from {RecoverySource} ({MessageCount} messages; Council content {OriginalCharacters} -> {RestoredCharacters} characters) without creating another Council run.",
                    runId,
                    receipt.IsProviderBenchmark ? "benchmark archive" : saved is null ? "durable spool" : $"SQLite conversation {saved.Id}",
                    restoredMessages.Count,
                    originalCouncilCharacters,
                    restoredCouncilCharacters);
            }
            else
            {
                Logger.LogInformation("Council {RunId} chat restore was not applied because the selection changed or the chat control is not attached.", runId);
            }
        }
        catch (OperationCanceledException) when (componentLifetimeToken.IsCancellationRequested || isDisposed)
        {
            Logger.LogDebug("Council chat recovery was canceled during circuit disposal.");
        }
        catch (JSDisconnectedException)
        {
            Logger.LogDebug("Council chat recovery could not render because the browser disconnected; the durable spool is unchanged.");
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Council {RunId} chat recovery failed; durable Council spool was not modified.", runId);
        }
    }

    /// <summary>Resumes a Council chat restore that was requested before the provider sessions existed. Called after the sessions are rebuilt.</summary>
    private void SchedulePendingCouncilChatRestore()
    {
        try
        {
            if (isDisposed || pendingCouncilChatRestoreRunId is not Guid runId || !CanAttachCouncilChat)
                return;

            pendingCouncilChatRestoreRunId = null;
            TaskRunner.Run(
                nameof(Chat),
                "DeferredCouncilChatRestore",
                async cancellationToken =>
                {
                    if (cancellationToken.IsCancellationRequested || isDisposed)
                        return;
                    if (CouncilLiveSessions.GetSummary(runId)?.IsRunning == true
                        && await AttachToLiveCouncilSessionAsync(runId).ConfigureAwait(false))
                        return;
                    var receipt = await LoadCouncilHistoryReceiptAsync(runId).ConfigureAwait(false);
                    if (receipt is null)
                    {
                        Logger.LogInformation("Deferred Council {RunId} chat restore found no saved transcript.", runId);
                        return;
                    }
                    await RestoreCouncilChatFromSpoolAsync(runId, receipt).ConfigureAwait(false);
                },
                componentLifetimeToken);
        }
        catch (Exception exception)
        {
            Logger.LogWarning(exception, "Resuming a deferred Council chat restore failed.");
        }
    }

    /// <summary>Opens or closes the full answer and provider evidence of one Council lane from the lane board.</summary>
    /// <param name="runId">Council run of the lane.</param>
    /// <param name="activityKey">Lane identity.</param>
    private void ToggleCouncilLaneEvidence(Guid runId, string activityKey)
    {
        try
        {
            if (CouncilEvidencePopupVisible && string.Equals(InspectedCouncilActivity?.ActivityKey, activityKey, StringComparison.Ordinal))
            {
                CouncilEvidencePopupVisible = false;
                InspectedCouncilActivity = null;
            }
            else
            {
                // Lane cards carry bounded projections; the evidence view loads the authoritative server-side lane on demand.
                var activity = CouncilLiveSessions.GetParticipantActivities(runId)
                    .FirstOrDefault(candidate => string.Equals(candidate.ActivityKey, activityKey, StringComparison.Ordinal));
                if (activity is null)
                    return;
                InspectedCouncilActivity = activity;
                CouncilEvidencePopupVisible = true;
            }
            StateHasChanged();
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Inspecting Council lane evidence failed.");
            Notifier.ShowError("ChatToasts", "Council member evidence could not be opened. See local logs.", "Council evidence");
        }
    }

    /// <summary>Only an assistant message containing the exact run marker can identify a saved Council chat.</summary>
    private bool HasCouncilRunMarker(ChatMemoryConversationSnapshot conversation, string marker)
    {
        try
        {
            return conversation.Messages.Any(message => message.Role == ChatMessageRole.Assistant &&
            CouncilText.ContainsText(message.Text, marker, StringComparison.Ordinal));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.HasCouncilRunMarker failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Rebuilds the visible conversation of a recorded Council when no saved chat exists: the original request as the user message and
    /// one Council message carrying the run marker (completed afterwards by <see cref="MaterializeCouncilMessages"/>), exactly like the live chat.
    /// </summary>
    /// <param name="receipt">Durable spool snapshot of the run.</param>
    /// <param name="marker">Exact live-Council marker of the run.</param>
    /// <returns>The conversation messages to restore.</returns>
    private List<BlazorChatMessage> BuildCouncilSpoolChatConversation(CouncilSpoolerSnapshot receipt, string marker)
    {
        try
        {
            var messages = new List<BlazorChatMessage>();
            if (!string.IsNullOrWhiteSpace(receipt.Prompt))
                messages.Add(new BlazorChatMessage(ChatRole.User, receipt.Prompt, new List<AIChatUploadFileInfo>()));
            messages.Add(new BlazorChatMessage(ChatRole.Assistant, marker, new List<AIChatUploadFileInfo>()));
            return messages;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.BuildCouncilSpoolChatConversation failed.");
            throw;
        }
    }

    /// <summary>
    /// Completes Council chat messages whose saved content is only the run marker or an incomplete stream copy (for example after a process
    /// restart, or the copy saved by a second window that only showed the live view). For every assistant message linked to a run that is not
    /// running any more, the most complete source wins: the stored content, the in-memory live transcript of a finished run, or the transcript
    /// rebuilt from the durable Council spool. Running Councils are left unchanged because their live view renders them.
    /// Call it off the renderer dispatcher; it can build multi-megabyte strings.
    /// </summary>
    /// <param name="messages">Conversation messages as stored or restored.</param>
    /// <param name="knownReceipt">Optional spool snapshot that is already loaded, reused for its own run.</param>
    /// <returns>A new message list; unchanged messages keep their original instances.</returns>
    private List<BlazorChatMessage> MaterializeCouncilMessages(IReadOnlyList<BlazorChatMessage> messages, CouncilSpoolerSnapshot? knownReceipt = null)
    {
        try
        {
            var result = new List<BlazorChatMessage>(messages.Count);
            var completed = 0;
            foreach (var message in messages)
            {
                if (message is null)
                    continue;
                if (message.Role != ChatMessageRole.Assistant
                    || !CouncilText.TryExtractMarkedGuid(message.Text, LiveCouncilMessageMarkerPrefix, out var runId)
                    || CouncilLiveSessions.GetSummary(runId) is { IsRunning: true })
                {
                    result.Add(message);
                    continue;
                }

                var marker = $"{LiveCouncilMessageMarkerPrefix}{runId:N} -->";
                var receipts = CouncilSpooler.GetChatSnapshots(runId);
                if (receipts.Count == 0 && knownReceipt is { } known && known.RunId == runId)
                    receipts = [known];
                var spoolTranscript = CouncilText.BuildCouncilChatTranscriptFromSpool(receipts, marker);
                var liveTranscript = CouncilLiveSessions.GetTranscript(runId);
                var content = CouncilText.SelectMostCompleteCouncilMessage(message.Text, marker, liveTranscript, spoolTranscript);
                if (string.Equals(content, message.Text, StringComparison.Ordinal))
                {
                    result.Add(message);
                    continue;
                }

                result.Add(new BlazorChatMessage(ChatRole.Assistant, content, new List<AIChatUploadFileInfo>()));
                completed++;
            }

            if (completed > 0)
                Logger.LogInformation("Completed {CompletedCount} saved Council chat message(s) from the live transcript or the durable Council spool.", completed);
            return result;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.MaterializeCouncilMessages failed.");
            throw;
        }
    }

    /// <summary>Toggles one saved step without repeatedly sending its full content on every Council heartbeat.</summary>
    /// <param name="sortOrder">Step order.</param>
    private void ToggleCouncilEvidenceStep(int sortOrder)
    {
        try
        {
            openedCouncilEvidenceStep = openedCouncilEvidenceStep == sortOrder ? null : sortOrder;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.ToggleCouncilEvidenceStep failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Short saved evidence preview.</summary>
    /// <param name="step">Saved step.</param>
    /// <returns>Bounded display text.</returns>
    private string CouncilEvidencePreview(MultiModelCouncilStep step)
    {
        try
        {
            var value = string.IsNullOrWhiteSpace(step.VisibleContent) ? step.Content : step.VisibleContent;
            return value.Length <= 720 ? value : value[..720] + "… (expand to inspect evidence)";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.CouncilEvidencePreview failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // DevExpress AIChat owns and may cache the message template. A popup placed outside the
    // template therefore owns post-run inspection state independently of message rendering.
    /// <summary>
    /// Stores the internal council evidence popup visible state used by <see cref="Chat"/> while executing its surrounding workflow.
    /// </summary>
    private bool CouncilEvidencePopupVisible;
    /// <summary>
    /// Stores the internal inspected council activity state used by <see cref="Chat"/> while executing its surrounding workflow.
    /// </summary>
    private CouncilLiveParticipantActivitySnapshot? InspectedCouncilActivity;

    /// <summary>Gets unresolved AI/Council review requests that belong to the currently selected Chat/Council session.</summary>
    /// <value>The ordered unresolved collaboration requests projected into the active chat.</value>
    private IReadOnlyList<HumanCollaborationRequest> InlineChatRequests
    {
        get
        {
            var runId = AttachedLiveCouncilRunId ?? RejoinCouncilRunId ?? SelectedCouncilRunId;
            // This is the SAME canonical pending queue shown in Human Collaboration.
            // Sort the active Council first; never hide other pending requests, ASCII role
            // feedback, or non-Council function approvals from the chat-side view.
            return collaborationSnapshot.Requests
                .Where(request => request.DecidedAtUtc is null)
                .OrderBy(request => request.CouncilRunId == runId ? 0 : 1)
                .ThenBy(request => request.RequestedAtUtc)
                .ToList();
        }
    }

    /// <summary>Shows recent decisions from the same persistent queue underneath the Chat review controls.</summary>
    /// <value>The recent chat review decisions value exposed by <see cref="Chat"/>.</value>
    private IReadOnlyList<HumanCollaborationRequest> RecentChatReviewDecisions => collaborationSnapshot.Requests
        .Where(request => request.DecidedAtUtc is not null)
        .OrderByDescending(request => request.DecidedAtUtc)
        .Take(12)
        .ToList();

    private long requestedCollaborationRefresh;
    private long displayedCollaborationRefresh;

    /// <summary>
    /// Refreshes human collaboration for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RefreshHumanCollaborationAsync()
    {
        try
        {
            var refresh = Interlocked.Increment(ref requestedCollaborationRefresh);
            var snapshot = await HumanCollaboration.GetSnapshotAsync(includeResolved: true, take: 200, cancellationToken: componentLifetimeToken)
                .ConfigureAwait(false);
            var activeLiveSessions = CouncilLiveSessions.GetActiveSummaries();
            var activeLiveRunIds = activeLiveSessions.Select(session => session.RunId).ToHashSet();
            var benchmarkArchives = storedBenchmarkArchives;
            try
            {
                benchmarkArchives = await BenchmarkHistory.GetStoredEvidenceAsync(30, componentLifetimeToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Logger.LogWarning(exception, "Could not refresh the archived benchmark list.");
            }

            await InvokeAsync(() =>
            {
                if (isDisposed || refresh <= displayedCollaborationRefresh) return;
                displayedCollaborationRefresh = refresh;
                collaborationSnapshot = snapshot;
                storedBenchmarkArchives = benchmarkArchives;
                if (SelectedCouncilRunId is Guid selectedRunId
                    && collaborationSnapshot.ActiveRuns.All(run => run.RunId != selectedRunId)
                    && !activeLiveRunIds.Contains(selectedRunId)
                    && openedCouncilArchive?.RunId != selectedRunId
                    && !benchmarkArchives.Any(run => run.RunId == selectedRunId)
                    && !CouncilSpooler.GetRecentSummaries(take: 50).Any(run => run.RunId == selectedRunId))
                {
                    SelectedCouncilRunId = null;
                }

                LoadCouncilRunConfiguration(SelectedCouncilRunId);
                StateHasChanged();
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (componentLifetimeToken.IsCancellationRequested || isDisposed)
        {
            // The chat closed while its snapshot was loading.
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not refresh running council participation state; user and model content were omitted.");
        }
    }

    /// <summary>
    /// Handles the active council run changed lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="args">Args value supplied to the chat operation and used when producing its result.</param>
    private void OnActiveCouncilRunChanged(ChangeEventArgs args)
    {
        try
        {
        SelectedCouncilRunId = Guid.TryParse(args.Value?.ToString(), out var runId) ? runId : null;
        LoadCouncilRunConfiguration(SelectedCouncilRunId);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.OnActiveCouncilRunChanged failed.");
            throw;
        }
    }

    /// <summary>
    /// Handles the benchmark started async lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task OnBenchmarkStartedAsync(Guid runId)
    {
        try
        {
        SelectedCouncilRunId = runId;
        RejoinCouncilRunId = runId;
        AttachedLiveCouncilRunId = null;
        attachedLiveCouncilSnapshot = null;
        lastAttachedLiveCouncilUpdatedAtUtc = default;
        await RefreshHumanCollaborationAsync().ConfigureAwait(false);
        var attached = await AttachToLiveCouncilSessionAsync(runId).ConfigureAwait(false);
        await InvokeAsync(StateHasChanged).ConfigureAwait(false);
        if (!attached)
            Logger.LogWarning("Benchmark Council {RunId} started, but the current browser circuit could not attach to its live UI.", runId);
        if (AttachedLiveCouncilRunId != runId)
            return;
        await CloseCouncilOverlaysAsync().ConfigureAwait(false);
        await InvokeAsync(() => Notifier.ShowSuccess(toastName, $"Benchmark Council {ShortCouncilRunId(runId)} is now visible in Chat.", "Benchmark joined")).ConfigureAwait(false);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.OnBenchmarkStartedAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs join council session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task JoinCouncilSessionAsync(Guid runId)
    {
        try
        {
        SelectedCouncilRunId = runId;
        await RejoinSelectedCouncilSessionAsync().ConfigureAwait(false);
        await CloseCouncilOverlaysAsync().ConfigureAwait(false);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.JoinCouncilSessionAsync failed.");
            throw;
        }
    }

    private async Task CloseCouncilOverlaysAsync()
    {
        try
        {
            await InvokeAsync(() => JS.InvokeVoidAsync(
                "localGptChatUi.prepareDirectCouncilStarter", TimeSpan.FromSeconds(1)).AsTask()).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is JSException or OperationCanceledException)
        {
            Logger.LogDebug(exception, "The browser did not acknowledge closing the Council configuration overlays.");
        }
    }

    /// <summary>
    /// Performs rejoin selected council session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RejoinSelectedCouncilSessionAsync()
    {
        try
        {
            Logger.LogDebug("Component method Chat.LiveCouncil.RejoinSelectedCouncilSessionAsync completed.");
            var runId = SelectedCouncilRunId;
            if (runId is not Guid selectedRunId)
            {
                Notifier.ShowWarning(toastName, "Select a Council run to restore its transcript.", "Rejoin Council");
                return;
            }
            if (CouncilLiveSessions.GetSummary(selectedRunId)?.IsRunning != true)
            {
                // A finished Council still has a durable spool transcript. Rejoin must not
                // refuse it just because its server-side execution has ended.
                await OpenSelectedCouncilHistoryAsync().ConfigureAwait(false);
                return;
            }
            if (!CanAttachCouncilChat)
                return;

            RejoinCouncilRunId = selectedRunId;
            // Rejoining the run already projected by this circuit must not force DxAIChat to rebind the
            // complete transcript. The server-owned live-session projection already carries current state;
            // retaining the attachment identity keeps rejoin bounded even after long Council/game streams.
            var attached = false;
            var retryDelays = new[] { 250, 700 };
            for (var attempt = 0; attempt < retryDelays.Length + 1 && !attached; attempt++)
            {
                if (CouncilLiveSessions.GetSummary(selectedRunId)?.IsRunning != true)
                    break;
                attached = await AttachToLiveCouncilSessionAsync(selectedRunId).ConfigureAwait(false);
                if (!attached && attempt < retryDelays.Length && !componentLifetimeToken.IsCancellationRequested && !isDisposed)
                {
                    try
                    {
                        await Task.Delay(retryDelays[attempt], componentLifetimeToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (componentLifetimeToken.IsCancellationRequested || isDisposed)
                    {
                        return;
                    }
                }
            }
            if (RejoinCouncilRunId != selectedRunId)
                return;
            if (!attached)
            {
                // A failed live UI attachment must not strand the user at an empty chat.
                // The last saved checkpoint can still be inspected without restarting Council.
                var receipt = await LoadCouncilHistoryReceiptAsync(selectedRunId, includeBenchmark: CouncilLiveSessions.GetSummary(selectedRunId)?.IsRunning != true).ConfigureAwait(false);
                if (RejoinCouncilRunId != selectedRunId)
                    return;
                openedCouncilArchive = receipt;
                if (openedCouncilArchive is { } checkpoint)
                    await RestoreCouncilChatFromSpoolAsync(selectedRunId, checkpoint).ConfigureAwait(false);
                var stillRunning = CouncilLiveSessions.GetSummary(selectedRunId)?.IsRunning == true;
                await InvokeAsync(() =>
                {
                    if (stillRunning)
                        Notifier.ShowWarning(toastName, "The Council is still server-owned, but this browser circuit could not attach after bounded retries. Reconnect the UI and use Rejoin again; the server run was not stopped.", "Council rejoin interrupted");
                    else
                        Notifier.ShowWarning(toastName, "The Council finished while this browser was rejoining. Refresh the transcript to inspect the completed run.", "Council rejoin finished");
                }).ConfigureAwait(false);
                return;
            }
            openedCouncilArchive = null;
            await InvokeAsync(() => Notifier.ShowSuccess(toastName, $"Rejoined Council {ShortCouncilRunId(selectedRunId)} with live stop, message and transcript controls.", "Council rejoined")).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.RejoinSelectedCouncilSessionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs enable human participation for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task EnableHumanParticipationAsync()
    {
        try
        {
            var current = collaborationSnapshot.Profile;
            var enabled = new HumanCouncilParticipantProfile
            {
                Id = current.Id,
                DisplayName = string.IsNullOrWhiteSpace(current.DisplayName) ? "Human User" : current.DisplayName,
                RoleName = string.IsNullOrWhiteSpace(current.RoleName) ? "Human collaborator" : current.RoleName,
                Expertise = current.Expertise,
                WorkingStyle = current.WorkingStyle,
                IsEnabled = true,
                ProfileVersion = Math.Max(1, current.ProfileVersion),
                UpdatedAtUtc = DateTime.UtcNow,
                UpdatedBy = string.IsNullOrWhiteSpace(current.DisplayName) ? "Human User" : current.DisplayName
            };
            var activeRun = ActiveCouncilRun;
            var activeRunId = activeRun?.RunId ?? ActiveLiveCouncilSession?.RunId;
            using var humanScope = HumanAmbientContext.PushHumanInteraction(
                RuntimePolicy.GetGuid("LocalHumanProfileId"),
                enabled.DisplayName,
                nameof(Chat),
                councilRunId: activeRunId,
                councilRound: activeRun?.CurrentRound ?? 0,
                phase: activeRun?.Phase ?? "Enable human Council participation");
            await HumanCollaboration.SaveProfileAsync(enabled).ConfigureAwait(false);
            Notifier.ShowSuccess(toastName, "You can now contribute to the selected running Council heartbeat.", "Human participation enabled");
            await RefreshHumanCollaborationAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not enable the local human council participant profile.");
            Notifier.ShowError(toastName, "Human participation could not be enabled. Review LocalGPT logs.", "Human participation");
        }
    }

    /// <summary>
    /// Performs queue running council contribution for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task QueueRunningCouncilContributionAsync()
    {
        var activeRun = ActiveCouncilRun;
        var activeRunId = activeRun?.RunId ?? ActiveLiveCouncilSession?.RunId;
        if (activeRunId is not Guid councilRunId || string.IsNullOrWhiteSpace(RunningCouncilContribution))
            return;
        if (!collaborationSnapshot.Profile.IsEnabled)
        {
            Notifier.ShowInfo(toastName, "Enable your Human Council Participant profile in the Human team panel first.", "Take Part");
            return;
        }

        var content = RunningCouncilContribution.Trim();
        try
        {
            using var humanScope = HumanAmbientContext.PushHumanInteraction(
                RuntimePolicy.GetGuid("LocalHumanProfileId"),
                collaborationSnapshot.Profile.DisplayName,
                nameof(Chat),
                councilRunId: councilRunId,
                councilRound: activeRun?.CurrentRound ?? 0,
                phase: activeRun?.Phase ?? "Rejoined live Council");
            await HumanCollaboration.QueueContributionAsync(councilRunId, content).ConfigureAwait(false);
            RunningCouncilContribution = string.Empty;
            Notifier.ShowSuccess(toastName, "Your message will enter the next council heartbeat without cancelling the current model.", "Human council contribution");
            ComponentActivity.RecordInformation(nameof(Chat), "QueueHumanContribution", "A human peer contribution was queued for the next active council heartbeat.");
            await RefreshHumanCollaborationAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not queue a human council contribution from Chat; content was omitted from logs.");
            Notifier.ShowError(toastName, ex is InvalidOperationException ? ex.Message : "The contribution could not be queued. Review LocalGPT logs.", "Human council contribution");
            ComponentActivity.RecordFailure(nameof(Chat), "QueueHumanContribution", ex);
        }
    }


    /// <summary>
    /// Performs queue live council user message for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="councilRunId">The run displayed when the user sent the message.</param>
    /// <param name="content">Content value supplied to the chat operation and used when producing its result.</param>
    /// <param name="files">Live council upload file dependency used by the chat workflow to provide the corresponding application capability.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    [JSInvokable]
    public async Task<bool> QueueLiveCouncilUserMessageAsync(Guid councilRunId, string content, IReadOnlyList<LiveCouncilUploadFile>? files)
    {
        var activeRun = ActiveCouncilRun;
        var uploadedFiles = files?.Where(file => file is not null && !string.IsNullOrWhiteSpace(file.Name)).ToList() ?? [];
        if (ActiveLiveCouncilSession?.RunId != councilRunId || (string.IsNullOrWhiteSpace(content) && uploadedFiles.Count == 0) || isDisposed)
            return false;

        try
        {
            using var humanScope = HumanAmbientContext.PushHumanInteraction(
                RuntimePolicy.GetGuid("LocalHumanProfileId"),
                string.IsNullOrWhiteSpace(collaborationSnapshot.Profile.DisplayName)
                    ? "Human User"
                    : collaborationSnapshot.Profile.DisplayName,
                nameof(Chat),
                councilRunId: councilRunId,
                councilRound: activeRun?.CurrentRound ?? 0,
                phase: activeRun?.Phase ?? "Rejoined live Council");

            var normalizedContent = string.IsNullOrWhiteSpace(content) ? "Please review the attached files." : content.Trim();
            var deliveredContent = normalizedContent;
            ChatUploadWorkspaceResult? uploadWorkspace = null;
            if (uploadedFiles.Count > 0)
            {
                liveCouncilUploadStatus = $"Receiving and indexing {uploadedFiles.Count:n0} attachment(s). The Council remains running; extracted source will be available for on-demand reading.";
                var conversationId = ActiveConversationId;
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
                var workspaceInputs = uploadedFiles.Select(file => new ChatUploadWorkspaceInputFile(
                    file.Name.Trim(),
                    string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType.Trim(),
                    file.SizeBytes > 0 ? file.SizeBytes : file.Data.LongLength,
                    file.Data)).ToArray();
                uploadWorkspace = await ChatUploadWorkspaces.CreateWorkspaceAsync(
                    normalizedContent,
                    workspaceInputs,
                    componentLifetimeToken,
                    conversationId).ConfigureAwait(false);
                if (ActiveConversationId == conversationId) RememberMedia(conversationId, workspaceInputs);
                deliveredContent = $"{normalizedContent}\n\n{CouncilText.BuildUploadWorkspaceSystemPrompt(uploadWorkspace, Logger)}";
            }

            if (ActiveLiveCouncilSession?.RunId != councilRunId || isDisposed)
                return false;

            liveCouncilUploadStatus = string.Empty;
            await HumanCollaboration.QueueUserMessageAsync(
                councilRunId,
                deliveredContent,
                componentLifetimeToken).ConfigureAwait(false);

            var displayContent = BuildLiveCouncilUserDisplayContent(
                normalizedContent,
                uploadWorkspace?.Files.Select(file => file.RelativePath) ?? uploadedFiles.Select(file => file.Name));
            CouncilLiveSessions.AppendUserMessage(councilRunId, displayContent);

            var chatMessage = new BlazorChatMessage(
                ChatRole.User,
                displayContent,
                new List<AIChatUploadFileInfo>());
            await InvokeAsync(async () =>
            {
                if (isDisposed || AttachedLiveCouncilRunId != councilRunId)
                    return;

                PendingLiveCouncilUserMessages.Add(chatMessage);
                if (ChatClientProvider?.SelectedSession is { } session)
                {
                    session.Messages.Add(chatMessage);
                    canonicalConversationMessages.Clear();
                    canonicalConversationMessages.AddRange(session.Messages);
                    LoadSelectedSessionMessages();
                    StateHasChanged();
                    await PersistMessagesAsync(session.Messages.ToList(), force: true, showToast: false,
                        expectedCouncilRunId: councilRunId);
                }
            }).ConfigureAwait(false);

            ComponentActivity.RecordInformation(
                nameof(Chat),
                "QueueLiveCouncilUserMessage",
                uploadedFiles.Count > 0
                    ? $"A direct user message with {uploadedFiles.Count} upload(s) was accepted into a new chat upload workspace for the running Council."
                    : "A direct user message was accepted for immediate model interruption/resume and subsequent Council context.");
            await RefreshHumanCollaborationAsync().ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (componentLifetimeToken.IsCancellationRequested || isDisposed)
        {
            liveCouncilUploadStatus = string.Empty;
            return false;
        }
        catch (Exception ex)
        {
            liveCouncilUploadStatus = string.Empty;
            Logger.LogError(ex, "Could not queue a direct user message or upload from the active Chat composer; content was omitted from logs.");
            ComponentActivity.RecordFailure(nameof(Chat), "QueueLiveCouncilUserMessage", ex);
            Notifier.ShowError(
                toastName,
                ex is InvalidOperationException ? ex.Message : "The message or attached files could not be added to the running Council. Review LocalGPT logs.",
                "Council user message");
            return false;
        }
    }

    /// <summary>
    /// Builds the visible user-message content used while a live upload workspace is already participating in a Council run.
    /// </summary>
    /// <param name="content">Content value supplied to the chat operation and used when producing its result.</param>
    /// <param name="fileNames">String dependency used by the chat workflow to provide the corresponding application capability.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildLiveCouncilUserDisplayContent(string content, IEnumerable<string> fileNames)
    {
        try
        {
        return CouncilText.BuildAttachmentPresentation(content, fileNames);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.BuildLiveCouncilUserDisplayContent failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs run UI action for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="action">Action value supplied to the chat operation and used when producing its result.</param>
    /// <param name="operation">Operation value supplied to the chat operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task RunUiActionAsync(Func<Task> action, string operation)
    {
        ArgumentNullException.ThrowIfNull(action);
        ComponentActivity.RecordInformation(nameof(Chat), operation, "The chat UI operation started.");
        try
        {
            await action().ConfigureAwait(false);
            ComponentActivity.RecordInformation(nameof(Chat), operation, "The chat UI operation completed.");
        }
        catch (OperationCanceledException)
        {
            Logger.LogInformation("Chat UI operation {Operation} was cancelled.", operation);
            ComponentActivity.RecordWarning(nameof(Chat), operation, "The chat UI operation was cancelled.");
            Notifier.ShowWarning(toastName, "The operation was cancelled.", "Operation cancelled");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Chat UI operation {Operation} failed; prompt, model output, and preset content were omitted from logs.", operation);
            ComponentActivity.RecordFailure(nameof(Chat), operation, ex);
            Notifier.ShowError(toastName, "The operation failed. See local application logs for technical details.", "Operation failed");
        }
    }


    /// <summary>
    /// Handles the council live session changed lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    private void OnCouncilLiveSessionChanged(Guid runId)
    {
        try
        {
            Logger.LogDebug("Component method Chat.LiveCouncil.OnCouncilLiveSessionChanged completed.");
            if (isDisposed)
                return;

            var attachedToChangedRun = IsCouncilAttachmentRequested(runId);
            if (!attachedToChangedRun || (ownsLiveCouncilStream && AttachedLiveCouncilRunId == runId))
            {
                ScheduleLiveCouncilListRefresh();
                return;
            }

            if (Interlocked.Exchange(ref liveCouncilRefreshScheduled, 1) != 0)
                return;

            try
            {
                TaskRunner.Run(
                    nameof(Chat),
                    "RefreshAttachedLiveCouncilSession",
                    async cancellationToken =>
                    {
                        try
                        {
                            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
                            if (cancellationToken.IsCancellationRequested || isDisposed)
                                return;
                            await AttachToLiveCouncilSessionAsync(runId).ConfigureAwait(false);
                        }
                        finally
                        {
                            Interlocked.Exchange(ref liveCouncilRefreshScheduled, 0);
                            ScheduleLiveCouncilListRefresh();
                            if (!isDisposed && IsCouncilAttachmentRequested(runId)
                                && CouncilLiveSessions.GetSummary(runId) is { } latest
                                && latest.IsRunning
                                && latest.UpdatedAtUtc > lastAttachedLiveCouncilUpdatedAtUtc)
                            {
                                OnCouncilLiveSessionChanged(runId);
                            }
                        }
                    },
                    componentLifetimeToken);
            }
            catch (ObjectDisposedException) when (isDisposed)
            {
                Interlocked.Exchange(ref liveCouncilRefreshScheduled, 0);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.OnCouncilLiveSessionChanged failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs schedule live council list refresh for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    private void ScheduleLiveCouncilListRefresh()
    {
        try
        {
            Logger.LogDebug("Component method Chat.LiveCouncil.ScheduleLiveCouncilListRefresh completed.");
            if (isDisposed || Interlocked.Exchange(ref liveCouncilListRefreshScheduled, 1) != 0)
                return;

            try
            {
                TaskRunner.Run(
                    nameof(Chat),
                    "RefreshLiveCouncilSessionList",
                    async cancellationToken =>
                    {
                        try
                        {
                            // Debounce nonessential session-picker renders during high-frequency Council streaming.
                            await Task.Delay(1500, cancellationToken).ConfigureAwait(false);
                            if (cancellationToken.IsCancellationRequested || componentLifetimeToken.IsCancellationRequested || isDisposed || !interactiveAttached)
                                return;
                            try
                            {
                                await InvokeAsync(() =>
                                {
                                    // Dispatcher entry does not guarantee the owning circuit survived the delay.
                                    if (cancellationToken.IsCancellationRequested || isDisposed || !interactiveAttached)
                                        return;
                                    var runningIds = RunningLiveCouncilSessions.Select(session => session.RunId).ToArray();
                                    if (lastRenderedLiveCouncilIds.SequenceEqual(runningIds))
                                        return;
                                    lastRenderedLiveCouncilIds = runningIds;
                                    StateHasChanged();
                                }).ConfigureAwait(false);
                            }
                            catch (ObjectDisposedException exception)
                            {
                                // The DI circuit can be disposed by the renderer before this component's
                                // synchronous Dispose callback updates isDisposed. This is a terminal
                                // refresh race, not a reason to crash the entire Blazor tab.
                                Logger.LogWarning(exception, "Skipped Council list refresh because the interactive renderer's service scope was disposed.");
                            }
                            catch (InvalidOperationException) when (isDisposed || cancellationToken.IsCancellationRequested)
                            {
                                Logger.LogDebug("Skipped Council list refresh after Chat renderer disconnection.");
                            }
                        }
                        finally
                        {
                            Interlocked.Exchange(ref liveCouncilListRefreshScheduled, 0);
                        }
                    },
                    componentLifetimeToken);
            }
            catch (ObjectDisposedException) when (isDisposed)
            {
                Interlocked.Exchange(ref liveCouncilListRefreshScheduled, 0);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.ScheduleLiveCouncilListRefresh failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsCouncilAttachmentRequested(Guid runId)
    {
        try
        {
            return (RejoinCouncilRunId ?? AttachedLiveCouncilRunId) == runId;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.IsCouncilAttachmentRequested failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool CanAttachCouncilChat => chatRuntimeStarted && DxAiChat is not null
        && ChatClientProvider?.AvailableChatClients.Any(session =>
            string.Equals(session.Name, Catalog.CouncilSessionName, StringComparison.OrdinalIgnoreCase)) == true;

    /// <summary>Attaches the current browser circuit to server-owned Council state.</summary>
    /// <param name="runId">Identifier of the Council run to attach.</param>
    /// <param name="reloadChatControl">Whether the DevExpress chat message collection must be rebound for this circuit.</param>
    /// <returns><see langword="true"/> when the attachment was established; otherwise <see langword="false"/>.</returns>
    private async Task<bool> AttachToLiveCouncilSessionAsync(Guid runId, bool reloadChatControl = false)
    {
        if (isDisposed || !IsCouncilAttachmentRequested(runId) || DxAiChat is null || ChatClientProvider is null)
            return false;

        var gateEntered = false;
        try
        {
            var gateAcquired = await liveCouncilAttachGate.WaitAsync(TimeSpan.FromSeconds(3), componentLifetimeToken).ConfigureAwait(false);
            if (!gateAcquired)
            {
                Logger.LogWarning("Timed out waiting for the live Council attachment gate for run {RunId}; the server-owned run remains active and a later bounded rejoin may retry.", runId);
                return false;
            }
            gateEntered = true;
            if (isDisposed || !IsCouncilAttachmentRequested(runId) || DxAiChat is null || ChatClientProvider is null)
                return false;

            var snapshot = CouncilLiveSessions.GetAttachmentSnapshot(runId);
            if (snapshot is null)
                return false;
            var runConfigurationSnapshot = CouncilRunConfigurations.Get(runId);

            var firstAttachmentToRun = AttachedLiveCouncilRunId != runId;
            if (!firstAttachmentToRun && !reloadChatControl
                && snapshot.UpdatedAtUtc == lastAttachedLiveCouncilUpdatedAtUtc
                && attachedLiveCouncilSnapshot?.RunId == runId)
            {
                return true;
            }

            var shouldReloadChatControl = reloadChatControl || firstAttachmentToRun;
            var composerDraft = string.Empty;
            if (!firstAttachmentToRun && shouldReloadChatControl)
            {
                try
                {
                    string? capturedComposerDraft = null;
                    await InvokeAsync(async () =>
                    {
                        capturedComposerDraft = await JS.InvokeAsync<string>("localGptChatUi.readComposerDraft", TimeSpan.FromSeconds(1)).ConfigureAwait(true);
                    }).ConfigureAwait(false);
                    composerDraft = capturedComposerDraft ?? string.Empty;
                }
                catch (JSDisconnectedException exception)
                {
                    Logger.LogDebug(exception, "Council composer draft unavailable during reconnect; proceeding with server-owned transcript attachment.");
                }
                catch (TaskCanceledException) when (componentLifetimeToken.IsCancellationRequested || isDisposed)
                {
                    return false;
                }
                catch (Exception exception) when (exception is JSException or OperationCanceledException)
                {
                    Logger.LogDebug(exception, "The live Council composer draft was not available before the circuit attachment.");
                }
            }

            var councilSession = ChatClientProvider.AvailableChatClients
                .FirstOrDefault(session => string.Equals(session.Name, Catalog.CouncilSessionName, StringComparison.OrdinalIgnoreCase));
            if (councilSession is null)
                return false;

            var marker = $"{LiveCouncilMessageMarkerPrefix}{runId:N} -->";
            bool ContainsRunMarker(IEnumerable<BlazorChatMessage> messages) => messages.Any(message =>
                message.Role == ChatMessageRole.Assistant &&
                CouncilText.ContainsText(message.Text, marker, StringComparison.Ordinal));

            ChatMemoryConversationSnapshot? restoredConversation = null;
            var needsSavedConversation = firstAttachmentToRun && ActiveConversationId is null;
            if (needsSavedConversation ||
                (firstAttachmentToRun && !ContainsRunMarker(ChatClientProvider.SelectedSession?.Messages ?? [])))
            {
                try
                {
                    var conversationId = await ChatMemory.FindCouncilConversationIdAsync(
                        marker, councilSession.Name, componentLifetimeToken).ConfigureAwait(false);
                    if (conversationId is Guid id && IsCouncilAttachmentRequested(runId))
                        restoredConversation = await ChatMemory.LoadConversationAsync(id, componentLifetimeToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (componentLifetimeToken.IsCancellationRequested || isDisposed)
                {
                    return false;
                }
                catch (Exception exception)
                {
                    Logger.LogWarning(exception, "Could not restore matching saved chat during Council rejoin {RunId}; server-owned Council transcript remains available.", runId);
                }
            }

            // A running Council is represented in DevExpress by a tiny marker only. The Razor template
            // reads transcript and participant lanes directly from the server-owned live-session service.
            // When the run finishes, materialize the transcript once so persisted chat history remains complete.
            var completedTranscript = snapshot.IsRunning ? string.Empty : CouncilText.SelectMostCompleteCouncilMessage(
                string.Empty, marker, CouncilLiveSessions.GetTranscript(runId),
                CouncilText.BuildCouncilChatTranscriptFromSpool(CouncilSpooler.GetChatSnapshots(runId), marker));
            var assistantContent = snapshot.IsRunning || string.IsNullOrWhiteSpace(completedTranscript)
                ? marker
                : completedTranscript;

            var applied = false;
            await InvokeAsync(() =>
            {
                if (isDisposed || !IsCouncilAttachmentRequested(runId))
                    return;

                if (firstAttachmentToRun)
                {
                    var current = ChatClientProvider.SelectedSession;
                    var retainsCurrentConversation = current is not null && ContainsRunMarker(current.Messages);
                    if (retainsCurrentConversation && current is { } restoredChatSession
                        && !ReferenceEquals(restoredChatSession, councilSession))
                    {
                        var restoredMessages = restoredChatSession.Messages.ToList();
                        var visibleMessages = councilSession.Messages.ToList();
                        if (!ContainsRunMarker(visibleMessages))
                            visibleMessages.Clear();

                        var overlap = 0;
                        for (var count = Math.Min(restoredMessages.Count, visibleMessages.Count); count > 0; count--)
                        {
                            if (!restoredMessages.TakeLast(count).Zip(visibleMessages.Take(count))
                                .All(pair => pair.First.Role == pair.Second.Role
                                    && string.Equals(pair.First.Text, pair.Second.Text, StringComparison.Ordinal)))
                                continue;
                            overlap = count;
                            break;
                        }

                        councilSession.Messages.Clear();
                        councilSession.Messages.AddRange(restoredMessages);
                        councilSession.Messages.AddRange(visibleMessages.Skip(overlap));
                    }
                    else if (!retainsCurrentConversation)
                    {
                        councilSession.Messages.Clear();
                        ActiveConversationId = restoredConversation?.Id;
                        if (restoredConversation is not null)
                        {
                            councilSession.Messages.AddRange(restoredConversation.Messages);
                            SessionContext.Restore(new ChatSessionContextSnapshot(
                                restoredConversation.Id, restoredConversation.ProjectId, restoredConversation.ProjectVersionId,
                                SessionContext.ApplicationVersion));
                        }
                        else
                        {
                            SessionContext.SetConversation(null);
                        }
                        SelectedConversation = SavedConversations.FirstOrDefault(item => item.Id == ActiveConversationId);
                        lastSavedSignature = string.Empty;
                    }
                    PendingLiveCouncilUserMessages.Clear();
                    RunningCouncilContribution = string.Empty;
                    liveCouncilUploadStatus = string.Empty;
                }

                AttachedLiveCouncilRunId = runId;
                RejoinCouncilRunId = runId;
                ownsLiveCouncilStream = false;
                lastAttachedLiveCouncilUpdatedAtUtc = snapshot.UpdatedAtUtc;
                attachedLiveCouncilSnapshot = snapshot;
                SelectedCouncilRunId = runId;
                LoadCouncilRunConfiguration(runId);
                if (runConfigurationSnapshot is { IsRunning: true })
                    ApplyRejoinedCouncilPreparationSnapshot(runConfigurationSnapshot);
                ChatClientProvider.SelectedSession = councilSession;
                hasUserSelectedSession = true;

                var replacement = new BlazorChatMessage(ChatRole.Assistant, assistantContent, new List<AIChatUploadFileInfo>());
                var markerMessageIndices = councilSession.Messages
                    .Select((message, index) => new { message, index })
                    .Where(item => item.message.Role == ChatMessageRole.Assistant
                        && CouncilText.ContainsText(item.message.Text, marker, StringComparison.Ordinal))
                    .Select(item => item.index)
                    .ToList();
                var messageIndex = markerMessageIndices.FirstOrDefault(-1);
                for (var duplicateIndex = markerMessageIndices.Count - 1; duplicateIndex >= 1; duplicateIndex--)
                    councilSession.Messages.RemoveAt(markerMessageIndices[duplicateIndex]);

                var initiatingMessageAlreadyPresent = messageIndex > 0
                    && councilSession.Messages[messageIndex - 1].Role == ChatMessageRole.User
                    && string.Equals(councilSession.Messages[messageIndex - 1].Text, snapshot.UserMessage, StringComparison.Ordinal);
                if (!string.IsNullOrWhiteSpace(snapshot.UserMessage) && !initiatingMessageAlreadyPresent)
                {
                    var userMessage = new BlazorChatMessage(ChatRole.User, snapshot.UserMessage, new List<AIChatUploadFileInfo>());
                    if (messageIndex >= 0)
                    {
                        councilSession.Messages.Insert(messageIndex, userMessage);
                        messageIndex++;
                    }
                    else
                    {
                        councilSession.Messages.Add(userMessage);
                    }
                }

                if (messageIndex >= 0)
                    councilSession.Messages[messageIndex] = replacement;
                else
                {
                    councilSession.Messages.Add(replacement);
                    messageIndex = councilSession.Messages.Count - 1;
                }

                var insertionIndex = messageIndex + 1;
                foreach (var additionalUserMessage in snapshot.AdditionalUserMessages)
                {
                    var existingIndex = councilSession.Messages.FindIndex(
                        insertionIndex,
                        message => message.Role == ChatMessageRole.User
                            && string.Equals(message.Text, additionalUserMessage, StringComparison.Ordinal));
                    if (existingIndex >= 0)
                    {
                        insertionIndex = existingIndex + 1;
                        continue;
                    }
                    councilSession.Messages.Insert(insertionIndex++, new BlazorChatMessage(ChatRole.User, additionalUserMessage, new List<AIChatUploadFileInfo>()));
                }

                // The Council session is authoritative while rejoined. Keep the reusable conversation cache in
                // lock-step before DevExpress is rebound; otherwise a later human send can reload the stale cache
                // and make the visible transcript disappear until a full page refresh/rejoin.
                canonicalConversationMessages.Clear();
                canonicalConversationMessages.AddRange(councilSession.Messages);

                if (shouldReloadChatControl && ReferenceEquals(ChatClientProvider.SelectedSession, councilSession) && DxAiChat is not null)
                    DxAiChat.LoadMessages(councilSession.Messages);
                applied = true;
                StateHasChanged();
            }).ConfigureAwait(false);

            if (!applied || !IsCouncilAttachmentRequested(runId))
                return false;

            if (!firstAttachmentToRun && shouldReloadChatControl && !string.IsNullOrWhiteSpace(composerDraft))
            {
                try
                {
                    await InvokeAsync(() => JS.InvokeVoidAsync("localGptChatUi.restoreComposerDraft", TimeSpan.FromSeconds(1), composerDraft).AsTask()).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is JSDisconnectedException or JSException or OperationCanceledException)
                {
                    Logger.LogDebug(exception, "The live Council composer draft could not be restored after circuit attachment.");
                }
            }

            if (!snapshot.IsRunning && !string.IsNullOrWhiteSpace(completedTranscript))
                await PersistCurrentConversationAsync(force: true, showToast: false).ConfigureAwait(false);

            return true;
        }
        catch (OperationCanceledException) when (componentLifetimeToken.IsCancellationRequested || isDisposed)
        {
            return false;
        }
        catch (JSDisconnectedException)
        {
            return false;
        }
        catch (InvalidOperationException exception) when (isDisposed || componentLifetimeToken.IsCancellationRequested)
        {
            Logger.LogDebug(exception, "The browser circuit ended while attaching to Council {RunId}.", runId);
            return false;
        }
        catch (Exception exception)
        {
            Logger.LogError(exception, "Attaching Chat to live Council {RunId} failed; transcript content was omitted.", runId);
            return false;
        }
        finally
        {
            if (gateEntered)
                liveCouncilAttachGate.Release();
        }
    }

    /// <summary>
    /// Stops active council run for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    [JSInvokable]
    public async Task<bool> StopActiveCouncilRunAsync()
    {
        try
        {
            return ActiveLiveCouncilSession is { } session && await StopCouncilRunAsync(session.RunId).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.StopActiveCouncilRunAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<bool> StopCouncilRunAsync(Guid runId)
    {
        try
        {
            Logger.LogDebug("Component method Chat.LiveCouncil.StopActiveCouncilRunAsync completed.");
            if (ActiveLiveCouncilSession?.RunId != runId || isDisposed)
                return false;

            var cancelled = CouncilLiveSessions.Cancel(runId);
            if (!cancelled)
                return false;

            ComponentActivity.RecordWarning(nameof(Chat), "StopCouncilRun", "The user explicitly stopped the active Council run.");
            await InvokeAsync(StateHasChanged).ConfigureAwait(false);
            try
            {
                await JS.InvokeVoidAsync("localGptChatUi.refreshCouncilComposer",
                    ActiveLiveCouncilSession?.RunId).ConfigureAwait(false);
            }
            catch (JSDisconnectedException)
            {
                // The cancellation already reached the Council runtime; the browser circuit closed before UI acknowledgement.
            }
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.StopCouncilRunAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Task StopChecklistRunAsync(Guid runId)
    {
        try
        {
            return ActiveLiveCouncilSession?.RunId == runId ? StopSelectedCouncilSessionAsync() : Task.CompletedTask;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.StopChecklistRunAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Stops selected council session for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task StopSelectedCouncilSessionAsync()
    {
        try
        {
        if (ActiveLiveCouncilSession is { } session && await StopCouncilRunAsync(session.RunId).ConfigureAwait(false))
        {
            Notifier.ShowSuccess(toastName, "The selected Council run received an explicit stop request.", "Council stopped");
            await RefreshHumanCollaborationAsync().ConfigureAwait(false);
        }
        else
        {
            Notifier.ShowError(toastName, "No running Council session was available to stop.", "Stop Council");
        }
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.StopSelectedCouncilSessionAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs skip current council round for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    private Task SkipCurrentCouncilRoundAsync()
    {
        try
        {
        var runId = ActiveLiveCouncilSession?.RunId;
        if (runId is not Guid activeRunId)
        {
            Notifier.ShowError(toastName, "No running Council round is available to skip.", "Skip round");
            return Task.CompletedTask;
        }

        if (CouncilRunConfigurations.RequestSkipCurrentRound(activeRunId))
        {
            ComponentActivity.RecordWarning(nameof(Chat), "SkipCouncilRound", "The user skipped the current Council round; other running sessions were not changed.");
            Notifier.ShowSuccess(toastName, "The current Council round is stopping. The run will continue with its next phase.", "Round skipped");
        }
        else
        {
            Notifier.ShowError(toastName, "The selected Council has already left that round or is no longer running.", "Skip round");
        }

        return Task.CompletedTask;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.SkipCurrentCouncilRoundAsync failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs live council running title for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="session">Session value supplied to the chat operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string LiveCouncilRunningTitle(CouncilLiveSessionSummary session)
    {
        try
        {
        return CouncilText.FormatLiveCouncilRunningTitle(
            L("Chat.LiveCouncil.Running", "Council {id} is still running. Waiting for the next streamed update…"),
            ShortCouncilRunId(session.RunId),
            Logger);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.LiveCouncilRunningTitle failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs live council running detail for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="session">Session value supplied to the chat operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string LiveCouncilRunningDetail(CouncilLiveSessionSummary session)
    {
        try
        {
        var elapsed = DateTime.UtcNow - session.StartedAtUtc;
        if (elapsed < TimeSpan.Zero)
            elapsed = TimeSpan.Zero;
        var elapsedText = elapsed.TotalHours >= 1
            ? $"{(int)elapsed.TotalHours}h {elapsed.Minutes:00}m {elapsed.Seconds:00}s"
            : $"{elapsed.Minutes:00}m {elapsed.Seconds:00}s";
        var status = string.IsNullOrWhiteSpace(session.StatusMessage)
            ? L("Chat.LiveCouncil.DefaultStatus", "Waiting for local model or tool output; heartbeat updates stay outside member text.")
            : session.StatusMessage;
        return CouncilText.FormatLiveCouncilElapsedStatus(
            L("Chat.LiveCouncil.ElapsedStatus", "Running for {elapsed} · {status}"),
            elapsedText,
            status,
            Logger);
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.LiveCouncilRunningDetail failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs short council run identifier for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ShortCouncilRunId(Guid runId)
    {
        try
        {
            return runId.ToString("N")[..8];
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.ShortCouncilRunId failed.");
            throw;
        }
    }

    /// <summary>Gets the caption of the Live Council feed button that shows or hides the rendered transcript in the feed.</summary>
    /// <value>The button text matching the current feed transcript visibility.</value>
    private string LiveFeedTranscriptToggleText => liveFeedTranscriptVisible ? "Hide transcript in this feed" : "Show transcript in this feed";

    /// <summary>Shows or hides the rendered ordered transcript inside the Live Council feed.</summary>
    private void ToggleLiveFeedTranscript()
    {
        try
        {
            liveFeedTranscriptVisible = !liveFeedTranscriptVisible;
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.ToggleLiveFeedTranscript failed.");
            throw;
        }
    }

    /// <summary>
    /// Resolves live council message for <see cref="Chat"/>, keeping the operation consistent with the state and invariants of the surrounding chat workflow.
    /// </summary>
    /// <param name="content">Content value supplied to the chat operation and used when producing its result.</param>
    /// <returns>The council live session summary produced by the operation.</returns>
    private CouncilLiveSessionSummary? ResolveLiveCouncilMessage(string? content)
    {
        try
        {
        if (string.IsNullOrWhiteSpace(content))
            return null;

        return CouncilText.TryExtractMarkedGuid(content, LiveCouncilMessageMarkerPrefix, out var runId)
            ? CouncilLiveSessions.GetSummary(runId)
            : null;
    
        }
        catch (Exception __componentMethodException)
        {
            Logger.LogError(__componentMethodException, "Component method Chat.LiveCouncil.ResolveLiveCouncilMessage failed.");
            throw;
        }
    }

    /// <summary>
    /// Handles the human collaboration changed lifecycle or event notification for <see cref="Chat"/>, updating the state required by the surrounding workflow.
    /// </summary>
    private void OnHumanCollaborationChanged()
    {
        try
        {
            Logger.LogDebug("Component method Chat.LiveCouncil.OnHumanCollaborationChanged completed.");
            if (isDisposed)
                return;

            try
            {
                TaskRunner.Run(
                    nameof(Chat),
                    "RefreshHumanCollaboration",
                    _ => RefreshHumanCollaborationAsync(),
                    componentLifetimeToken);
            }
            catch (ObjectDisposedException) when (isDisposed)
            {
                // A collaboration event raced with circuit disposal.
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("Chat.OnHumanCollaborationChanged failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Releases resources owned by <see cref="Chat"/> and leaves the chat workflow in a safely disposed state.
    /// </summary>
    public void Dispose()
    {
        try
        {
            if (isDisposed)
                return;

            // A prerender-only instance has never owned an interactive Council session.
            // Do not persist uninitialized UI settings or change circuit-scoped ASCII
            // presentation state when that preparatory instance is disposed.
            if (interactiveAttached)
            {
                // Incomplete interactive initialization must not replace saved choices
                // with defaults simply because the user navigated away early.
                if (initialStateReady)
                    SavePreparationConfiguration();
                showGameConsole = false;
                UpdateAsciiExperienceState();
            }
            isDisposed = true;
            if (interactiveCouncilSubscriptionsAttached)
            {
                interactiveCouncilSubscriptionsAttached = false;
                HumanCollaboration.Changed -= OnHumanCollaborationChanged;
                CouncilLiveSessions.Changed -= OnCouncilLiveSessionChanged;
                CouncilRunConfigurations.Changed -= OnCouncilRunConfigurationChanged;
            }
            componentLifetimeCts.Cancel();
            if (interactiveAttached && DxAiChat is not null)
            {
                try
                {
                    SaveMessagesForSelectedSession(DxAiChat.SaveMessages());
                    Logger.LogDebug($"{nameof(Dispose)} captured the final DXAiChat messages before disposal.");
                }
                catch (OperationCanceledException ex)
                {
                    Logger.LogDebug(ex, $"{nameof(Dispose)} skipped final message capture because disposal was cancelled.");
                }
                catch (InvalidOperationException ex) when (isDisposed)
                {
                    Logger.LogDebug(ex, $"{nameof(Dispose)} skipped final message capture because the renderer was already shutting down.");
                }
            }
            chatInteropReference?.Dispose();
            chatInteropReference = null;
            componentLifetimeCts.Dispose();
            Logger.LogDebug($"{nameof(Dispose)} completed Chat component disposal.");
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, $"{nameof(Dispose)} failed; conversation content was omitted from logs.");
            ComponentActivity.RecordFailure(nameof(Chat), "Dispose", ex);
        }
    }

    
    }
}
