using LocalGPT.BusinessObjects;
using Microsoft.JSInterop;

namespace LocalGPT.Components.Pages
{
    /// <summary>
    /// Renders the chat Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
    /// </summary>
    public partial class Chat
    {
        private Components.Shared.UploadProcessingAdvisor? mediaAdvisor;
        private Guid? mediaConversation;
        private ChatUploadWorkspaceInputFile[] turnMedia = [];
        private void RememberMedia(Guid? owner, ChatUploadWorkspaceInputFile[] files)
        {
            try
            {
                mediaConversation = owner;
                turnMedia = files.Where(f => MediaDelivery.MediaType(f) != null).Distinct().ToArray();
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                Logger.LogError("Chat.RememberMedia failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        private void ReviewOcrStory(string text)
        {
            try
            {
                if (fileDelivery != null && (mediaReviewConversation == null || mediaReviewConversation == ActiveConversationId))
                    fileDelivery.ReviewStory(text);
                else modelStatus = "Return to the original chat before preparing a Story.";
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                Logger.LogError("Chat.ReviewOcrStory failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        private Guid? mediaReviewConversation;
        private async Task ReviewCapturedMediaAsync(OneWireWorkItem item)
        {
            try
            {
                if (ActiveConversationId is not Guid owner || item.DocumentConversationId != owner ||
                    item.DocumentBytes is not { Length: > 0 } bytes || item.DocumentMimeType == null ||
                    !(item.SupportsImagePreview || item.SupportsAudioPreview || item.SupportsVideoPreview) || mediaAdvisor == null)
                    return;
                var input = new ChatUploadWorkspaceInputFile($"capture-{item.Id:N}.{item.DocumentKind}",
                    item.DocumentMimeType, bytes.Length, bytes);
                var workspace = await ChatUploadWorkspaces.CreateWorkspaceAsync("Review approved PublisherStudio media",
                    [input], componentLifetimeToken, owner);
                if (ActiveConversationId != owner || isDisposed) return;
                mediaReviewConversation = owner;
                await mediaAdvisor.ExternalWorkspaceDropAcceptedAsync(workspace.WorkspaceName, 1);
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                Logger.LogError("Chat.ReviewCapturedMediaAsync failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        /// <summary>Sends an advisory upload-processing prompt through the normal DevExpress Chat composer bridge.</summary>
        /// <param name="recommendation">Reviewed advisory recommendation produced from quarantine evidence and approved Knowledge.</param>
        /// <returns>A task that completes when the prompt is submitted or restored into the composer.</returns>
        private async Task SubmitUploadRecommendationToChatAsync(UploadProcessingRecommendation recommendation)
        {
            if (string.IsNullOrWhiteSpace(recommendation.SuggestedPrompt))
                return;

            try
            {
                await InvokeAsync(StateHasChanged).ConfigureAwait(false);
                var submitted = await JS.InvokeAsync<bool>(
                    "localGptChatUi.submitSuggestionOrPrompt",
                    "Upload advisor recommendation",
                    recommendation.SuggestedPrompt.Trim()).ConfigureAwait(false);
                if (!submitted)
                {
                    await JS.InvokeVoidAsync(
                        "localGptChatUi.restoreComposerDraft",
                        recommendation.SuggestedPrompt.Trim()).ConfigureAwait(false);
                    await InvokeAsync(() => modelStatus = "The chat composer was not ready; the upload recommendation was restored to the composer.").ConfigureAwait(false);
                    return;
                }

                await InvokeAsync(() => modelStatus = "Submitted the upload-processing recommendation to Chat.").ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                Logger.LogError(exception, "Submitting an upload-processing recommendation to Chat failed; prompt text was omitted from diagnostics.");
                modelStatus = "The upload-processing recommendation could not be submitted to Chat. Review LocalGPT diagnostics.";
            }
        }

        /// <summary>Starts the advisory upload-processing prompt with the recommended existing Council team.</summary>
        /// <param name="recommendation">Reviewed advisory recommendation containing an existing Council team key when one is suitable.</param>
        /// <returns>A task that completes when the Council request is handed to the existing Chat workflow.</returns>
        private async Task SubmitUploadRecommendationToCouncilAsync(UploadProcessingRecommendation recommendation)
        {
            if (string.IsNullOrWhiteSpace(recommendation.SuggestedPrompt))
                return;

            try
            {
                var requestedTeam = CouncilTeams.FirstOrDefault(team =>
                    team.IsEnabled
                    && !team.IsDeleted
                    && string.Equals(team.Key, recommendation.SuggestedTeamKey, StringComparison.OrdinalIgnoreCase));
                if (requestedTeam is not null)
                    SelectCouncilTeam(requestedTeam.Key, explicitlySelected: true);

                var teamKeys = string.IsNullOrWhiteSpace(SelectedCouncilTeamKey)
                    ? Array.Empty<string>()
                    : [SelectedCouncilTeamKey];
                var starter = new PromptSuggestion(
                    "Upload advisor Council review",
                    "Process the quarantined upload with the selected evidence-aware Council team.",
                    recommendation.SuggestedPrompt.Trim(),
                    key: $"upload-advisor-{Guid.NewGuid():N}",
                    teamKeys: teamKeys,
                    startsCouncilDirectly: true);
                bool submitted = false;
                Func<Task> submitCouncil = async () =>
                {
                    submitted = await StartCouncilPromptAsync(starter, startFresh: false).ConfigureAwait(true);
                };
                await InvokeAsync(submitCouncil).ConfigureAwait(false);
                if (!submitted)
                {
                    await InvokeAsync(() => Notifier.ShowWarning(
                        toastName,
                        "Council prompt was not confirmed as submitted. Reopen the chat composer or reconnect before retrying; the quarantined workspace and recommendation remain saved.",
                        "Council submission not confirmed")).ConfigureAwait(false);
                }
            }
            catch (Exception exception)
            {
                Logger.LogError(exception, "Starting an upload-processing Council recommendation failed; prompt text was omitted from diagnostics.");
                modelStatus = "The upload-processing recommendation could not be started with Council. Review LocalGPT diagnostics.";
            }
        }
    }
}
