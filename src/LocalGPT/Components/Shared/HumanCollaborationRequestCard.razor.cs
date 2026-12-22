using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.AspNetCore.Components;
using DevExpress.Blazor;

namespace LocalGPT.Components.Shared;

/// <summary>
/// Renders the human collaboration request card Razor component and coordinates the component-local state, commands, and presentation behavior used by the surrounding LocalGPT interface.
/// </summary>
public partial class HumanCollaborationRequestCard
{
    /// <summary>Persistent request shown in either review surface.</summary>
    /// <value>The request value exposed by <see cref="HumanCollaborationRequestCard"/>.</value>
    [Parameter, EditorRequired]
    public HumanCollaborationRequest Request { get; set; } = default!;

    /// <summary>Reports a completed or stale decision so a parent may refresh its presentation.</summary>
    /// <value>The decision saved value exposed by <see cref="HumanCollaborationRequestCard"/>.</value>
    [Parameter]
    public EventCallback DecisionSaved { get; set; }

    /// <summary>The saved participant displayed by the inbox. Chat can omit this when it has no profile editor.</summary>
    [Parameter]
    public string? ExpectedReviewer { get; set; }

    /// <summary>Local per-card response draft.</summary>
    private string response = string.Empty;
    /// <summary>Local per-card human decision reason.</summary>
    private string reason = string.Empty;
    /// <summary>Selected user-authorized reuse scope.</summary>
    private HumanApprovalReuseScope reuseScope = HumanApprovalReuseScope.ExactRequestOnce;
    /// <summary>Controls whether a matching approval is single-use.</summary>
    private bool consumeApproval = true;
    /// <summary>True while the decision is being persisted.</summary>
    private bool isSubmitting;
    /// <summary>Visible result of a decision or a stale-card conflict.</summary>
    private string statusText = string.Empty;
    /// <summary>Last source request identity loaded into this editor.</summary>
    private Guid editorRequestId;
    /// <summary>The database decision version represented by this form.</summary>
    private int editorDecisionVersion;
    /// <summary>Original prompt revealed only on demand for the run associated with this card.</summary>
    private string? originalRequest;
    /// <summary>State of the associated Council when the reviewer opened the original request.</summary>
    private string originStatus = string.Empty;
    /// <summary>True when the help task owns the reply independently of any Council.</summary>
    private bool IsStandaloneHelp => Request.CouncilRunId is null &&
        Request.OperationKey == HumanCollaborationRequest.HelpEscalationOperation && !IsApproval;
    /// <summary>True for a security-sensitive approval instead of a nonapproval response.</summary>
    /// <value>The is approval value exposed by <see cref="HumanCollaborationRequestCard"/>.</value>
    private bool IsApproval => string.Equals(Request.RequestKind, Vocabulary.Get().HumanRequestApproval, StringComparison.Ordinal);
    /// <summary>Identifies model health approvals whose scope is enforced as one Council run.</summary>
    private bool IsOneRunModelHealthApproval => IsApproval && Collaboration.IsOneRunModelHealthOperation(Request.OperationKey);
    /// <summary>Read-only caption for the common DevExpress response editor.</summary>
    /// <value>The response caption value exposed by <see cref="HumanCollaborationRequestCard"/>.</value>
    private string ResponseCaption => Checklist?.Caption ?? (string.IsNullOrWhiteSpace(Request.ResponsePrompt) ? "Your answer or guidance" : Request.ResponsePrompt);
    private HumanChecklistField? Checklist => IsApproval ? null : Request.ReadChecklist();
    private string? ChecklistError => Checklist?.Error(response, Request.SuggestedResponses);
    /// <summary>Identifies an exact request without displaying its full fingerprint in the review card.</summary>
    /// <value>The fingerprint preview value exposed by <see cref="HumanCollaborationRequestCard"/>.</value>
    private string FingerprintPreview => Request.ParameterFingerprint.Length <= 12
        ? Request.ParameterFingerprint : Request.ParameterFingerprint[..12];

    /// <summary>Reports only the local queue observation, independently of any delivery or execution result.</summary>
    private string? DeferredReviewNote => Request.DeferredReview switch
    {
        DeferredReviewState.Missing => "No action queued yet. The review was saved first. An approval can apply later if the matching action arrives. Check the original request before deciding.",
        DeferredReviewState.Waiting => "Action queued. It is waiting for your decision and has not started.",
        DeferredReviewState.Inconsistent => "Check the action before approving. Its queue record no longer matches a pending review.",
        _ => null
    };

    /// <summary>Available persisted exact-request approval scopes.</summary>
    /// <value>The reuse scopes value exposed by <see cref="HumanCollaborationRequestCard"/>.</value>
    private IReadOnlyList<LocalGptSelectionOption<HumanApprovalReuseScope>> ReuseScopes { get; } =
    [
        new(HumanApprovalReuseScope.ExactRequestOnce, "Exact request once"),
        new(HumanApprovalReuseScope.CurrentApplicationSession, "Current application session"),
        new(HumanApprovalReuseScope.PersistentUntilChanged, "Persistent until changed")
    ];

    /// <summary>Initializes the editor only when its database request identity or version changes.</summary>
    protected override void OnParametersSet()
    {
        try
        {
            if (Request.Id == editorRequestId && Request.DecisionVersion == editorDecisionVersion)
                return;
            editorRequestId = Request.Id;
            editorDecisionVersion = Request.DecisionVersion;
            originalRequest = null;
            originStatus = string.Empty;
            response = Request.PrefillText;
            reason = Request.DecisionReason;
            reuseScope = Request.ApprovalReuseScope;
            consumeApproval = Request.ConsumeApproval;
            statusText = string.Empty;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to initialize the shared human review card for request {RequestId}.", Request.Id);
            throw;
        }
    }

    /// <summary>Shows the same retained request as the Council spooler without reopening or changing the run.</summary>
    private void ToggleOriginalRequest()
    {
        try
        {
            originStatus = string.Empty;
            if (originalRequest is not null || Request.CouncilRunId is not Guid runId)
            {
                originalRequest = null;
                return;
            }
            var run = Spooler.GetSnapshot(runId);
            if (run is null || run.RunId != runId || string.IsNullOrWhiteSpace(run.Prompt))
            {
                originalRequest = "The original request is unavailable. Check the run ID before deciding.";
                return;
            }
            originStatus = $"{run.CouncilTeamKey} · {run.Status} · Started {run.StartedAtUtc.ToLocalTime():g}";
            originalRequest = CouncilText.DecodeHumanVisibleText(run.Prompt);
        }
        catch (Exception ex)
        {
            Logger.LogWarning("Could not display the Council request for card {RequestId} ({ErrorType}).", Request.Id, ex.GetType().Name);
            originalRequest = "Unable to load the original request. Check the Council spooler before deciding.";
        }
    }

    /// <summary>Assigns a suggested answer without submitting or granting approval.</summary>
    /// <param name="suggestion">Suggested user-selected response.</param>
    private void ChooseSuggestion(string suggestion)
    {
        try
        {
            response = suggestion;
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not select a suggested answer for request {RequestId}.", Request.Id);
            throw;
        }
    }

    /// <summary>Saves the explicit model health choice through the same approval path as other requests.</summary>
    private Task SubmitModelHealthAsync(bool exclude)
    {
        try
        {
            if (isSubmitting)
                return Task.CompletedTask;

            response = exclude ? "Exclude for one run" : "Keep available and retry";
            return SubmitAsync(exclude);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            Logger.LogError("HumanCollaborationRequestCard.SubmitModelHealthAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Persists exactly one human decision through the application's canonical approval store.</summary>
    /// <param name="approved">Explicit approval or decline; null for feedback, guidance and polls.</param>
    /// <returns>Task completing when the decision is committed or recognized as stale.</returns>
    private async Task SubmitAsync(bool? approved)
    {
        if (isSubmitting)
            return;
        isSubmitting = true;
        try
        {
            var profile = await Collaboration.GetProfileAsync().ConfigureAwait(false);
            var reviewer = string.IsNullOrWhiteSpace(profile.DisplayName) ? "Human User" : profile.DisplayName.Trim();
            if (ExpectedReviewer is not null && !string.Equals(reviewer, ExpectedReviewer, StringComparison.Ordinal))
            {
                statusText = "The saved participant changed. Review the current name before submitting again.";
                await DecisionSaved.InvokeAsync().ConfigureAwait(false);
                return;
            }
            using var scope = HumanAmbientContext.PushHumanInteraction(
                RuntimePolicy.GetGuid("LocalHumanProfileId"),
                reviewer,
                nameof(HumanCollaborationRequestCard),
                Request.CorrelationId,
                Request.CouncilRunId,
                Request.RequestedCouncilRound,
                Request.RequestedCouncilPhase);

            var resolved = await Collaboration.ResolveRequestAsync(
                Request.Id,
                new HumanDecisionSubmission(approved, response, reason, reuseScope, consumeApproval,
                    ExpectedDecisionVersion: editorDecisionVersion, RequirePending: true)).ConfigureAwait(false);
            statusText = resolved is null
                ? "This request was already answered in the other view. Its saved decision was not overwritten."
                : $"Decision saved as {resolved.Status} in Human Collaboration and Chat.";
            if (approved == true && resolved is not null)
            {
                var requestId = resolved.Id;
                TaskRunner.Run(nameof(HumanCollaborationRequestCard), "ExecuteApprovedHumanReview",
                    async cancellationToken =>
                    {
                        var results = await DeferredDxInvocations.ExecuteApprovedForApprovalRequestAsync(
                            requestId, cancellationToken: cancellationToken).ConfigureAwait(false);
                        Logger.LogInformation("Executed {Count} approved deferred function(s) after human request {RequestId}.", results.Count, requestId);
                    }, CancellationToken.None);
            }
            if (DecisionSaved.HasDelegate)
                await DecisionSaved.InvokeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Could not save shared human decision for request {RequestId}.", Request.Id);
            statusText = "Unable to save the decision. Review LocalGPT diagnostics.";
        }
        finally
        {
            isSubmitting = false;
        }
    }
}
