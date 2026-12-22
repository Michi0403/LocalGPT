using System.Net;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services.OneWire;

namespace LocalGPT.Services;

/// <summary>Checks workbook evidence before confirming a goal.</summary>
public sealed partial class GoalExecutionService
{
    /// <inheritdoc />
    public async Task<WorkbookDeliveryEvidence?> GetWorkbookEvidenceAsync(Guid goalId, CancellationToken cancellationToken = default)
    {
        try
        {
            return (await ReadWorkbookObservationAsync(goalId, cancellationToken).ConfigureAwait(false))?.Delivery;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.GetWorkbookEvidenceAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<NutsWorkbookReport> CheckWorkbookAsync(NutsWorkbookCheck request, CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = serviceScopeFactory.CreateScope();
            var policies = scope.ServiceProvider.GetRequiredService<NutsNeuralPolicyService>();
            return await policies.CheckWorkbookAsync(request, ReadWorkbookObservationAsync, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.CheckWorkbookAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<WorkbookObservation?> ReadWorkbookObservationAsync(Guid goalId, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (goalId == Guid.Empty || !learningCandidates.Enabled) return null;
            // GetCheckpointAsync may reconcile a pending delivery. Inspection only reads the stored ledger.
            using var lease = await ledger.AcquireAsync(goalId, cancellationToken).ConfigureAwait(false);
            var checkpoint = await ledger.LoadAsync(goalId, cancellationToken).ConfigureAwait(false);
            if (checkpoint is not { PeerMemoryPreferencesCaptured: true, SaveToMemory: true } ||
                checkpoint.GoalId != goalId || !IsVerifiedWorkbookGoal(checkpoint.ExternalProjectContextJson,
                    checkpoint.RequestingPeerId, checkpoint.RequiredCapabilities) ||
                !Guid.TryParse(ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "SessionId"), out var session))
                return null;

            if (checkpoint.State != GoalExecutionState.Completed) return new(checkpoint.State);
            var steps = checkpoint.Receipts.Where(r => r.Evidence.Any(e => e.WorkbookExecution is not null ||
                e.CapabilityKey == PublisherDocumentDeliveryStore.Capability && (e.Kind == DocumentCreationOutcome ||
                    IsDeliveryRequestObservation(e)))).ToArray();
            if (steps is not [{ State: GoalExecutionState.Completed } step] || step.CouncilRunId == Guid.Empty ||
                checkpoint.Steps.Count(s => s.Key == step.StepKey) != 1 ||
                checkpoint.Receipts.Count(r => r.CouncilRunId == step.CouncilRunId) != 1 ||
                checkpoint.Receipts.Last(r => r.StepKey == step.StepKey) != step ||
                step.Evidence.Where(e => e.WorkbookExecution is not null || e.Kind == DocumentCreationOutcome).ToArray()
                    is not [{ Kind: DocumentCreationOutcome, Succeeded: true, WorkbookExecution: { } proof } outcome] ||
                step.Evidence.Where(e => IsDeliveryRequestObservation(e) &&
                    e.CapabilityKey == PublisherDocumentDeliveryStore.Capability).ToArray() is not [{ Kind: DispatchedDeliveryRequest } dispatch] ||
                outcome.CapabilityKey != PublisherDocumentDeliveryStore.Capability || outcome.CouncilRunId != step.CouncilRunId ||
                dispatch.CouncilRunId != step.CouncilRunId || outcome.DeliveryDispatch is not { } link ||
                link != dispatch.DeliveryDispatch || !IsGoalDispatch(checkpoint, link))
                return null;

            var run = step.CouncilRunId;
            if (documentDeliveries.ReadWorkbookBinding(goalId, run, checkpoint.RequestingPeerId, session, proof) is not { } binding)
                return null;
            var required = new GoalDeliveryRequirement(PublisherDocumentDeliveryStore.Capability,
                checkpoint.RequestingPeerId, session.ToString("D"), "sessionId", [DeferredDxAiInvocationService.OrganicBrokerFunction]);
            var deliveries = await deferredInvocations.GetForRunDeliveryAsync(run, [required], cancellationToken).ConfigureAwait(false);
            if (deliveries is not [var current] || current.Dispatch != link ||
                ClassifyScopedDeliveryRequest(current, vocabulary.Get()) != DispatchedDeliveryRequest ||
                dispatch.Source != $"{current.Request.FunctionName}:{current.Request.Status}:{current.Request.DeferredInvocationId:N}")
                return null;

            using var scope = serviceScopeFactory.CreateScope();
            var policy = scope.ServiceProvider.GetRequiredService<AcornWorkbookPolicy>();
            var review = ReplayWorkbookReview(checkpoint, step, proof.Decision, policy, session, binding.PayloadHash);
            if (review is null) return null;
            var teamEffect = await learningCandidates.MatchWorkbookEffectAsync(step, current, binding.PayloadHash,
                binding.TargetIdentity, review.Source, review.Movements, review.Matched, cancellationToken).ConfigureAwait(false);
            return teamEffect is null ? null : new(checkpoint.State, new(goalId, run, proof.Decision.Id, proof.Attempt.Id,
                proof.Decision.AttemptLimit, proof.Decision.PolicyRevision, proof.Decision.Contract.InputSha256,
                proof.Decision.Contract.ExpectedWorksheetSha256!, proof.FileSha256, teamEffect.EffectId, review.Matched, review.Changes), teamEffect);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ReadWorkbookObservationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record ReplayedWorkbook(string Source, string? Movements, bool? Matched, int Changes);

    private ReplayedWorkbook? ReplayWorkbookReview(GoalExecutionCheckpoint checkpoint, GoalExecutionStepReceipt step,
        AcornDecision decision, AcornWorkbookPolicy policy, Guid session, string payloadHash)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(step.Answer) || decision.Contract.ExpectedWorksheetSha256 is null ||
                !MatchesWorkbookReview(checkpoint, step, decision.Contract.InputSha256)) return null;
            using var context = JsonDocument.Parse(checkpoint.ExternalProjectContextJson);
            var root = context.RootElement;
            if (root.EnumerateObject().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1) ||
                !root.TryGetProperty("Page", out var pageElement) || pageElement.ValueKind != JsonValueKind.Number ||
                !pageElement.TryGetInt32(out var page) || page < 1) return null;
            var source = step.Answer;
            if (!policy.TryReadCandidate(source, out var proposed))
            {
                // An encoded answer is eligible only when its decoded digest matches the original author's receipts.
                source = WebUtility.HtmlDecode(source);
                if (!policy.TryReadCandidate(source, out proposed)) return null;
            }
            if (!policy.CanSubmitCells(proposed) || !policy.TryBindWorksheetName(root, proposed, out var workbook)) return null;

            string? movementsHash = null;
            bool? matched = null;
            string[] changes = [];
            var checks = step.Evidence.Where(e => e.BalanceCheck is not null ||
                e.Kind is "WorkbookBalanceCheck" or "WorkbookBalanceRevision").ToArray();
            if (root.TryGetProperty("WorkbookBalanceRows", out var movements))
            {
                if (!policy.TryReviewBalances(movements, workbook, out var reviewed, out changes)) return null;
                movementsHash = policy.Hash(movements);
                matched = changes.Length == 0;
                if (checks.Length != (matched.Value ? 1 : 2) ||
                    checks[0].BalanceCheck is not { ChangedCells.Length: 0 } initial ||
                    checks[0].Succeeded != matched || initial.ReviewSha256 != (matched.Value ? decision.Contract.InputSha256 : null) ||
                    !matched.Value && (checks[1].BalanceCheck?.ChangedCells is not { } recorded || !recorded.SequenceEqual(changes)))
                    return null;
                workbook = reviewed;
            }
            else if (checks.Length != 0) return null;

            if (decision != policy.Decide(checkpoint.GoalId, checkpoint.RequestingPeerId, workbook) ||
                payloadHash != policy.Hash(WorkbookPayload(checkpoint, session, page, workbook))) return null;
            return new(WorkbookSourceDigest(source), movementsHash, matched, changes.Length);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ReplayWorkbookReview failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
