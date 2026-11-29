using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>
/// Delivery evaluation for explicitly mapped two-party approval operations. Deferred requests describe dispatch
/// progress. The receiver's verified business effect is a separate observation.
/// </summary>
public sealed partial class GoalExecutionService
{
    private const string PendingDeliveryRequest = "ApprovalGatedRequestPending";
    private const string DispatchedDeliveryRequest = "ApprovalGatedRequestDispatched";
    private const string StoppedDeliveryRequest = "ApprovalGatedRequestStopped";
    private const string UnknownDeliveryRequest = "ApprovalGatedRequestUnknown";
    /// <summary>Step-key prefix of Keyaccount continuations whose only objective is delivering the finished result.</summary>
    private const string DeliveryStepKeyPrefix = "delivery-";
    /// <summary>Exact capability-to-function mapping for deferred delivery requests.</summary>
    private const string ApprovalGatedDeliveryFunctionsKey = "GoalApprovalGatedDeliveryFunctionsJson";
    /// <summary>Runtime template of the delivery continuation objective.</summary>
    private const string DeliveryObjectiveTemplateKey = "GoalDeliveryObjectiveTemplate";

    /// <summary>
    /// Determines whether every external requirement of the goal is an approval-gated delivery capability, so
    /// intermediate unverifiable steps may continue to the next planned step without replaying earlier effects.
    /// </summary>
    /// <param name="checkpoint">Durable goal journal.</param>
    /// <returns><see langword="true"/> for goals that only require approval-gated delivery capabilities.</returns>
    private bool IsApprovalGatedDeliveryGoal(GoalExecutionCheckpoint checkpoint)
    {
        try
        {
            if (checkpoint.RequiredFunctions.Count > 0 || checkpoint.RequiredCapabilities.Count == 0)
                return false;
            var map = runtimePolicy.GetJsonListMapWithShippedDefaults(ApprovalGatedDeliveryFunctionsKey);
            return checkpoint.RequiredCapabilities.All(capability =>
                map.TryGetValue(capability, out var functions) && functions.Any(name => !string.IsNullOrWhiteSpace(name)));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not classify the external requirements of goal {GoalId}.", checkpoint.GoalId);
            return false;
        }
    }

    /// <summary>Reads the approval-gated function requests one Council run recorded and turns them into goal evidence.</summary>
    /// <param name="checkpoint">Goal with the exact requested delivery capabilities.</param>
    /// <param name="councilRunId">Council run of the goal step.</param>
    /// <param name="cancellationToken">Cancels the evidence query.</param>
    /// <returns>One status observation per matching recorded request.</returns>
    private async Task<List<GoalExecutionEvidence>> ObserveApprovalGatedRequestsAsync(
        GoalExecutionCheckpoint checkpoint, Guid councilRunId, CancellationToken cancellationToken)
    {
        try
        {
            var vocabularySnapshot = vocabulary.Get();
            var requiredFunctions = ResolveDeliveryFunctions(checkpoint).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var requests = await deferredInvocations.GetForRunAsync(councilRunId, cancellationToken).ConfigureAwait(false);
            var evidence = requests.Where(item => requiredFunctions.Contains(item.FunctionName)).Select(item => new GoalExecutionEvidence
            {
                Kind = ClassifyDeliveryRequest(item.Status, vocabularySnapshot),
                Source = $"{item.FunctionName}:{item.Status}:{item.DeferredInvocationId:N}",
                Succeeded = false,
                CouncilRunId = councilRunId
            }).ToList();
            logger.LogInformation("Council run {CouncilRunId} recorded {Count} approval-gated delivery request(s): {Requests}.",
                councilRunId, evidence.Count, evidence.Count == 0 ? "none" : string.Join(", ", evidence.Select(item => item.Source)));
            return evidence;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not read approval-gated delivery evidence for Council run {CouncilRunId}.", councilRunId);
            return [new GoalExecutionEvidence
            {
                Kind = UnknownDeliveryRequest,
                Source = "Deferred delivery evidence unavailable",
                Succeeded = false,
                CouncilRunId = councilRunId
            }];
        }
    }

    private string ClassifyDeliveryRequest(string status, LocalGptVocabularySnapshot vocabulary)
    {
        if (string.Equals(status, vocabulary.DeferredPendingApproval, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, vocabulary.DeferredExecuting, StringComparison.OrdinalIgnoreCase))
            return PendingDeliveryRequest;
        if (string.Equals(status, vocabulary.DeferredCompleted, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, vocabulary.DeferredCompletedElsewhere, StringComparison.OrdinalIgnoreCase))
            return DispatchedDeliveryRequest;
        if (string.Equals(status, vocabulary.DeferredDeclined, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, vocabulary.DeferredFailed, StringComparison.OrdinalIgnoreCase))
            return StoppedDeliveryRequest;
        return UnknownDeliveryRequest;
    }

    /// <summary>Prevents a delivery continuation from replaying a recorded or unverified request.</summary>
    /// <param name="checkpoint">Durable goal journal including the current receipt.</param>
    /// <param name="review">Review returned by the Keyaccount Manager (or its failure placeholder).</param>
    private void ApplyApprovalGatedDeliveryRule(GoalExecutionCheckpoint checkpoint, GoalKeyaccountReview review)
    {
        try
        {
            if (!IsApprovalGatedDeliveryGoal(checkpoint))
                return;
            var recorded = checkpoint.Receipts.SelectMany(item => item.Evidence)
                .LastOrDefault(item => item.Kind is PendingDeliveryRequest or DispatchedDeliveryRequest or
                    StoppedDeliveryRequest or UnknownDeliveryRequest or "ApprovalGatedRequest");
            review.Complete = false;
            review.NeedsHumanReview = recorded is not null;
            review.NextObjective = recorded is null ? BuildDeliveryObjective(checkpoint) : string.Empty;
            review.Reason = recorded?.Kind switch
            {
                PendingDeliveryRequest => "The matching delivery request is pending approval or execution.",
                DispatchedDeliveryRequest => "The matching request was dispatched. The receiving application's outcome still requires verification.",
                StoppedDeliveryRequest => "The matching request was declined or failed. It requires a new decision before another attempt.",
                null => "No matching approval-gated delivery request was recorded.",
                _ => "A recorded request has an unverified status. Inspect it before issuing another request."
            };
            logger.LogInformation("Goal {GoalId} delivery evidence status is {Status}.", checkpoint.GoalId, recorded?.Kind ?? "Missing");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not apply the approval-gated delivery rule to goal {GoalId}; the reviewer result is kept unchanged.", checkpoint.GoalId);
        }
    }

    /// <summary>Renders the database-owned delivery objective for the goal's requested capabilities.</summary>
    /// <param name="checkpoint">Durable goal journal.</param>
    /// <returns>The delivery continuation objective.</returns>
    private string BuildDeliveryObjective(GoalExecutionCheckpoint checkpoint)
    {
        try
        {
            var functions = ResolveDeliveryFunctions(checkpoint);
            string template;
            try { template = runtimePolicy.GetString(DeliveryObjectiveTemplateKey); }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Runtime value {Key} is unavailable; using the built-in delivery objective.", DeliveryObjectiveTemplateKey);
                template = "Deliver the finished result of the original goal now through {{Functions}} exactly as the original request specifies (target, format and full text). Reuse the completed step outputs; do not redo earlier work.";
            }
            return template
                .Replace("{{Functions}}", functions.Count == 0 ? string.Join(", ", checkpoint.RequiredCapabilities) : string.Join(", ", functions), StringComparison.Ordinal)
                .Replace("{{Capabilities}}", string.Join(", ", checkpoint.RequiredCapabilities), StringComparison.Ordinal)
                .Trim();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not render the delivery objective of goal {GoalId}.", checkpoint.GoalId);
            throw;
        }
    }

    /// <summary>Maps the goal's required capabilities to the DXFunctions that deliver through them.</summary>
    /// <param name="checkpoint">Durable goal journal.</param>
    /// <returns>Serving function names for the requested capabilities.</returns>
    private IReadOnlyList<string> ResolveDeliveryFunctions(GoalExecutionCheckpoint checkpoint)
    {
        var map = runtimePolicy.GetJsonListMapWithShippedDefaults(ApprovalGatedDeliveryFunctionsKey);
        return checkpoint.RequiredCapabilities
            .SelectMany(capability => map.TryGetValue(capability, out var served) ? served : Enumerable.Empty<string>())
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Selects the clean deliverable of the goal: the answer of the last content step (delivery continuations only
    /// report the hand-over), without a leading "Final answer:" label.
    /// </summary>
    /// <param name="checkpoint">Durable goal journal.</param>
    /// <returns>The deliverable text, or an empty string when no step produced visible output.</returns>
    private string BuildDeliverableText(GoalExecutionCheckpoint checkpoint)
    {
        try
        {
            var answered = checkpoint.Receipts
                .Where(receipt => (receipt.State is GoalExecutionState.Completed or GoalExecutionState.NeedsVerification) &&
                    !string.IsNullOrWhiteSpace(receipt.Answer))
                .ToList();
            var content = answered.LastOrDefault(receipt => !receipt.StepKey.StartsWith(DeliveryStepKeyPrefix, StringComparison.Ordinal))
                ?? answered.LastOrDefault();
            var text = content?.Answer.Trim() ?? string.Empty;
            const string label = "Final answer:";
            if (text.StartsWith(label, StringComparison.OrdinalIgnoreCase))
                text = text[label.Length..].TrimStart();
            return text;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not select the deliverable of goal {GoalId}; callers fall back to the full final answer.", checkpoint.GoalId);
            return string.Empty;
        }
    }
}
