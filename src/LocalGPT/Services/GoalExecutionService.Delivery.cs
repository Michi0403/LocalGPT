using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services.OneWire;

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
    private const string StoryProposalOutcome = "PublisherStoryProposalOutcome";
    private const string StoryDraftOutcome = "PublisherStoryDraftOutcome";
    private const string DocumentCreationOutcome = "PublisherDocumentCreationOutcome";
    /// <summary>Step-key prefix of Keyaccount continuations whose only objective is delivering the finished result.</summary>
    private const string DeliveryStepKeyPrefix = "delivery-";
    /// <summary>Exact capability-to-function mapping for deferred delivery requests.</summary>
    private const string ApprovalGatedDeliveryFunctionsKey = "GoalApprovalGatedDeliveryFunctionsJson";
    /// <summary>Runtime template of the delivery continuation objective.</summary>
    private const string DeliveryObjectiveTemplateKey = "GoalDeliveryObjectiveTemplate";

    /// <summary>
    /// Determines whether the required external effects belong to the approval-gated delivery path.
    /// </summary>
    /// <param name="checkpoint">Durable goal journal.</param>
    /// <returns><see langword="true"/> for goals with at least one mapped delivery effect and only known context reads alongside it.</returns>
    private bool IsApprovalGatedDeliveryGoal(GoalExecutionCheckpoint checkpoint)
    {
        try
        {
            var map = runtimePolicy.GetJsonListMapWithShippedDefaults(ApprovalGatedDeliveryFunctionsKey);
            return HasApprovalGatedDeliveryRequirements(checkpoint.RequiredCapabilities, checkpoint.RequiredFunctions, map);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not classify the external requirements of goal {GoalId}.", checkpoint.GoalId);
            return false;
        }
    }

    internal bool HasApprovalGatedDeliveryRequirements(IReadOnlyList<string> capabilities,
        IReadOnlyList<string> functions, IReadOnlyDictionary<string, List<string>> deliveryMap)
    {
        try
        {
            if (functions.Count > 0)
                return false;

            var hasDelivery = false;
            foreach (var capability in capabilities)
            {
                if (deliveryMap.TryGetValue(capability, out var mappedFunctions) &&
                    mappedFunctions.Any(name => !string.IsNullOrWhiteSpace(name)))
                {
                    hasDelivery = true;
                    continue;
                }

                if (!IsPublisherContext(capability)) return false;
            }
            return hasDelivery;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.HasApprovalGatedDeliveryRequirements failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsPublisherContext(string capability)
    {
        try
        {
            return string.Equals(capability, "publisher.business-context", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(capability, "publisher.documentation.profile", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.IsPublisherContext failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // PublisherStudio supplies context even for a question. It is not a request for a file.
    // Require a successful local read from this exact step and a separate positive review.
    internal bool IsContextRead(GoalExecutionCheckpoint checkpoint, GoalExecutionStepReceipt receipt)
    {
        try
        {
            return checkpoint.KeyaccountReviewEnabled && checkpoint.KeyaccountExpectedArtifacts == 0 &&
        checkpoint.RequiredFunctions.Count == 0 && checkpoint.RequiredCapabilities.Count > 0 &&
        checkpoint.RequiredCapabilities.All(IsPublisherContext) && receipt.CouncilRunId != Guid.Empty &&
        receipt.Evidence.All(item => item.Kind is "CouncilStep" or "VerifiedWorkspaceRead" or "DispatchedRead" &&
            item.Succeeded && item.CouncilRunId == receipt.CouncilRunId) &&
        receipt.Evidence.Any(item => item.Kind == "DispatchedRead" && item.ReadOperationId is Guid id && id != Guid.Empty);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.IsContextRead failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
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
            var deliveryMap = runtimePolicy.GetJsonListMapWithShippedDefaults(ApprovalGatedDeliveryFunctionsKey);
            var scopedRequirements = ResolveScopedDeliveryRequirements(checkpoint, deliveryMap);
            var scoped = await deferredInvocations.GetForRunDeliveryAsync(councilRunId, scopedRequirements, cancellationToken).ConfigureAwait(false);
            var evidence = scoped.Select(item => new GoalExecutionEvidence
            {
                Kind = ClassifyScopedDeliveryRequest(item, vocabularySnapshot),
                Source = $"{item.Request.FunctionName}:{item.Request.Status}:{item.Request.DeferredInvocationId:N}",
                CapabilityKey = item.CapabilityKey,
                DeliveryDispatch = item.Dispatch,
                CouncilRunId = councilRunId
            }).ToList();
            foreach (var requirement in scopedRequirements.Where(item => item.PeerId.Length == 0 || item.Target.Length == 0))
                evidence.Add(new GoalExecutionEvidence
                {
                    Kind = UnknownDeliveryRequest,
                    Source = "Original delivery peer or target is unavailable",
                    CapabilityKey = requirement.CapabilityKey,
                    CouncilRunId = councilRunId
                });
            // Legacy/custom capability mappings still show deferred function progress. Generic broker calls
            // are only attributable through the exact capability, destination and run-specific query above.
            var otherFunctions = checkpoint.RequiredCapabilities
                .Where(capability => !scopedRequirements.Any(item => string.Equals(item.CapabilityKey, capability, StringComparison.OrdinalIgnoreCase)))
                .SelectMany(capability => deliveryMap.TryGetValue(capability, out var mapped) ? mapped : Enumerable.Empty<string>())
                .Where(name => !string.IsNullOrWhiteSpace(name) &&
                    !string.Equals(name, DeferredDxAiInvocationService.OrganicBrokerFunction, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var other = await deferredInvocations.GetForRunFunctionsAsync(councilRunId, otherFunctions, cancellationToken).ConfigureAwait(false);
            evidence.AddRange(other.Select(item => new GoalExecutionEvidence
            {
                Kind = ClassifyDeliveryRequest(item.Status, vocabularySnapshot),
                Source = $"{item.FunctionName}:{item.Status}:{item.DeferredInvocationId:N}",
                CouncilRunId = councilRunId
            }));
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

    private IReadOnlyList<GoalDeliveryRequirement> ResolveScopedDeliveryRequirements(GoalExecutionCheckpoint checkpoint,
        IReadOnlyDictionary<string, List<string>> deliveryMap)
    {
        try
        {
            var scoped = new List<GoalDeliveryRequirement>();
            foreach (var capability in checkpoint.RequiredCapabilities)
            {
                var fields = capability.ToLowerInvariant() switch
                {
                    "publisher.text.insert.propose" => (ContextField: "Target", Parameter: "target"),
                    "publisher.document.create" => (ContextField: "SessionId", Parameter: "sessionId"),
                    _ => default
                };
                if (fields.ContextField is null || !deliveryMap.TryGetValue(capability, out var names) ||
                    !names.Any(name => !string.IsNullOrWhiteSpace(name)))
                    continue;
                var functions = names.Where(name => !string.IsNullOrWhiteSpace(name))
                    .Append(DeferredDxAiInvocationService.OrganicBrokerFunction)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                var target = ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, fields.ContextField);
                if (fields.Parameter == "sessionId")
                    target = Guid.TryParse(target, out var sessionId) && sessionId != Guid.Empty ? sessionId.ToString("D") : string.Empty;
                scoped.Add(new GoalDeliveryRequirement(capability, checkpoint.RequestingPeerId, target, fields.Parameter, functions));
            }
            return scoped;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ResolveScopedDeliveryRequirements failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ReadDeliveryTarget(string context, string field)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(context))
                return string.Empty;
            try
            {
                using var document = JsonDocument.Parse(context);
                return document.RootElement.ValueKind == JsonValueKind.Object &&
                    document.RootElement.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
                        ? (value.GetString() ?? string.Empty).Trim() : string.Empty;
            }
            catch (JsonException)
            {
                return string.Empty; // Legacy caller context can be free-form.
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ReadDeliveryTarget failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ClassifyScopedDeliveryRequest(DeferredGoalDeliveryEvidence evidence, LocalGptVocabularySnapshot vocabulary)
    {
        try
        {
            var kind = ClassifyDeliveryRequest(evidence.Request.Status, vocabulary);
            return kind == DispatchedDeliveryRequest && evidence.Dispatch is null ? UnknownDeliveryRequest : kind;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ClassifyScopedDeliveryRequest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ClassifyDeliveryRequest(string status, LocalGptVocabularySnapshot vocabulary)
    {
        try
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ClassifyDeliveryRequest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task RefreshApprovalGatedRequestsAsync(GoalExecutionCheckpoint checkpoint, CancellationToken cancellationToken,
        PublisherDocumentDeliveryStore.Receipt? verifiedWorkbook = null)
    {
        try
        {
            var changed = false;
            var storyTarget = ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "Target");
            var reviewableProposal = RequestsReviewableStoryProposal(checkpoint);
            var hasDocumentTarget = Guid.TryParse(ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "SessionId"),
                out var documentTarget) && documentTarget != Guid.Empty;
            var requiresTypedWorkbook = RequestsTypedWorkbook(checkpoint);
            VerifiedWorkbookExecution? verifiedThisRefresh = null;
            foreach (var receipt in checkpoint.Receipts.Where(receipt => receipt.CouncilRunId != Guid.Empty))
            {
                var existing = receipt.Evidence.Where(IsDeliveryRequestObservation).ToArray();
                var observed = await ObserveApprovalGatedRequestsAsync(checkpoint, receipt.CouncilRunId, cancellationToken).ConfigureAwait(false);
                if (verifiedWorkbook is not null)
                {
                    observed = observed.Where(item => item.Kind == DispatchedDeliveryRequest &&
                        item.CapabilityKey == PublisherDocumentDeliveryStore.Capability &&
                        item.DeliveryDispatch is { } dispatch && IsGoalDispatch(checkpoint, dispatch)).ToList();
                    // The verified file can arrive before its deferred invocation has saved the dispatch.
                    if (observed.Count != 1)
                        continue;
                }
                if (observed.All(observation => observation.Kind == UnknownDeliveryRequest && observation.Source == "Deferred delivery evidence unavailable")
                    && observed.Count > 0)
                {
                    // Temporary store failure cannot replace a previously observed approval state.
                    if (!existing.Any(item => item.Kind == observed[0].Kind && item.Source == observed[0].Source))
                    {
                        receipt.Evidence.Add(observed[0]);
                        changed = true;
                    }
                    continue;
                }
                if (!existing.Select(item => (item.Kind, item.Source, item.CapabilityKey, item.DeliveryDispatch))
                    .SequenceEqual(observed.Select(item => (item.Kind, item.Source, item.CapabilityKey, item.DeliveryDispatch))))
                {
                    receipt.Evidence.RemoveAll(IsDeliveryRequestObservation);
                    receipt.Evidence.AddRange(observed);
                    changed = true;
                }

                var storyDispatches = observed.Where(item =>
                    string.Equals(item.CapabilityKey, PublisherStoryDeliveryStore.Capability, StringComparison.OrdinalIgnoreCase)
                    && item.DeliveryDispatch?.RequestMessageId is not null)
                    .Select(item => item.DeliveryDispatch!).DistinctBy(item => item.RequestMessageId);
                var refreshed = await Task.WhenAll(storyDispatches.Select(async dispatch =>
                {
                    var native = await storyDeliveries.RefreshAsync(wireConnections, checkpoint.RequestingPeerId,
                        dispatch.RequestMessageId!.Value, dispatch.CorrelationId, storyTarget, cancellationToken).ConfigureAwait(false);
                    return (Dispatch: dispatch, Native: native);
                })).ConfigureAwait(false);

                foreach (var result in refreshed)
                {
                    if (result.Native is not { } native)
                        continue;

                    var source = native.Status switch
                    {
                        PublisherStoryDeliveryStore.ReviewStatus.Applied => "The user inserted the proposal into the StoryEditor draft.",
                        PublisherStoryDeliveryStore.ReviewStatus.Corrected => "The user corrected the proposal and inserted it into the StoryEditor draft.",
                        PublisherStoryDeliveryStore.ReviewStatus.Declined => "The user dismissed the StoryEditor proposal.",
                        PublisherStoryDeliveryStore.ReviewStatus.Applying => "The StoryEditor edit was claimed and its outcome is pending.",
                        _ => "The proposal is available for review in StoryEditor."
                    };
                    var outcomeKind = reviewableProposal ? StoryProposalOutcome : StoryDraftOutcome;
                    var succeeded = IsVerifiedStoryDelivery(native.Status, reviewableProposal);
                    if (checkpoint.SaveToMemory && native.IsTerminal && observed.Any(item => item.Kind == DispatchedDeliveryRequest &&
                        item.DeliveryDispatch == result.Dispatch && item.CapabilityKey == PublisherStoryDeliveryStore.Capability))
                        await learningCandidates.ObservePublisherEffectAsync(receipt.CouncilRunId, result.Dispatch,
                            $"publisher.story.{native.Status.ToString().ToLowerInvariant()}", native.StoryId.ToString("D"),
                            native.UpdatedUtc.UtcDateTime, cancellationToken).ConfigureAwait(false);
                    var existingOutcome = receipt.Evidence.Find(item => item.Kind == outcomeKind
                        && item.DeliveryDispatch == result.Dispatch);
                    if (existingOutcome is not null && existingOutcome.Source == source && existingOutcome.Succeeded == succeeded)
                        continue;

                    if (existingOutcome is not null)
                        receipt.Evidence.Remove(existingOutcome);
                    receipt.Evidence.Add(new GoalExecutionEvidence
                    {
                        Kind = outcomeKind,
                        Source = source,
                        Succeeded = succeeded,
                        CapabilityKey = PublisherStoryDeliveryStore.Capability,
                        DeliveryDispatch = result.Dispatch,
                        CouncilRunId = receipt.CouncilRunId
                    });
                    changed = true;
                }

                if (!hasDocumentTarget)
                    continue;

                var documentDispatches = observed.Where(item =>
                    string.Equals(item.CapabilityKey, PublisherDocumentDeliveryStore.Capability, StringComparison.OrdinalIgnoreCase)
                    && item.DeliveryDispatch?.RequestMessageId is not null &&
                    (!requiresTypedWorkbook || item.Kind == DispatchedDeliveryRequest && IsGoalDispatch(checkpoint, item.DeliveryDispatch)))
                    .Select(item => item.DeliveryDispatch!).DistinctBy(item => item.RequestMessageId);
                var documents = await Task.WhenAll(documentDispatches.Select(async dispatch =>
                {
                    var native = verifiedWorkbook ?? await documentDeliveries.RefreshAsync(wireConnections, checkpoint.RequestingPeerId,
                        dispatch.RequestMessageId!.Value, dispatch.CorrelationId, documentTarget, cancellationToken).ConfigureAwait(false);
                    return (Dispatch: dispatch, Native: native);
                })).ConfigureAwait(false);

                foreach (var result in documents)
                {
                    if (result.Native is not { } native || (requiresTypedWorkbook && native.Workbook is null))
                        continue;
                    VerifiedWorkbookExecution? execution = null;
                    if (native.Workbook is not null)
                    {
                        if (requiresTypedWorkbook && !MatchesWorkbookReview(checkpoint, receipt, native.Workbook.ContentSha256))
                            continue;
                        if (result.Dispatch.RequestMessageId != native.RequestMessageId || result.Dispatch.CorrelationId != native.CorrelationId)
                            continue;
                        execution = documentDeliveries.AttributeVerifiedWorkbook(native, receipt.CouncilRunId,
                            checkpoint.RequestingPeerId, documentTarget, requireOwner: requiresTypedWorkbook);
                        if (execution is null) continue;
                        verifiedThisRefresh = execution;
                    }
                    if (checkpoint.SaveToMemory && observed.Any(item => item.Kind == DispatchedDeliveryRequest && item.DeliveryDispatch == result.Dispatch &&
                        item.CapabilityKey == PublisherDocumentDeliveryStore.Capability))
                    {
                        var worksheet = execution?.Decision.Contract.ExpectedWorksheetSha256;
                        var nativeIdentity = documentDeliveries.ReceiverIdentity(native, worksheet);
                        var evaluator = native.Workbook is null ? "publisher.document.created" :
                            worksheet is null ? "publisher.workbook.readback-v1" : CouncilLearningCandidateService.WorkbookReadbackEvaluator;
                        await learningCandidates.ObservePublisherEffectAsync(receipt.CouncilRunId, result.Dispatch,
                            evaluator, nativeIdentity, DateTime.UtcNow, cancellationToken).ConfigureAwait(false);
                    }
                    var existingDocument = receipt.Evidence.Find(item => item.Kind == DocumentCreationOutcome && item.DeliveryDispatch == result.Dispatch);
                    if (existingDocument is not null && (execution is null || existingDocument.WorkbookExecution == execution &&
                        existingDocument.CouncilRunId == receipt.CouncilRunId && existingDocument.Succeeded))
                        continue;
                    if (existingDocument is not null)
                        receipt.Evidence.Remove(existingDocument);
                    receipt.Evidence.Add(new GoalExecutionEvidence
                    {
                        Kind = DocumentCreationOutcome,
                        Source = native.Workbook is not { } workbook
                            ? $"PublisherStudio created object {native.ObjectId:D} on page {native.PageId:D} in publication {native.PublicationId:D}, editor {native.SessionId:D}."
                            : execution?.Decision.Contract.ExpectedWorksheetSha256 is not null
                                ? $"LocalGPT reopened PublisherStudio workbook {native.ObjectId:D} and verified the approved cells, formulas and totals. File SHA-256 {workbook.Sha256}."
                                : $"PublisherStudio confirmed workbook {native.ObjectId:D}. LocalGPT matched the file SHA-256 {workbook.Sha256}.",
                        Succeeded = true,
                        CapabilityKey = PublisherDocumentDeliveryStore.Capability,
                        DeliveryDispatch = result.Dispatch,
                        WorkbookExecution = execution,
                        CouncilRunId = receipt.CouncilRunId
                    });
                    changed = true;
                }
            }
            if (CompleteVerifiedDeliveryGoal(checkpoint, verifiedThisRefresh) || changed)
                await ledger.SaveAsync(checkpoint, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.RefreshApprovalGatedRequestsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool RequestsReviewableStoryProposal(GoalExecutionCheckpoint checkpoint)
    {
        try
        {
            return string.Equals(ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "StoryDeliveryBoundary"),
            "ReviewableProposal", StringComparison.Ordinal);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.RequestsReviewableStoryProposal failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsVerifiedStoryDelivery(PublisherStoryDeliveryStore.ReviewStatus status, bool reviewableProposal)
    {
        try
        {
            return status switch
    {
        PublisherStoryDeliveryStore.ReviewStatus.Applied or PublisherStoryDeliveryStore.ReviewStatus.Corrected => true,
        PublisherStoryDeliveryStore.ReviewStatus.Pending or PublisherStoryDeliveryStore.ReviewStatus.Applying => reviewableProposal,
        _ => false
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.IsVerifiedStoryDelivery failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool RequestsTypedWorkbook(GoalExecutionCheckpoint checkpoint)
    {
        try
        {
            return string.Equals(ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "WorkbookDeliveryBoundary"),
            "VerifiedTypedWorkbook", StringComparison.Ordinal);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.RequestsTypedWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsGoalDispatch(GoalExecutionCheckpoint checkpoint, DeferredDeliveryDispatch dispatch)
    {
        try
        {
            return dispatch.RequestMessageId == checkpoint.GoalId && dispatch.WorkItemId == checkpoint.GoalId &&
        dispatch.CorrelationId == checkpoint.GoalId;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.IsGoalDispatch failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool CompleteVerifiedDeliveryGoal(GoalExecutionCheckpoint checkpoint, VerifiedWorkbookExecution? verifiedWorkbook)
    {
        try
        {
            if (checkpoint.State != GoalExecutionState.NeedsVerification || checkpoint.Steps.Count == 0 ||
                checkpoint.KeyaccountExpectedArtifacts > 0 || checkpoint.RequiredFunctions.Count != 0 ||
                string.IsNullOrWhiteSpace(checkpoint.RequestingPeerId))
                return false;

            var receipts = checkpoint.Steps.Select(step => checkpoint.Receipts.LastOrDefault(receipt => receipt.StepKey == step.Key))
                .OfType<GoalExecutionStepReceipt>().ToArray();
            if (receipts.Length != checkpoint.Steps.Count || receipts.Any(receipt => string.IsNullOrWhiteSpace(receipt.Answer) ||
                receipt.State is not (GoalExecutionState.Completed or GoalExecutionState.NeedsVerification)))
                return false;

            var hasDelivery = false;
            foreach (var capability in checkpoint.RequiredCapabilities.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var outcomeKind = capability.ToLowerInvariant() switch
                {
                    PublisherStoryDeliveryStore.Capability => RequestsReviewableStoryProposal(checkpoint) ? StoryProposalOutcome : StoryDraftOutcome,
                    PublisherDocumentDeliveryStore.Capability => DocumentCreationOutcome,
                    _ => null
                };
                if (outcomeKind is null)
                {
                    if (capability.Equals("publisher.business-context", StringComparison.OrdinalIgnoreCase) ||
                        capability.Equals("publisher.documentation.profile", StringComparison.OrdinalIgnoreCase))
                        continue;
                    return false;
                }

                hasDelivery = true;
                // Only a freshly verified readback for the selected step can close a pending workbook Goal.
                var needsProof = outcomeKind == DocumentCreationOutcome && RequestsTypedWorkbook(checkpoint);
                if (!receipts.Any(receipt => receipt.CouncilRunId != Guid.Empty && receipt.Evidence.Any(outcome =>
                    outcome.Kind == outcomeKind && outcome.Succeeded && outcome.CouncilRunId == receipt.CouncilRunId &&
                    (!needsProof || verifiedWorkbook is not null && outcome.WorkbookExecution == verifiedWorkbook &&
                        verifiedWorkbook.Attempt.CouncilRunId == receipt.CouncilRunId &&
                        MatchesWorkbookReview(checkpoint, receipt, verifiedWorkbook.Decision.Contract.InputSha256)) &&
                    string.Equals(outcome.CapabilityKey, capability, StringComparison.OrdinalIgnoreCase) &&
                    outcome.DeliveryDispatch is { RequestMessageId: { } messageId } dispatch && messageId != Guid.Empty &&
                    (!needsProof || IsGoalDispatch(checkpoint, dispatch)) &&
                    dispatch.WorkItemId != Guid.Empty && dispatch.CorrelationId != Guid.Empty && receipt.Evidence.Any(request =>
                        request.Kind == DispatchedDeliveryRequest && request.CouncilRunId == receipt.CouncilRunId &&
                        string.Equals(request.CapabilityKey, capability, StringComparison.OrdinalIgnoreCase) &&
                        request.DeliveryDispatch == dispatch))))
                    return false;
            }

            if (!hasDelivery)
                return false;

            checkpoint.State = GoalExecutionState.Completed;
            checkpoint.KeyaccountPendingObjective = string.Empty;
            foreach (var receipt in receipts.Where(receipt => receipt.State == GoalExecutionState.NeedsVerification))
            {
                receipt.State = GoalExecutionState.Completed;
                receipt.UpdatedAtUtc = DateTime.UtcNow;
            }
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.CompleteVerifiedDeliveryGoal failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool HasCompletedPublisherDelivery(GoalExecutionCheckpoint checkpoint)
    {
        try
        {
            return checkpoint.State == GoalExecutionState.Completed && checkpoint.Receipts.SelectMany(receipt => receipt.Evidence)
            .Any(item => item.Succeeded && item.Kind is StoryProposalOutcome or StoryDraftOutcome or DocumentCreationOutcome);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.HasCompletedPublisherDelivery failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsDeliveryRequestObservation(GoalExecutionEvidence item)
    {
        try
        {
            return item.Kind is PendingDeliveryRequest
        or DispatchedDeliveryRequest or StoppedDeliveryRequest or UnknownDeliveryRequest or "ApprovalGatedRequest";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.IsDeliveryRequestObservation failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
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
                .LastOrDefault(IsDeliveryRequestObservation);
            review.Complete = false;
            if (recorded is null && checkpoint.Receipts.SelectMany(item => item.Evidence)
                .LastOrDefault(item => item.BalanceCheck is not null) is { } check)
            {
                review.NeedsHumanReview = true;
                review.NextObjective = string.Empty;
                review.Reason = check.Succeeded
                    ? "The balance check finished. Check the approval inbox before requesting another delivery."
                    : check.Source;
                return;
            }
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
        try
        {
            var map = runtimePolicy.GetJsonListMapWithShippedDefaults(ApprovalGatedDeliveryFunctionsKey);
            return checkpoint.RequiredCapabilities
                .SelectMany(capability => map.TryGetValue(capability, out var served) ? served : Enumerable.Empty<string>())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ResolveDeliveryFunctions failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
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
