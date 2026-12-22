using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>
/// Coordinates deferred DevExpress AI invocation behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
/// <param name="vocabulary">Local gpt vocabulary service dependency used by the deferred DevExpress AI invocation workflow to provide the corresponding application capability.</param>
/// <param name="dbContextFactory">Local gpt memory database context dependency used by the deferred DevExpress AI invocation workflow to provide the corresponding application capability.</param>
/// <param name="scopeFactory">Service scope factory dependency used by the deferred DevExpress AI invocation workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
/// <param name="collaboration">Notifies open inboxes once a new Council action is durable.</param>
/// <param name="workbookReconciliation">Schedules exact local Goal refresh after durable workbook dispatch.</param>
/// <param name="runtimePolicy">Local gpt runtime policy data service dependency used by the deferred DevExpress AI invocation workflow to provide the corresponding application capability.</param>
public sealed partial class DeferredDxAiInvocationService(ILocalGptVocabularyService vocabulary,
    
    IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory,
    IServiceScopeFactory scopeFactory,
    ILocalGptRuntimePolicyDataService runtimePolicy,
    ILogger<DeferredDxAiInvocationService> logger, IHumanCollaborationService collaboration,
    OneWire.WorkbookGoalReconciliationService? workbookReconciliation = null) : IDeferredDxAiInvocationService
{
    internal const int MaximumParameterCharacters = 64_000;
    internal const string ParameterSizeError = "The exact deferred function parameters exceed the 64,000-character local safety limit.";

    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to database gate state owned by <see cref="DeferredDxAiInvocationService"/>.
    /// </summary>
    private readonly SemaphoreSlim databaseGate = new(1, 1);

    /// <summary>
    /// Performs queue as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="functionName">Function name value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="approvalRequestId">Identifier of the approval request to use for this operation.</param>
    /// <param name="correlationId">Identifier of the correlation to use for this operation.</param>
    /// <param name="councilRunId">Identifier of the council run to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="localWebAssemblyOperator">Whether the trusted local terminal originated this WebAssembly request.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public Task QueueAsync(
        string functionName,
        DxAiFunctionInvocationRequest request,
        Guid approvalRequestId,
        string correlationId,
        Guid? councilRunId,
        CancellationToken cancellationToken = default,
        bool localWebAssemblyOperator = false)
    {
        try
        {
            return QueueCoreAsync(functionName, request, approvalRequestId,
            correlationId, councilRunId, localWebAssemblyOperator, false, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.QueueAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task QueueFromWorkbenchAsync(string functionName, DxAiFunctionInvocationRequest request,
        Guid approvalRequestId, string correlationId, CancellationToken cancellationToken)
    {
        try
        {
            return QueueCoreAsync(functionName, request, approvalRequestId, correlationId, null, false, true, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.QueueFromWorkbenchAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task QueueCoreAsync(string functionName, DxAiFunctionInvocationRequest request, Guid approvalRequestId,
        string correlationId, Guid? councilRunId, bool localWebAssemblyOperator, bool localWorkbenchOperator,
        CancellationToken cancellationToken)
    {
    try
    {
            ArgumentException.ThrowIfNullOrWhiteSpace(functionName);
            ArgumentNullException.ThrowIfNull(request);
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
                if (await db.DeferredDxAiInvocations.AnyAsync(
                        item => item.ApprovalRequestId == approvalRequestId,
                        cancellationToken).ConfigureAwait(false))
                {
                    return;
                }

                var parametersJson = request.Parameters.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                    ? "{}"
                    : request.Parameters.GetRawText();
                if (parametersJson.Length > MaximumParameterCharacters)
                    throw new InvalidOperationException(ParameterSizeError);

                var invocation = new DeferredDxAiInvocation
                {
                    ApprovalRequestId = approvalRequestId,
                    CouncilRunId = councilRunId,
                    LocalWebAssemblyOperator = localWebAssemblyOperator,
                    LocalWorkbenchOperator = localWorkbenchOperator,
                    McpScopeJson = request.McpScope is null ? null : JsonSerializer.Serialize(request.McpScope),
                    OperationId = request.OperationId ?? Guid.NewGuid(),
                    CorrelationId = Limit(correlationId, 180),
                    FunctionName = Limit(functionName, 180),
                    ParametersJson = parametersJson,
                    ConfirmationSummaryHash = Limit(request.ConfirmationSummaryHash, 180),
                    RequestedBy = Limit(request.RequestedBy, 160),
                    ConversationId = request.ConversationId,
                    ProjectId = request.ProjectId,
                    ProjectVersionId = request.ProjectVersionId,
                    ApplicationVersion = Limit(request.ApplicationVersion, 80),
                    Status = vocabulary.Get().DeferredPendingApproval,
                    CreatedAtUtc = DateTime.UtcNow,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                // The card may already have been declined between creating the request and saving its work.
                var declined = vocabulary.Get().HumanStatusDeclined;
                if (await db.HumanCollaborationRequests.AsNoTracking().AnyAsync(x =>
                    x.Id == approvalRequestId && x.Status == declined, cancellationToken).ConfigureAwait(false))
                    invocation.RecordDecline(vocabulary.Get(), DateTime.UtcNow);
                db.DeferredDxAiInvocations.Add(invocation);
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                logger.LogInformation(
                    "Stored deferred DXAI invocation for function {FunctionName} under approval request {ApprovalRequestId}.",
                    functionName,
                    approvalRequestId);
            }
            finally
            {
                databaseGate.Release();
            }

            // The first inbox event may have arrived between the card save and this separate transaction.
            if (councilRunId.HasValue)
                collaboration.NotifyDeferredActionQueued(functionName);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(QueueAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(QueueAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Executes approved for heartbeat as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="councilRunId">Identifier of the council run to use for this operation.</param>
    /// <param name="councilRound">Council round value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    public async Task<IReadOnlyList<DeferredDxAiExecutionOutcome>> ExecuteApprovedForHeartbeatAsync(
        Guid councilRunId,
        int councilRound,
        CancellationToken cancellationToken = default)
    {
    try
    {
            var candidates = await ClaimCandidatesAsync(councilRunId, cancellationToken).ConfigureAwait(false);
            if (candidates.Count == 0)
                return [];

            var outcomes = new List<DeferredDxAiExecutionOutcome>(candidates.Count);
            foreach (var candidate in candidates)
            {
                cancellationToken.ThrowIfCancellationRequested();
                outcomes.Add(await ExecuteCandidateAsync(candidate, councilRound, cancellationToken).ConfigureAwait(false));
            }
            return outcomes;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(ExecuteApprovedForHeartbeatAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(ExecuteApprovedForHeartbeatAsync)} failed.");
        throw;
    }
}

    /// <summary>Checks whether an exact deferred invocation for this Council run is still waiting for the local human approval decision.</summary>
    /// <param name="councilRunId">Identifier of the Council run.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="functionName">Optional registered function name used to narrow the pending approval check.</param>
    /// <returns><see langword="true"/> while at least one invocation remains pending approval.</returns>
    public async Task<bool> HasPendingApprovalForRunAsync(
        Guid councilRunId,
        CancellationToken cancellationToken = default,
        string? functionName = null)
    {
        try
        {
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                var pendingApprovalStatus = vocabulary.Get().DeferredPendingApproval;
                return await db.DeferredDxAiInvocations.AsNoTracking()
                    .AnyAsync(
                        item => item.CouncilRunId == councilRunId && item.Status == pendingApprovalStatus &&
                            (functionName == null || item.FunctionName == functionName),
                        cancellationToken)
                    .ConfigureAwait(false);
            }
            finally
            {
                databaseGate.Release();
            }
        }
        catch (Exception __serviceMethodException)
        {
            if (__serviceMethodException is OperationCanceledException)
                logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(HasPendingApprovalForRunAsync)} was canceled.");
            else
                logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(HasPendingApprovalForRunAsync)} failed.");
            throw;
        }
    }

    /// <summary>
    /// Executes approved for approval request as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="approvalRequestId">Identifier of the approval request to use for this operation.</param>
    /// <param name="councilRound">Council round value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    public async Task<IReadOnlyList<DeferredDxAiExecutionOutcome>> ExecuteApprovedForApprovalRequestAsync(
        Guid approvalRequestId,
        int councilRound = 0,
        CancellationToken cancellationToken = default)
    {
    try
    {
            var candidates = await ClaimCandidatesForApprovalRequestAsync(approvalRequestId, cancellationToken).ConfigureAwait(false);
            if (candidates.Count == 0)
                return [];
            var outcomes = new List<DeferredDxAiExecutionOutcome>(candidates.Count);
            foreach (var candidate in candidates)
                outcomes.Add(await ExecuteCandidateAsync(candidate, councilRound, cancellationToken).ConfigureAwait(false));
            return outcomes;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(ExecuteApprovedForApprovalRequestAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(ExecuteApprovedForApprovalRequestAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs claim candidates for approval request as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="approvalRequestId">Identifier of the approval request to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<List<DeferredDxAiInvocation>> ClaimCandidatesForApprovalRequestAsync(
        Guid approvalRequestId,
        CancellationToken cancellationToken)
    {
    try
    {
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                var candidates = await db.DeferredDxAiInvocations
                    .Where(item => item.ApprovalRequestId == approvalRequestId &&
                        item.Status == vocabulary.Get().DeferredPendingApproval &&
                        item.FunctionName != "council.x.revisit")
                    .OrderBy(item => item.CreatedAtUtc)
                    .Take(8)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (candidates.Count == 0)
                    return [];

                var approvalStatus = await db.HumanCollaborationRequests.AsNoTracking()
                    .Where(item => item.Id == approvalRequestId)
                    .Select(item => item.Status)
                    .SingleOrDefaultAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (approvalStatus == vocabulary.Get().HumanStatusDeclined)
                {
                    foreach (var candidate in candidates)
                        candidate.RecordDecline(vocabulary.Get(), DateTime.UtcNow);
                    await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                    return [];
                }
                if (approvalStatus != vocabulary.Get().HumanStatusApproved)
                    return [];

                foreach (var candidate in candidates)
                {
                    candidate.Status = vocabulary.Get().DeferredExecuting;
                    candidate.AttemptCount++;
                    candidate.LastAttemptAtUtc = DateTime.UtcNow;
                    candidate.UpdatedAtUtc = DateTime.UtcNow;
                }
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return candidates.Select(Clone).ToList();
            }
            finally
            {
                databaseGate.Release();
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(ClaimCandidatesForApprovalRequestAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(ClaimCandidatesForApprovalRequestAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs claim candidates as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="councilRunId">Identifier of the council run to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<List<DeferredDxAiInvocation>> ClaimCandidatesAsync(
        Guid councilRunId,
        CancellationToken cancellationToken)
    {
    try
    {
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                var candidates = await db.DeferredDxAiInvocations
                    .Where(item => item.CouncilRunId == councilRunId &&
                        item.Status == vocabulary.Get().DeferredPendingApproval)
                    .OrderBy(item => item.CreatedAtUtc)
                    .Take(8)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                if (candidates.Count == 0)
                    return [];

                var approvalIds = candidates.Select(item => item.ApprovalRequestId).ToList();
                var approvalStatuses = await db.HumanCollaborationRequests.AsNoTracking()
                    .Where(item => approvalIds.Contains(item.Id))
                    .ToDictionaryAsync(item => item.Id, item => item.Status, cancellationToken)
                    .ConfigureAwait(false);

                var claimed = new List<DeferredDxAiInvocation>();
                foreach (var candidate in candidates)
                {
                    if (!approvalStatuses.TryGetValue(candidate.ApprovalRequestId, out var approvalStatus))
                        continue;
                    if (approvalStatus == vocabulary.Get().HumanStatusDeclined)
                    {
                        candidate.RecordDecline(vocabulary.Get(), DateTime.UtcNow);
                        continue;
                    }
                    if (approvalStatus == vocabulary.Get().HumanStatusConsumed)
                    {
                        candidate.Status = vocabulary.Get().DeferredCompletedElsewhere;
                        candidate.ResultStatus = vocabulary.Get().HumanStatusConsumed;
                        candidate.ResultSummary = "The exact approval was consumed by another retry path.";
                        candidate.CompletedAtUtc = DateTime.UtcNow;
                        candidate.UpdatedAtUtc = DateTime.UtcNow;
                        continue;
                    }
                    if (approvalStatus != vocabulary.Get().HumanStatusApproved)
                        continue;

                    candidate.Status = vocabulary.Get().DeferredExecuting;
                    candidate.AttemptCount++;
                    candidate.LastAttemptAtUtc = DateTime.UtcNow;
                    candidate.UpdatedAtUtc = DateTime.UtcNow;
                    claimed.Add(candidate);
                }
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return claimed.Select(Clone).ToList();
            }
            finally
            {
                databaseGate.Release();
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(ClaimCandidatesAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(ClaimCandidatesAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Executes candidate as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="candidate">Candidate value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="councilRound">Council round value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The deferred DevExpress AI execution outcome produced by the operation.</returns>
    private async Task<DeferredDxAiExecutionOutcome> ExecuteCandidateAsync(
        DeferredDxAiInvocation candidate,
        int councilRound,
        CancellationToken cancellationToken)
    {
        DxAiFunctionInvocationResult result;
        try
        {
            using var scope = scopeFactory.CreateScope();
            var registry = scope.ServiceProvider.GetRequiredService<IDxAiFunctionRegistry>();
            using var document = JsonDocument.Parse(candidate.ParametersJson);
            var request = new DxAiFunctionInvocationRequest
            {
                OperationId = candidate.OperationId,
                Parameters = document.RootElement.Clone(),
                DeferredMcpScope = candidate.McpScopeJson is { } saved
                    ? JsonSerializer.Deserialize<McpInvocationScope>(saved) ?? throw new InvalidDataException()
                    : candidate.CouncilRunId is { } oldRun ? new(null, oldRun, "", "", "") : null,
                UserConfirmed = false,
                AutomaticInvocation = false,
                ConfirmationSummaryHash = string.IsNullOrWhiteSpace(candidate.ConfirmationSummaryHash)
                    ? null
                    : candidate.ConfirmationSummaryHash,
                RequestedBy = $"DeferredApprovedInvocation:{councilRound}",
                ConversationId = candidate.ConversationId,
                ProjectId = candidate.ProjectId,
                ProjectVersionId = candidate.ProjectVersionId,
                ApplicationVersion = candidate.ApplicationVersion
            };
            result = await ((registry, candidate.LocalWebAssemblyOperator, candidate.LocalWorkbenchOperator) switch
            {
                (DxAiFunctionRegistry localRegistry, true, false) =>
                    localRegistry.InvokeWebAssemblyFromOperatorAsync(candidate.FunctionName, request, cancellationToken),
                (DxAiFunctionRegistry localRegistry, false, true) =>
                    localRegistry.InvokeFromOperatorWorkbenchAsync(candidate.FunctionName, request, cancellationToken),
                _ => registry.InvokeAsync(candidate.FunctionName, request, cancellationToken)
            }).ConfigureAwait(false);
            scope.ServiceProvider.GetRequiredService<OneWire.PublisherMediaDeliveryService>().Record(candidate.CouncilRunId, result);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Deferred DXAI invocation {DeferredInvocationId} for function {FunctionName} failed; parameters and returned content were omitted from logs.",
                candidate.Id,
                candidate.FunctionName);
            result = new DxAiFunctionInvocationResult
            {
                FunctionName = candidate.FunctionName,
                OperationId = candidate.OperationId,
                Status = "Failed",
                Succeeded = false,
                Error = "The deferred invocation failed. Review LocalGPT application logs."
            };
        }

        var summary = BuildResultSummary(result);
        await CompleteAsync(candidate.Id, result, summary, cancellationToken).ConfigureAwait(false);

        return new DeferredDxAiExecutionOutcome(
            candidate.Id,
            candidate.ApprovalRequestId,
            candidate.FunctionName,
            result.Succeeded ? vocabulary.Get().DeferredCompleted : vocabulary.Get().DeferredFailed,
            result.Status,
            summary);
    }

    /// <summary>
    /// Performs complete as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="deferredInvocationId">Identifier of the deferred invocation to use for this operation.</param>
    /// <param name="result">Result value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="summary">Summary value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task CompleteAsync(
        Guid deferredInvocationId,
        DxAiFunctionInvocationResult result,
        string summary,
        CancellationToken cancellationToken)
    {
    try
    {
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                var entity = await db.DeferredDxAiInvocations
                    .SingleAsync(item => item.Id == deferredInvocationId, cancellationToken)
                    .ConfigureAwait(false);
                entity.Status = result.Succeeded
                    ? vocabulary.Get().DeferredCompleted
                    : vocabulary.Get().DeferredFailed;
                entity.ResultStatus = Limit(result.Status, 80);
                entity.ResultSummary = summary;
                entity.CompletedAtUtc = DateTime.UtcNow;
                entity.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                if (workbookReconciliation is not null && result.Succeeded && entity.OperationId != Guid.Empty &&
                    ReadDeliveryDispatch(summary, result.Status, out var destination) is { } dispatch &&
                    string.Equals(destination?.CapabilityKey, OneWire.PublisherDocumentDeliveryStore.Capability, StringComparison.OrdinalIgnoreCase) &&
                    dispatch.RequestMessageId == entity.OperationId && dispatch.WorkItemId == entity.OperationId &&
                    dispatch.CorrelationId == entity.OperationId)
                    workbookReconciliation.Request(entity.OperationId);
                logger.LogInformation(
                    "Deferred DXAI invocation {DeferredInvocationId} for function {FunctionName} completed with status {ResultStatus} and success={Succeeded}; returned content was omitted from logs.",
                    entity.Id,
                    entity.FunctionName,
                    entity.ResultStatus,
                    result.Succeeded);
            }
            finally
            {
                databaseGate.Release();
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(CompleteAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(CompleteAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Builds result summary as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="result">Result value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildResultSummary(DxAiFunctionInvocationResult result)
    {
    try
    {
            try
            {
                object? value = result.Value;
                if (result.Value is CodeGenerationExecutionResult generated)
                {
                    value = new
                    {
                        generated.ReviewId,
                        generated.Status,
                        generated.WorkspaceName,
                        generated.ZipFileName,
                        generated.DownloadUrl,
                        generated.BuildStatus,
                        // The compiler error lines and the child revision let a verifying step send precise work back
                        // to the generator through council.x.revisit instead of only reporting that the build failed.
                        generated.BuildDiagnostics,
                        generated.GeneratedRevisionId,
                        WrittenFileCount = generated.WrittenFiles.Count,
                        generated.Warnings
                    };
                }

                var payload = JsonSerializer.Serialize(new
                {
                    result.Status,
                    result.Succeeded,
                    Value = value,
                    result.Error
                });
                return Limit(payload, Math.Max(1, runtimePolicy.GetInt("DeferredDxAiMaximumResultCharacters")));
            }
            catch
            {
                return Limit(
                    JsonSerializer.Serialize(new
                    {
                        result.Status,
                        result.Succeeded,
                        Error = result.Error,
                        ValueSerialization = "The returned value could not be serialized for council context."
                    }),
                    Math.Max(1, runtimePolicy.GetInt("DeferredDxAiMaximumResultCharacters")));
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(BuildResultSummary)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(BuildResultSummary)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs clone as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <returns>The deferred DevExpress AI invocation produced by the operation.</returns>
    private DeferredDxAiInvocation Clone(DeferredDxAiInvocation value) {
    try
    {
        return new()
    {
        Id = value.Id,
        ApprovalRequestId = value.ApprovalRequestId,
        CouncilRunId = value.CouncilRunId,
        LocalWebAssemblyOperator = value.LocalWebAssemblyOperator,
        LocalWorkbenchOperator = value.LocalWorkbenchOperator,
        McpScopeJson = value.McpScopeJson,
        OperationId = value.OperationId,
        CorrelationId = value.CorrelationId,
        FunctionName = value.FunctionName,
        ParametersJson = value.ParametersJson,
        ConfirmationSummaryHash = value.ConfirmationSummaryHash,
        RequestedBy = value.RequestedBy,
        ConversationId = value.ConversationId,
        ProjectId = value.ProjectId,
        ProjectVersionId = value.ProjectVersionId,
        ApplicationVersion = value.ApplicationVersion,
        Status = value.Status,
        AttemptCount = value.AttemptCount,
        CreatedAtUtc = value.CreatedAtUtc,
        UpdatedAtUtc = value.UpdatedAtUtc,
        LastAttemptAtUtc = value.LastAttemptAtUtc
    };
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(Clone)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(Clone)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs limit as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="maxLength">Max length value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string Limit(string? value, int maxLength)
    {
    try
    {
            var normalized = value?.Trim() ?? string.Empty;
            return normalized[..Math.Min(normalized.Length, maxLength)];
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(Limit)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(Limit)} failed.");
        throw;
    }
}
}
