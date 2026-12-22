using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>Persists bounded function operation metadata in the existing SystemVariables store; never stores input or output payloads.</summary>
/// <param name="databaseInitialization">Database initialization service dependency used by the DevExpress AI function invocation audit workflow to provide the corresponding application capability.</param>
/// <param name="dbContextFactory">Local gpt memory database context dependency used by the DevExpress AI function invocation audit workflow to provide the corresponding application capability.</param>
/// <param name="vocabulary">Configured approval and deferred invocation statuses.</param>
/// <param name="learning">Consent-bound recording of native Council parameter outcomes.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class DxAiFunctionInvocationAuditService(
    IDatabaseInitializationService databaseInitialization,
    IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory,
    ILocalGptVocabularyService vocabulary,
    CouncilLearningCandidateService learning,
    ILogger<DxAiFunctionInvocationAuditService> logger) : IDxAiFunctionInvocationAuditService
{
    /// <summary>
    /// Defines the audit data type constant used by <see cref="DxAiFunctionInvocationAuditService"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const string AuditDataType = "DxAiFunctionInvocationAudit";
    /// <summary>
    /// Defines the prefix constant used by <see cref="DxAiFunctionInvocationAuditService"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const string Prefix = "DxInvocation.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<DxAiFunctionInvocationAuditEntry>> GetCouncilReadsAsync(
        Guid runId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (runId == Guid.Empty) return [];
            // Audit storage retains 250 entries globally. Missing history never proves a call did not happen.
            var recent = await GetRecentAsync(250, cancellationToken).ConfigureAwait(false);
            return recent.Where(entry => entry.IsReadFor(runId))
                .DistinctBy(entry => entry.OperationId).OrderBy(entry => entry.CreatedAtUtc)
                .ThenBy(entry => entry.OperationId).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionInvocationAuditService.GetCouncilReadsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<DxAiFunctionInvocationAuditEntry?> GetOperationAsync(Guid operationId, CancellationToken cancellationToken = default)
    {
        try
        {
            await databaseInitialization.InitializeAsync(cancellationToken).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var key = Prefix + operationId.ToString("N");
            var record = await db.SystemVariables.AsNoTracking()
                .Where(item => item.DataType == AuditDataType && item.Name == key)
                .Select(item => item.ValueString).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            var entry = record is null ? null : JsonSerializer.Deserialize<DxAiFunctionInvocationAuditEntry>(record);
            if (entry is not null && entry.Status != "HumanApprovalPending")
                return entry;

            var outcomes = await ReadDeferredOutcomesAsync(db, [operationId], cancellationToken).ConfigureAwait(false);
            if (!outcomes.TryGetValue(operationId, out var outcome))
                return entry;

            entry ??= new DxAiFunctionInvocationAuditEntry
            {
                OperationId = operationId,
                FunctionName = outcome.FunctionName,
                CreatedAtUtc = outcome.UpdatedAtUtc
            };
            entry.Status = outcome.ResultStatus;
            entry.Succeeded = outcome.Succeeded;
            return entry;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading the outcome for DX function operation {OperationId} failed.", operationId);
            throw;
        }
    }

    /// <summary>
    /// Performs record as part of the DevExpress AI function invocation audit service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="result">Result value supplied to the DevExpress AI function invocation audit operation and used when producing its result.</param>
    /// <param name="request">Invocation routing metadata; parameters are never persisted.</param>
    /// <param name="context">Server-owned execution context captured at admission.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task RecordAsync(DxAiFunctionInvocationResult result, DxAiFunctionInvocationRequest request, AmbientLocalGptContextSnapshot context, CancellationToken cancellationToken = default)
    {
        try
        {
            await databaseInitialization.InitializeAsync(cancellationToken).ConfigureAwait(false);
            var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using var dbDisposal = db.ConfigureAwait(false);
            var key = Prefix + result.OperationId.ToString("N");
            var entity = await db.SystemVariables.FirstOrDefaultAsync(item => item.Name == key, cancellationToken).ConfigureAwait(false);
            var audit = new DxAiFunctionInvocationAuditEntry
            {
                OperationId = result.OperationId,
                FunctionName = result.FunctionName,
                Status = result.Status,
                Succeeded = result.Succeeded,
                CreatedAtUtc = DateTime.UtcNow,
                CouncilRunId = context.CouncilRunId,
                ChatRunId = context.ExecutionIdentity?.ChatRunId,
                CouncilRound = context.CouncilRunId.HasValue ? context.CouncilRound : null,
                Phase = context.Phase,
                ProjectId = context.ExecutionIdentity is null ? request.ProjectId : context.ExecutionIdentity.ProjectId,
                ProjectRevisionId = context.ExecutionIdentity is null ? request.ProjectVersionId : context.ExecutionIdentity.ProjectRevisionId,
                InputFeedback = result.InputFeedback,
                HandlerDispatched = result.HandlerDispatched,
                DescriptorReadOnly = result.DescriptorReadOnly,
                SchemaHash = result.SchemaHash,
                RequestedBy = context.CouncilRunId.HasValue && request.RequestedBy is { Length: > 0 } actor &&
                    actor.StartsWith("Ollama:", StringComparison.Ordinal) ? actor[..Math.Min(actor.Length, 256)] : context.ActorDisplayName
            };
            if (entity is null)
            {
                entity = new SystemVariable { Name = key, DataType = AuditDataType, ValueString = JsonSerializer.Serialize(audit) };
                db.SystemVariables.Add(entity);
            }
            else
            {
                entity.DataType = AuditDataType;
                entity.ValueString = JsonSerializer.Serialize(audit);
                entity.LastUpdated = audit.CreatedAtUtc;
            }
            // Retention is bounded by a technical storage ceiling. No prompt, parameters or results are persisted.
            var old = await db.SystemVariables.Where(item => item.DataType == AuditDataType)
                .OrderByDescending(item => item.LastUpdated).Skip(250).ToListAsync(cancellationToken).ConfigureAwait(false);
            db.SystemVariables.RemoveRange(old);
            var captured = context.ExecutionIdentity?.CaptureNativeLearning == true && request.NativeCouncilParticipant is { } participant &&
                await learning.StageNativeOperationAsync(db, audit, participant, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (captured) learning.NotifyChanged();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            // Function execution must never be repeated simply because optional audit storage failed.
            logger.LogWarning(exception, "Persisting DX function operation metadata failed for operation {OperationId}.", result.OperationId);
        }
    }

    /// <summary>
    /// Retrieves recent as part of the DevExpress AI function invocation audit service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="take">Take value supplied to the DevExpress AI function invocation audit operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    public async Task<IReadOnlyList<DxAiFunctionInvocationAuditEntry>> GetRecentAsync(int take = 30, CancellationToken cancellationToken = default)
    {
        try
        {
            await databaseInitialization.InitializeAsync(cancellationToken).ConfigureAwait(false);
            var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using var dbDisposal = db.ConfigureAwait(false);
            var records = await db.SystemVariables.AsNoTracking().Where(item => item.DataType == AuditDataType)
                .OrderByDescending(item => item.LastUpdated).Take(Math.Clamp(take, 1, 250))
                .Select(item => item.ValueString).ToListAsync(cancellationToken).ConfigureAwait(false);
            var entries = new List<DxAiFunctionInvocationAuditEntry>();
            foreach (var record in records)
            {
                try
                {
                    var entry = JsonSerializer.Deserialize<DxAiFunctionInvocationAuditEntry>(record);
                    if (entry is not null) entries.Add(entry);
                }
                catch (JsonException exception)
                {
                    logger.LogWarning(exception, "A stored DX function audit record was invalid; the record content was not logged.");
                }
            }
            var pending = entries.Where(entry => entry.Status == "HumanApprovalPending").ToArray();
            if (pending.Length > 0)
            {
                var operations = pending.Select(entry => entry.OperationId).ToArray();
                var outcomes = await ReadDeferredOutcomesAsync(db, operations, cancellationToken).ConfigureAwait(false);
                foreach (var entry in pending)
                {
                    if (outcomes.TryGetValue(entry.OperationId, out var outcome))
                    {
                        entry.Status = outcome.ResultStatus;
                        entry.Succeeded = outcome.Succeeded;
                    }
                }
            }
            return entries;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading sanitized DX function operation history failed.");
            throw;
        }
    }

    private async Task<Dictionary<Guid, DeferredOutcome>> ReadDeferredOutcomesAsync(
        LocalGptMemoryDbContext db, Guid[] operations, CancellationToken cancellationToken)
    {
        try
        {
            var records = await (
                from invocation in db.DeferredDxAiInvocations.AsNoTracking()
                where operations.Contains(invocation.OperationId)
                join request in db.HumanCollaborationRequests.AsNoTracking() on invocation.ApprovalRequestId equals request.Id into requests
                from request in requests.DefaultIfEmpty()
                orderby invocation.UpdatedAtUtc descending, invocation.Id
                select new
                {
                    invocation.OperationId,
                    invocation.FunctionName,
                    invocation.UpdatedAtUtc,
                    invocation.Status,
                    invocation.ResultStatus,
                    ApprovalStatus = request == null ? null : request.Status
                }).ToListAsync(cancellationToken).ConfigureAwait(false);

            var terms = vocabulary.Get();
            var outcomes = new Dictionary<Guid, DeferredOutcome>();
            foreach (var record in records.DistinctBy(record => record.OperationId))
            {
                var completed = record.Status == terms.DeferredCompleted;
                var status = completed || record.Status == terms.DeferredFailed ? record.ResultStatus
                    : record.ApprovalStatus == terms.HumanStatusDeclined ? "HumanApprovalDeclined"
                    : record.ApprovalStatus == terms.HumanStatusExpired ? "HumanApprovalExpired"
                    : record.Status == terms.DeferredCompletedElsewhere ? record.ResultStatus
                    : null;
                if (!string.IsNullOrWhiteSpace(status))
                    outcomes.Add(record.OperationId, new DeferredOutcome(record.FunctionName, record.UpdatedAtUtc, status, completed));
            }
            return outcomes;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionInvocationAuditService.ReadDeferredOutcomesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record DeferredOutcome(string FunctionName, DateTime UpdatedAtUtc, string ResultStatus, bool Succeeded);
}
