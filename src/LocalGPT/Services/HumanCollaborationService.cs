using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Collections.Concurrent;
using System.Text;

namespace LocalGPT.Services;

/// <summary>
/// Coordinates human collaboration behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
public sealed partial class HumanCollaborationService : IHumanCollaborationService
    {
        /// <inheritdoc />
        public bool IsSingleUseRemoteOperation(string? operationKey)
        {
            try
            {
                return string.Equals(operationKey, "companion.schedule", StringComparison.OrdinalIgnoreCase) ||
                    operationKey?.StartsWith("dxai.function.ssh.", StringComparison.OrdinalIgnoreCase) == true ||
            operationKey?.StartsWith("dxai.function.sftp.", StringComparison.OrdinalIgnoreCase) == true;
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                logger.LogError("HumanCollaborationService.IsSingleUseRemoteOperation failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        private const string ModelHealthExclusionPrefix = "council.model.exclude-next-run.";

        /// <inheritdoc />
        public bool IsOneRunModelHealthOperation(string? operationKey)
        {
            try
            {
                return operationKey?.StartsWith(ModelHealthExclusionPrefix, StringComparison.OrdinalIgnoreCase) == true;
            }
            catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
            {
                logger.LogError("HumanCollaborationService.IsOneRunModelHealthOperation failed ({FailureType}).", operationFailure.GetType().Name);
                throw;
            }
        }

        /// <summary>
        /// Stores the local GPT vocabulary service dependency used by <see cref="HumanCollaborationService"/> to delegate that application responsibility to its owning collaborator.
        /// </summary>
        private readonly ILocalGptVocabularyService vocabulary;
        /// <summary>
        /// Stores the database context factory dependency used by <see cref="HumanCollaborationService"/> to delegate that application responsibility to its owning collaborator.
        /// </summary>
        private readonly IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory;
        /// <summary>
        /// Stores the ambient local GPT context dependency used by <see cref="HumanCollaborationService"/> to delegate that application responsibility to its owning collaborator.
        /// </summary>
        private readonly IAmbientLocalGptContext ambientContext;
        /// <summary>
        /// Stores the component activity service dependency used by <see cref="HumanCollaborationService"/> to delegate that application responsibility to its owning collaborator.
        /// </summary>
        private readonly IComponentActivityService componentActivity;
        /// <summary>
        /// Stores the local GPT runtime policy data service dependency used by <see cref="HumanCollaborationService"/> to delegate that application responsibility to its owning collaborator.
        /// </summary>
        private readonly ILocalGptRuntimePolicyDataService runtimePolicy;
        /// <summary>Creates short-lived scopes for collaborators that intentionally have scoped lifetimes while this coordinator remains singleton-owned by hosted and 1-Wire infrastructure.</summary>
        private readonly IServiceScopeFactory serviceScopeFactory;
        /// <summary>
        /// Stores the logger used by <see cref="HumanCollaborationService"/> to record operational diagnostics without coupling callers to logging details.
        /// </summary>
        private readonly ILogger<HumanCollaborationService> logger;

        /// <summary>Initializes the type with its dependency-injected collaborators.</summary>
        /// <param name="vocabulary">Injected dependency used by the HumanCollaborationService.</param>
        /// <param name="dbContextFactory">Injected dependency used by the HumanCollaborationService.</param>
        /// <param name="ambientContext">Injected dependency used by the HumanCollaborationService.</param>
        /// <param name="componentActivity">Injected dependency used by the HumanCollaborationService.</param>
        /// <param name="runtimePolicy">Injected dependency used by the HumanCollaborationService.</param>
        /// <param name="serviceScopeFactory">Scope factory used to resolve scoped post-decision collaborators without capturing them in this singleton.</param>
        /// <param name="logger">Injected dependency used by the HumanCollaborationService.</param>
        public HumanCollaborationService(
            ILocalGptVocabularyService vocabulary,
            IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory,
            IAmbientLocalGptContext ambientContext,
            IComponentActivityService componentActivity,
            ILocalGptRuntimePolicyDataService runtimePolicy,
            IServiceScopeFactory serviceScopeFactory,
            ILogger<HumanCollaborationService> logger)
        {
            this.vocabulary = vocabulary;
            this.dbContextFactory = dbContextFactory;
            this.ambientContext = ambientContext;
            this.componentActivity = componentActivity;
            this.runtimePolicy = runtimePolicy;
            this.serviceScopeFactory = serviceScopeFactory;
            this.logger = logger;
        }

    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to database gate state owned by <see cref="HumanCollaborationService"/>.
    /// </summary>
    private readonly SemaphoreSlim databaseGate = new(1, 1);
    /// <summary>
    /// Stores the in-memory active runs collection maintained internally by <see cref="HumanCollaborationService"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, HumanCouncilRunSnapshot> activeRuns = new();
    /// <summary>Tracks the single active-model consumer that claimed each direct user message for immediate interruption.</summary>
    private readonly ConcurrentDictionary<Guid, string> directUserMessageClaims = new();
    /// <summary>Tracks the owning run so process-local direct-message claims can be cleared deterministically.</summary>
    private readonly ConcurrentDictionary<Guid, Guid> directUserMessageRuns = new();
    /// <summary>Tracks the participant currently owning ordered live presentation for each Council run so a direct heartbeat interrupts the model the user is actually watching instead of an arbitrary parallel subscriber.</summary>
    private readonly ConcurrentDictionary<Guid, string> preferredDirectUserMessageConsumers = new();
    /// <summary>
    /// Stores the internal approval session identifier state used by <see cref="HumanCollaborationService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Guid approvalSessionId = Guid.NewGuid();

    /// <summary>Gets the operator-configured maximum text length shared by all human-collaboration partials.</summary>
    /// <value>The database-backed Human Collaboration text limit.</value>
    private int MaxTextLength => Math.Max(1, runtimePolicy.GetInt("HumanCollaborationMaximumTextLength"));

    /// <summary>
    /// Occurs when changed changes or completes in <see cref="HumanCollaborationService"/>, allowing interested callers to react without polling internal state.
    /// </summary>
    public event Action? Changed;
    /// <summary>
    /// Occurs when direct user message queued changes or completes in <see cref="HumanCollaborationService"/>, allowing interested callers to react without polling internal state.
    /// </summary>
    public event Action<HumanCouncilContribution>? DirectUserMessageQueued;

    private const string SourceReviewFunction = "codegen.review.execute";

    /// <inheritdoc />
    public void NotifyDeferredActionQueued(string functionName)
    {
        try
        {
            if (functionName is DeferredDxAiInvocationService.OrganicBrokerFunction or SourceReviewFunction)
                NotifyChanged();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("HumanCollaborationService.NotifyDeferredActionQueued failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Reads the local inbox and the queue state of its pending and declined Council reviews.</summary>
    /// <param name="includeResolved">Value indicating whether include resolved should apply to this operation.</param>
    /// <param name="take">Take value supplied to the human collaboration operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The human collaboration snapshot produced by the operation.</returns>
    public async Task<HumanCollaborationSnapshot> GetSnapshotAsync(
        bool includeResolved = true,
        int take = 80,
        CancellationToken cancellationToken = default)
    {
    try
    {
            using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var words = vocabulary.Get();
            var query = db.HumanCollaborationRequests.AsNoTracking();
            if (!includeResolved)
                query = query.Where(item => item.Status == words.HumanStatusPending);

            // ApprovalRequestId is unique. Read both sides together without materializing deferred parameters.
            var rows = await query.LeftJoin(db.DeferredDxAiInvocations.AsNoTracking(),
                    card => card.Id, action => action.ApprovalRequestId, (card, action) => new
                    {
                        Card = card,
                        HasAction = action != null,
                        LinkedUnstarted = action != null && action.CouncilRunId == card.CouncilRunId &&
                            action.CorrelationId == card.CorrelationId && "dxai.function." + action.FunctionName == card.OperationKey &&
                            action.AttemptCount == 0 && action.LastAttemptAtUtc == null,
                        Waiting = action != null && action.Status == words.DeferredPendingApproval && action.CompletedAtUtc == null,
                        Closed = action != null && action.Status == words.DeferredDeclined &&
                            action.ResultStatus == words.HumanStatusDeclined && action.CompletedAtUtc != null
                    })
                .OrderBy(item => item.Card.Status == words.HumanStatusPending ? 0 : 1)
                .ThenByDescending(item => item.Card.UpdatedAtUtc)
                .ThenBy(item => item.Card.Id)
                .Take(Math.Clamp(take, 1, runtimePolicy.GetJson<ServiceQueryRuntimeParameters>("ServiceQueryRuntimeParametersJson").HumanContributionMaximum))
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var requests = new List<HumanCollaborationRequest>(rows.Count);
            foreach (var row in rows)
            {
                var card = row.Card;
                if (card.RequestKind == words.HumanRequestApproval &&
                    card.CouncilRunId.HasValue && card.Source == nameof(DxAiFunctionRegistry) &&
                    (card.OperationKey == "dxai.function." + DeferredDxAiInvocationService.OrganicBrokerFunction ||
                        card.OperationKey == "dxai.function." + SourceReviewFunction))
                {
                    if (card.Status == words.HumanStatusPending)
                        card.DeferredReview = !row.HasAction ? DeferredReviewState.Missing :
                            row.LinkedUnstarted && row.Waiting ? DeferredReviewState.Waiting : DeferredReviewState.Inconsistent;
                    else if (card.Status == words.HumanStatusDeclined)
                        card.DeferredReview = !row.HasAction ? DeferredReviewState.DeclinedMissing :
                            row.LinkedUnstarted && row.Closed && card.ConsumedAtUtc == null ? DeferredReviewState.DeclinedUnstarted :
                            DeferredReviewState.DeclinedOther;
                }
                requests.Add(card);
            }

            var contributions = await db.HumanCouncilContributions.AsNoTracking()
                .OrderByDescending(item => item.SubmittedAtUtc)
                .Take(30)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);
            var profile = await db.HumanCouncilParticipantProfiles.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == runtimePolicy.GetGuid("LocalHumanProfileId"), cancellationToken)
                .ConfigureAwait(false)
                ?? new HumanCouncilParticipantProfile { Id = runtimePolicy.GetGuid("LocalHumanProfileId") };

            return new HumanCollaborationSnapshot(
                profile,
                requests,
                activeRuns.Values.OrderBy(item => item.StartedAtUtc).ToList(),
                contributions);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(GetSnapshotAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(GetSnapshotAsync)} failed.");
        throw;
    }
}

    /// <summary>Lists all active approved one-run model-health decisions for direct operator maintenance.</summary>
    /// <param name="cancellationToken">Cancellation token for the database read.</param>
    /// <returns>The approved, not yet consumed model-health decisions.</returns>
    public async Task<IReadOnlyList<HumanCollaborationRequest>> GetActiveModelHealthExclusionsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            return await db.HumanCollaborationRequests.AsNoTracking()
                .Where(item => item.OperationKey.StartsWith(ModelHealthExclusionPrefix)
                    && item.Status == vocabulary.Get().HumanStatusApproved)
                .OrderByDescending(item => item.DecidedAtUtc)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not load the approved one-run model-health decisions.");
            throw;
        }
    }

    /// <summary>Releases an active one-run exclusion while preserving the saved human decision and its audit trail.</summary>
    /// <param name="requestId">Identifier of the exact decision to release.</param>
    /// <param name="cancellationToken">Cancellation token for the database update.</param>
    /// <returns>Whether a matching active exclusion was released.</returns>
    public async Task<bool> ReleaseModelHealthExclusionAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        try
        {
            EnsureTrustedHumanInteraction("release an approved Council model-health exclusion");
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                var request = await db.HumanCollaborationRequests.SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken).ConfigureAwait(false);
                if (request is null || !IsOneRunModelHealthOperation(request.OperationKey)
                    || request.Status != vocabulary.Get().HumanStatusApproved)
                    return false;

                request.Status = vocabulary.Get().HumanStatusConsumed;
                request.ConsumedAtUtc = DateTime.UtcNow;
                request.UpdatedAtUtc = DateTime.UtcNow;
                request.ConsumeApproval = true;
                request.ApprovalReuseScope = HumanApprovalReuseScope.ExactRequestOnce;
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                NotifyChanged();
                logger.LogInformation("Operator released the approved one-run model-health decision {RequestId} without deleting its audit history.", requestId);
                return true;
            }
            finally
            {
                databaseGate.Release();
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not release model-health decision {RequestId}.", requestId);
            throw;
        }
    }

    /// <summary>
    /// Performs authorize or enqueue as part of the human collaboration service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="directHumanConfirmation">Value indicating whether direct human confirmation should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The human approval gate result produced by the operation.</returns>
    public async Task<HumanApprovalGateResult> AuthorizeOrEnqueueAsync(
        HumanApprovalRequestSpec request,
        bool directHumanConfirmation = false,
        CancellationToken cancellationToken = default)
    {
    try
    {
            ArgumentException.ThrowIfNullOrWhiteSpace(request.CorrelationId);
            ArgumentException.ThrowIfNullOrWhiteSpace(request.OperationKey);
            var requestKind = NormalizeRequestKind(request.RequestKind);

            var ambient = ambientContext.Current;
            if (directHumanConfirmation && !IsSingleUseRemoteOperation(request.OperationKey))
            {
                if (!ambient.IsTrustedHumanInteraction(vocabulary.Get()))
                {
                    logger.LogWarning(
                        "Rejected direct confirmation claim for operation {OperationKey}; no trusted local human UI context was active.",
                        Normalize(request.OperationKey, 180));
                }
                else
                {
                    logger.LogInformation(
                        "Trusted local human interaction directly confirmed operation {OperationKey}; payload details were omitted.",
                        Normalize(request.OperationKey, 180));
                    componentActivity.RecordInformation(
                        "HumanCollaboration",
                        "DirectConfirmation",
                        "The trusted local human UI directly confirmed a consequential operation.");
                    return new HumanApprovalGateResult(
                        true,
                        false,
                        ambient.ApprovalRequestId,
                        vocabulary.Get().HumanStatusApproved,
                        "Trusted local human confirmation accepted.",
                        CorrelationId: request.CorrelationId);
                }
            }

            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                var normalizedOperationKey = Normalize(request.OperationKey, 180);
                var normalizedCorrelationId = Normalize(request.CorrelationId, 180);
                var normalizedFingerprint = Normalize(request.ParameterFingerprint, 128);
                if (request.CouncilReviewHandoff && request.CouncilRunId is Guid owner &&
                    normalizedOperationKey == "dxai.function.codegen.review.execute" &&
                    requestKind == vocabulary.Get().HumanRequestApproval && normalizedFingerprint.Length > 0)
                {
                    // A crash can leave a committed card without its deferred row. Look beyond the recent
                    // reuse window while holding the same gate as a new request. Never spend the decision here.
                    var exact = await db.HumanCollaborationRequests.AsNoTracking().Where(item =>
                        item.OperationKey == normalizedOperationKey && item.RequestKind == requestKind &&
                        item.CouncilRunId == owner && item.CorrelationId == normalizedCorrelationId &&
                        item.ParameterFingerprint == normalizedFingerprint).Take(2)
                        .ToListAsync(cancellationToken).ConfigureAwait(false);
                    if (exact.Count > 0)
                    {
                        var card = exact[0];
                        if (exact.Count != 1 || card.ConsumedAtUtc.HasValue || !IsReusableDecision(card) ||
                            card.Status == vocabulary.Get().HumanStatusAnswered)
                            return new HumanApprovalGateResult(false, false, null, "ReviewRecoveryBlocked",
                                "The saved review decision needs inspection in Approvals & team.",
                                CorrelationId: normalizedCorrelationId) { ExistingReviewCard = true };
                        return new HumanApprovalGateResult(false, card.Status == vocabulary.Get().HumanStatusDeclined,
                            card.Id, card.Status, "The original review card retains its decision.",
                            CorrelationId: normalizedCorrelationId) { ExistingReviewCard = true };
                    }
                }
                var decisions = db.HumanCollaborationRequests
                    .Where(item => item.OperationKey == normalizedOperationKey && item.RequestKind == requestKind);
                // Operation keys such as onewire.council.run are shared by all connected peers.
                // Scope even pending decisions before applying the reuse window and the user's chosen duration.
                const string wireSource = nameof(OneWire.OneWireMessageDispatcher);
                if (request.Source == wireSource)
                {
                    var peer = Normalize(request.RequestedBy, 160);
                    if (peer.Length == 0 || peer != request.RequestedBy)
                        return new HumanApprovalGateResult(false, true, null, vocabulary.Get().HumanStatusDeclined,
                            "The 1-Wire peer identity cannot be recorded exactly.");
                    decisions = decisions.Where(item => item.Source == wireSource && item.RequestedBy == peer);
                }
                else
                    decisions = decisions.Where(item => item.Source != wireSource);
                var candidates = await decisions
                    .OrderByDescending(item => item.UpdatedAtUtc)
                    .Take(64)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                var existing = candidates.FirstOrDefault(item =>
                    IsReusableDecisionForRequest(item, requestKind, normalizedFingerprint, normalizedCorrelationId));

                if (existing is not null)
                {
                    if (existing.Status == vocabulary.Get().HumanStatusPending)
                    {
                        return new HumanApprovalGateResult(
                            false,
                            false,
                            existing.Id,
                            existing.Status,
                            "The exact operation is already waiting in the Human Collaboration Inbox.",
                            CorrelationId: existing.CorrelationId);
                    }

                    var resolvedStatus = existing.Status;
                    var declined = resolvedStatus == vocabulary.Get().HumanStatusDeclined;
                    // A model-health exclusion always means one run. Older low-risk approvals could
                    // have been saved with persistent reuse, which accidentally excluded models forever.
                    var singleUse = IsOneRunModelHealthOperation(normalizedOperationKey) || IsSingleUseRemoteOperation(normalizedOperationKey);
                    if (existing.ConsumeApproval || singleUse)
                    {
                        if (singleUse)
                        {
                            existing.ConsumeApproval = true;
                            existing.ApprovalReuseScope = HumanApprovalReuseScope.ExactRequestOnce;
                        }
                        existing.Status = vocabulary.Get().HumanStatusConsumed;
                        existing.ConsumedAtUtc = DateTime.UtcNow;
                        existing.UpdatedAtUtc = DateTime.UtcNow;
                        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                        NotifyChanged();
                        logger.LogInformation("Consumed saved human decision {RequestId} for operation {OperationKey}.", existing.Id, existing.OperationKey);
                    }
                    else
                    {
                        logger.LogInformation(
                            "Reused saved human decision {RequestId} for operation {OperationKey} under scope {ReuseScope}.",
                            existing.Id,
                            existing.OperationKey,
                            existing.ApprovalReuseScope);
                    }

                    return new HumanApprovalGateResult(
                        !declined,
                        declined,
                        existing.Id,
                        existing.Status,
                        declined
                            ? existing.ConsumeApproval
                                ? "The saved human decline was consumed for this exact operation."
                                : "The saved human decision declines this exact operation. Edit the decision in Approvals & team to change it."
                            : resolvedStatus == vocabulary.Get().HumanStatusAnswered
                                ? "The saved human-provided interaction value was reused for this exact operation."
                                : existing.ConsumeApproval
                                    ? "The saved human approval was consumed for this exact operation."
                                    : "The saved human approval was reused for this exact operation.",
                        existing.DecisionReason,
                        existing.CorrelationId,
                        existing.UserResponse);
                }

                if (requestKind != vocabulary.Get().HumanRequestApproval)
                {
                    var pendingCoordinationRequests = await db.HumanCollaborationRequests
                        .CountAsync(item => item.Status == vocabulary.Get().HumanStatusPending &&
                            item.RequestKind != vocabulary.Get().HumanRequestApproval &&
                            item.CouncilRunId == request.CouncilRunId, cancellationToken)
                        .ConfigureAwait(false);
                    if (pendingCoordinationRequests >= 12)
                    {
                        logger.LogWarning(
                            "Rejected additional human collaboration request for council run {CouncilRunId}; the pending coordination limit was reached.",
                            request.CouncilRunId);
                        return new HumanApprovalGateResult(
                            false,
                            false,
                            null,
                            "RequestLimitReached",
                            "The Human Collaboration Inbox already contains the maximum pending coordination questions for this run.",
                            CorrelationId: request.CorrelationId);
                    }
                }

                var questionScope = NormalizeQuestionScope(request.QuestionScope);
                var gateMode = NormalizeGateMode(request.GateMode, request.RequiredBeforeCompletion);
                var entity = new HumanCollaborationRequest
                {
                    CouncilRunId = request.CouncilRunId,
                    CorrelationId = normalizedCorrelationId,
                    OperationKey = normalizedOperationKey,
                    ParameterFingerprint = normalizedFingerprint,
                    RequestKind = requestKind,
                    Title = Normalize(request.Title, 240, "Human decision requested"),
                    Description = normalizedOperationKey == HumanCollaborationRequest.HelpEscalationOperation
                        ? NormalizeMultiline(request.Description, 2000)
                        : Normalize(request.Description, 2000),
                    RiskLevel = Normalize(request.RiskLevel, 40, "Medium"),
                    Source = Normalize(request.Source, 160),
                    RequestedBy = Normalize(request.RequestedBy, 160),
                    RequestedRole = Normalize(request.RequestedRole, 160),
                    QuestionScope = questionScope,
                    GateMode = gateMode,
                    TargetMembersText = NormalizeMultiline(request.TargetMembersText, 1600),
                    RequestedCouncilRound = Math.Max(0, request.RequestedCouncilRound),
                    RequestedCouncilPhase = Normalize(request.RequestedCouncilPhase, 120),
                    SuggestedResponsesText = NormalizeMultiline(request.SuggestedResponsesText, 1600),
                    ResponsePrompt = Normalize(request.ResponsePrompt, 500),
                    PrefillText = NormalizeMultiline(request.PrefillText, MaxTextLength),
                    EarliestCouncilRound = Math.Max(0, request.EarliestCouncilRound),
                    RequiredBeforeCompletion = gateMode == "Completion",
                    IsSensitive = request.IsSensitive,
                    AllowFreeText = request.AllowFreeText,
                    ApprovalReuseScope = GetDefaultReuseScope(requestKind, request.RiskLevel),
                    ConsumeApproval = GetDefaultConsumeApproval(requestKind, request.RiskLevel),
                    Status = vocabulary.Get().HumanStatusPending,
                    RequestedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                db.HumanCollaborationRequests.Add(entity);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                NotifyChanged();
                componentActivity.RecordWarning(
                    "HumanCollaboration",
                    "RequestQueued",
                    "A persistent human collaboration request is waiting in the main application inbox.");
                logger.LogInformation(
                    "Queued human collaboration request {RequestId} for operation {OperationKey}, scope {QuestionScope}, gate {GateMode}, risk {RiskLevel}, source {Source}; payload content was omitted.",
                    entity.Id,
                    entity.OperationKey,
                    entity.QuestionScope,
                    entity.GateMode,
                    entity.RiskLevel,
                    entity.Source);
                return new HumanApprovalGateResult(
                    false,
                    false,
                    entity.Id,
                    entity.Status,
                    "The operation was queued in the Human Collaboration Inbox.",
                    CorrelationId: entity.CorrelationId);
            }
            finally
            {
                databaseGate.Release();
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(AuthorizeOrEnqueueAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(AuthorizeOrEnqueueAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Resolves request as part of the human collaboration service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="requestId">Identifier of the request to use for this operation.</param>
    /// <param name="submission">Submission value supplied to the human collaboration operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The human collaboration request produced by the operation.</returns>
    public async Task<HumanCollaborationRequest?> ResolveRequestAsync(
        Guid requestId,
        HumanDecisionSubmission submission,
        CancellationToken cancellationToken = default)
    {
    try
    {
            EnsureTrustedHumanInteraction("save a collaboration decision");
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                // Queueing and answering the card can happen in either order, even after the Council has stopped.
                await using var decision = submission.Approved.HasValue
                    ? await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false) : null;
                var request = await db.HumanCollaborationRequests
                    .SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken)
                    .ConfigureAwait(false);
                if (request is null)
                    return null;

                // Chat and Human Collaboration are two views of the same persisted request.
                // A form loaded before a decision in the other view must never replay or
                // silently replace that decision (especially a consequential approval).
                if (submission.ExpectedDecisionVersion is int expectedVersion
                    && request.DecisionVersion != expectedVersion)
                {
                    logger.LogInformation("Human decision {RequestId} was not saved because its version changed in another review surface.", request.Id);
                    return null;
                }
                if (submission.RequirePending && request.Status != vocabulary.Get().HumanStatusPending)
                {
                    logger.LogInformation("Human decision {RequestId} was already resolved in another review surface.", request.Id);
                    return null;
                }

                var isApproval = request.RequestKind == vocabulary.Get().HumanRequestApproval;
                if (isApproval && submission.Approved is null)
                    throw new InvalidOperationException("Approval requests require an explicit approve or decline decision.");
                if (isApproval && !Enum.IsDefined(typeof(HumanApprovalReuseScope), submission.ReuseScope))
                    throw new InvalidOperationException("The selected approval reuse scope is invalid.");
                if (!isApproval && string.IsNullOrWhiteSpace(submission.Response))
                    throw new InvalidOperationException("Feedback and guidance requests require a response.");

                if (!isApproval && request.ReadChecklist()?.Error(submission.Response, request.SuggestedResponses) is string error)
                    throw new InvalidOperationException(error);
                var previousStatus = request.Status;
                var reconsidered = isApproval && previousStatus == vocabulary.Get().HumanStatusDeclined &&
                    request.ConsumedAtUtc == null && submission is { Approved: true, ExpectedDecisionVersion: > 0, RequirePending: false };
                request.UserResponse = NormalizeMultiline(submission.Response, MaxTextLength);
                request.DecisionReason = NormalizeMultiline(submission.Reason, 2000);
                if (isApproval && submission.Approved == false && string.IsNullOrWhiteSpace(request.DecisionReason))
                    request.DecisionReason = "Declined by local user.";
                request.DecisionBy = Normalize(ambientContext.Current.ActorDisplayName, 120, "Human User");
                request.DecisionByProfileId = ambientContext.Current.HumanProfileId ?? runtimePolicy.GetGuid("LocalHumanProfileId");
                request.DecidedAtUtc = DateTime.UtcNow;
                request.UpdatedAtUtc = DateTime.UtcNow;
                request.ConsumedAtUtc = null;
                request.DecisionVersion = Math.Max(1, request.DecisionVersion + 1);
                var singleUse = IsOneRunModelHealthOperation(request.OperationKey) || IsSingleUseRemoteOperation(request.OperationKey);
                request.ApprovalReuseScope = isApproval && !singleUse
                    ? submission.ReuseScope
                    : HumanApprovalReuseScope.ExactRequestOnce;
                request.ConsumeApproval = singleUse || !isApproval || submission.ConsumeApproval;
                request.ApprovalSessionId = request.ApprovalReuseScope == HumanApprovalReuseScope.CurrentApplicationSession
                    ? approvalSessionId
                    : null;
                request.Status = isApproval
                    ? submission.Approved == true
                        ? vocabulary.Get().HumanStatusApproved
                        : vocabulary.Get().HumanStatusDeclined
                    : vocabulary.Get().HumanStatusAnswered;

                // Only an explicit edit of the current decision may put never-started work back through the
                // ordinary approval dispatcher. Neither replaying the source nor opening a stale card can do this.
                if (reconsidered)
                {
                    var declined = vocabulary.Get().DeferredDeclined;
                    var invocation = await db.DeferredDxAiInvocations.SingleOrDefaultAsync(x =>
                        x.ApprovalRequestId == request.Id && x.Status == declined && x.ResultStatus == previousStatus &&
                        x.CorrelationId == request.CorrelationId && x.CouncilRunId == request.CouncilRunId &&
                        x.AttemptCount == 0 && x.LastAttemptAtUtc == null && x.CompletedAtUtc != null,
                        cancellationToken).ConfigureAwait(false);
                    if (invocation != null)
                    {
                        invocation.Status = vocabulary.Get().DeferredPendingApproval;
                        invocation.CompletedAtUtc = null;
                        invocation.ResultStatus = invocation.ResultSummary = string.Empty;
                        invocation.UpdatedAtUtc = request.UpdatedAtUtc;
                    }
                }
                if (isApproval && submission.Approved == false && previousStatus != vocabulary.Get().HumanStatusDeclined)
                {
                    var pending = vocabulary.Get().DeferredPendingApproval;
                    var invocation = await db.DeferredDxAiInvocations.SingleOrDefaultAsync(x =>
                        x.ApprovalRequestId == request.Id && x.Status == pending && x.AttemptCount == 0 &&
                        x.LastAttemptAtUtc == null && x.CompletedAtUtc == null, cancellationToken).ConfigureAwait(false);
                    invocation?.RecordDecline(vocabulary.Get(), request.UpdatedAtUtc);
                    db.HumanCollaborationRequests.Add(new HumanCollaborationRequest
                    {
                        CouncilRunId = request.CouncilRunId,
                        CorrelationId = $"decline-feedback:{request.Id:N}:{request.DecisionVersion}",
                        OperationKey = "human.decline.feedback",
                        ParameterFingerprint = request.ParameterFingerprint,
                        RequestKind = vocabulary.Get().HumanRequestGuidance,
                        Title = $"Declined action feedback: {request.Title}",
                        Description = "The local human declined a guarded operation. Any optional reason is preserved so the team can adapt rather than retry the same action unchanged.",
                        RiskLevel = "Low",
                        Status = vocabulary.Get().HumanStatusAnswered,
                        Source = "Human Collaboration Inbox",
                        RequestedBy = request.DecisionBy,
                        RequestedRole = request.RequestedRole,
                        UserResponse = request.DecisionReason,
                        DecisionReason = "Security-decline feedback; context only, never approval.",
                        DecisionBy = request.DecisionBy,
                        DecisionByProfileId = request.DecisionByProfileId,
                        RequestedAtUtc = DateTime.UtcNow,
                        UpdatedAtUtc = DateTime.UtcNow,
                        DecidedAtUtc = DateTime.UtcNow,
                        EarliestCouncilRound = Math.Max(0, request.EarliestCouncilRound),
                        RequiredBeforeCompletion = false,
                        IsSensitive = false,
                        AllowFreeText = false,
                        DecisionVersion = 1
                    });
                }

                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                if (decision != null) await decision.CommitAsync(cancellationToken).ConfigureAwait(false);
                NotifyChanged();
                componentActivity.RecordInformation(
                    "HumanCollaboration",
                    previousStatus == vocabulary.Get().HumanStatusPending ? "RequestResolved" : "DecisionUpdated",
                    $"The local human saved a {request.RequestKind.ToLowerInvariant()} decision with status {request.Status} and version {request.DecisionVersion}.");
                logger.LogInformation(
                    "Human saved collaboration request {RequestId} decision version {DecisionVersion} with status {Status} and reuse scope {ReuseScope}; response content was omitted from logs.",
                    request.Id,
                    request.DecisionVersion,
                    request.Status,
                    request.ApprovalReuseScope);
                if (request.OperationKey.StartsWith("knowledge.freshness.", StringComparison.OrdinalIgnoreCase))
                {
                    using var freshnessScope = serviceScopeFactory.CreateScope();
                    var knowledgeFreshness = freshnessScope.ServiceProvider.GetRequiredService<IKnowledgeFreshnessReviewService>();
                    await knowledgeFreshness.ApplyHumanDecisionAsync(request, submission, cancellationToken).ConfigureAwait(false);
                }
                return request;
            }
            finally
            {
                databaseGate.Release();
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(ResolveRequestAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(ResolveRequestAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves profile as part of the human collaboration service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The human council participant profile produced by the operation.</returns>
    public async Task<HumanCouncilParticipantProfile> GetProfileAsync(CancellationToken cancellationToken = default)
    {
    try
    {
            using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            return await db.HumanCouncilParticipantProfiles.AsNoTracking()
                .SingleOrDefaultAsync(item => item.Id == runtimePolicy.GetGuid("LocalHumanProfileId"), cancellationToken)
                .ConfigureAwait(false)
                ?? new HumanCouncilParticipantProfile { Id = runtimePolicy.GetGuid("LocalHumanProfileId") };
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(GetProfileAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(GetProfileAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Persists profile as part of the human collaboration service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="profile">Profile value supplied to the human collaboration operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The human council participant profile produced by the operation.</returns>
    public async Task<HumanCouncilParticipantProfile> SaveProfileAsync(
        HumanCouncilParticipantProfile profile,
        CancellationToken cancellationToken = default)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(profile);
            EnsureTrustedHumanInteraction("update the human council profile");
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                var existing = await db.HumanCouncilParticipantProfiles
                    .SingleOrDefaultAsync(item => item.Id == runtimePolicy.GetGuid("LocalHumanProfileId"), cancellationToken)
                    .ConfigureAwait(false);
                if (existing is null)
                {
                    existing = new HumanCouncilParticipantProfile { Id = runtimePolicy.GetGuid("LocalHumanProfileId") };
                    db.HumanCouncilParticipantProfiles.Add(existing);
                }

                existing.Id = runtimePolicy.GetGuid("LocalHumanProfileId");
                existing.DisplayName = Normalize(profile.DisplayName, 120, "Human User");
                existing.RoleName = Normalize(profile.RoleName, 180, "Human collaborator");
                existing.Expertise = NormalizeMultiline(profile.Expertise, 2000);
                existing.WorkingStyle = NormalizeMultiline(profile.WorkingStyle, 1200);
                existing.IsEnabled = profile.IsEnabled;
                existing.ProfileVersion = Math.Max(1, existing.ProfileVersion + 1);
                existing.UpdatedAtUtc = DateTime.UtcNow;
                existing.UpdatedBy = Normalize(ambientContext.Current.ActorDisplayName, 120, "Human User");
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                SynchronizeActiveHumanMembership(existing);
                NotifyChanged();
                componentActivity.RecordInformation(
                    "HumanCollaboration",
                    "ProfileSaved",
                    "The local human council participant profile was updated through the main application UI.");
                logger.LogInformation("Human council participant profile version {ProfileVersion} was saved by the local human UI.", existing.ProfileVersion);
                return existing;
            }
            finally
            {
                databaseGate.Release();
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(SaveProfileAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(HumanCollaborationService)}.{nameof(SaveProfileAsync)} failed.");
        throw;
    }
}
}
