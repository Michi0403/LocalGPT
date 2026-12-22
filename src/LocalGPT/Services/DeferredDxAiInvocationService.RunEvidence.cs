using System.Text.Json;
using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>
/// Read-only run evidence for goal review: which approval-gated function requests a Council run recorded and where
/// each one stands. No parameters or results leave the deferred store through this view.
/// </summary>
public sealed partial class DeferredDxAiInvocationService
{
    internal const string OrganicBrokerFunction = "organic.plugin.invoke";

    /// <inheritdoc />
    public async Task<bool> HasReviewExecutionRequestAsync(Guid councilRunId, DxAiFunctionInvocationRequest execution,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (councilRunId == Guid.Empty || execution.Parameters.ValueKind != JsonValueKind.Object ||
                string.IsNullOrWhiteSpace(execution.ConfirmationSummaryHash)) return false;
            var parameters = execution.Parameters.GetRawText();
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            return await db.DeferredDxAiInvocations.AsNoTracking().AnyAsync(x =>
                x.CouncilRunId == councilRunId && x.FunctionName == "codegen.review.execute" &&
                x.ProjectId == execution.ProjectId && x.ProjectVersionId == execution.ProjectVersionId &&
                x.ConversationId == execution.ConversationId && x.ConfirmationSummaryHash == execution.ConfirmationSummaryHash &&
                x.ParametersJson == parameters && db.HumanCollaborationRequests.Any(h =>
                    h.Id == x.ApprovalRequestId && h.CouncilRunId == councilRunId && h.CorrelationId == x.CorrelationId),
                cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.HasReviewExecutionRequestAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Lists the approval-gated function requests one Council run recorded, as technical evidence for goal review.
    /// </summary>
    /// <param name="councilRunId">Identifier of the Council run.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>Function name, status and timestamps of each recorded request, oldest first.</returns>
    public Task<IReadOnlyList<DeferredDxAiInvocationSummary>> GetForRunAsync(
        Guid councilRunId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return ReadRunRequestsAsync(councilRunId, null, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.GetForRunAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DeferredDxAiInvocationSummary>> GetForRunFunctionsAsync(
        Guid councilRunId, IReadOnlyCollection<string> functionNames, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(functionNames);
            if (functionNames.Count == 0)
                return [];
            var names = functionNames.Select(name => name.ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToArray();
            return await ReadRunRequestsAsync(councilRunId, names, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.GetForRunFunctionsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<IReadOnlyList<DeferredDxAiInvocationSummary>> ReadRunRequestsAsync(
        Guid councilRunId, string[]? names, CancellationToken cancellationToken)
    {
        try
        {
            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);
                var query = db.DeferredDxAiInvocations.AsNoTracking().Where(item => item.CouncilRunId == councilRunId);
                if (names is not null)
                    query = query.Where(item => names.Contains(item.FunctionName.ToUpper()));
                var rows = await query
                    .OrderBy(item => item.CreatedAtUtc)
                    .ThenBy(item => item.Id)
                    .Select(item => new DeferredDxAiInvocationSummary(
                        item.Id, item.ApprovalRequestId, item.FunctionName, item.Status, item.ResultStatus, item.UpdatedAtUtc))
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
                logger.LogDebug("Council run {CouncilRunId} recorded {Count} approval-gated function request(s).", councilRunId, rows.Count);
                return rows;
            }
            finally
            {
                databaseGate.Release();
            }
        }
        catch (Exception __serviceMethodException)
        {
            if (__serviceMethodException is OperationCanceledException)
                logger.LogDebug(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(GetForRunAsync)} was canceled.");
            else
                logger.LogError(__serviceMethodException, $"Service method {nameof(DeferredDxAiInvocationService)}.{nameof(GetForRunAsync)} failed.");
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<DeferredGoalDeliveryEvidence>> GetForRunDeliveryAsync(
        Guid councilRunId, IReadOnlyList<GoalDeliveryRequirement> requirements, CancellationToken cancellationToken = default)
    {
        try
        {
            var bound = requirements.Where(item => !string.IsNullOrWhiteSpace(item.PeerId) &&
                !string.IsNullOrWhiteSpace(item.Target)).ToArray();
            var names = bound.SelectMany(item => item.FunctionNames)
                .Select(name => name.ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToArray();
            if (names.Length == 0)
                return [];

            await databaseGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
                var rows = await db.DeferredDxAiInvocations.AsNoTracking()
                    .Where(item => item.CouncilRunId == councilRunId && names.Contains(item.FunctionName.ToUpper()))
                    .OrderBy(item => item.CreatedAtUtc).ThenBy(item => item.Id)
                    .Select(item => new
                    {
                        Summary = new DeferredDxAiInvocationSummary(
                            item.Id, item.ApprovalRequestId, item.FunctionName, item.Status, item.ResultStatus, item.UpdatedAtUtc),
                        item.ParametersJson,
                        item.ResultSummary
                    })
                    .ToListAsync(cancellationToken).ConfigureAwait(false);
                var observations = new List<DeferredGoalDeliveryEvidence>();
                foreach (var row in rows)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        using var parameters = JsonDocument.Parse(row.ParametersJson);
                        var invocation = parameters.RootElement;
                        var brokered = string.Equals(row.Summary.FunctionName, OrganicBrokerFunction, StringComparison.OrdinalIgnoreCase);
                        var payload = brokered ? ReadDeliveryProperty(invocation, "payload") : invocation;
                        var requestedPeer = ReadDeliveryString(invocation, "peerId");
                        var requestedCapability = ReadDeliveryString(invocation, "capabilityKey");
                        var dispatch = ReadDeliveryDispatch(row.ResultSummary, row.Summary.ResultStatus, out var value);
                        foreach (var requirement in bound)
                        {
                            var target = ReadDeliveryString(payload, requirement.TargetParameter);
                            if (!brokered && requirement.TargetParameter == "target")
                                target = target.Trim();
                            if (requirement.TargetParameter == "sessionId")
                                target = Guid.TryParse(target, out var sessionId) ? sessionId.ToString("D") : string.Empty;
                            if (!requirement.FunctionNames.Contains(row.Summary.FunctionName, StringComparer.OrdinalIgnoreCase) ||
                                (brokered && !string.Equals(requestedCapability, requirement.CapabilityKey, StringComparison.OrdinalIgnoreCase)) ||
                                !string.Equals(target, requirement.Target, StringComparison.Ordinal) ||
                                ((brokered || requestedPeer.Length > 0) && !string.Equals(requestedPeer, requirement.PeerId, StringComparison.OrdinalIgnoreCase)) ||
                                (value is not null && (!string.Equals(value.Value.PeerId, requirement.PeerId, StringComparison.OrdinalIgnoreCase) ||
                                    !string.Equals(value.Value.CapabilityKey, requirement.CapabilityKey, StringComparison.OrdinalIgnoreCase))))
                                continue;
                            observations.Add(new DeferredGoalDeliveryEvidence(requirement.CapabilityKey, row.Summary, dispatch));
                        }
                    }
                    catch (JsonException)
                    {
                        logger.LogWarning("Deferred delivery request {DeferredInvocationId} has malformed stored parameters.", row.Summary.DeferredInvocationId);
                    }
                }
                return observations;
            }
            finally
            {
                databaseGate.Release();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.GetForRunDeliveryAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private DeferredDeliveryDispatch? ReadDeliveryDispatch(string summary, string status,
        out (string PeerId, string CapabilityKey)? destination)
    {
        try
        {
            destination = null;
            if (!string.Equals(status, "Queued", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(summary))
                return null;
            try
            {
                using var document = JsonDocument.Parse(summary);
                var root = document.RootElement;
                var value = ReadDeliveryProperty(root, "Value");
                if (ReadDeliveryProperty(root, "Succeeded").ValueKind != JsonValueKind.True ||
                    value.ValueKind != JsonValueKind.Object)
                    return null;
                destination = (ReadDeliveryString(value, "PeerId"), ReadDeliveryString(value, "CapabilityKey"));
                if (!Guid.TryParse(ReadDeliveryString(value, "WorkItemId"), out var workItem) || workItem == Guid.Empty ||
                    !Guid.TryParse(ReadDeliveryString(value, "CorrelationId"), out var correlation) || correlation == Guid.Empty)
                    return null;
                Guid? message = Guid.TryParse(ReadDeliveryString(value, "RequestMessageId"), out var messageId) && messageId != Guid.Empty
                    ? messageId : null;
                return new DeferredDeliveryDispatch(workItem, correlation, message);
            }
            catch (JsonException)
            {
                // A legacy result summary can be truncated. Keep its approval evidence without treating it as a dispatch receipt.
                return null;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.ReadDeliveryDispatch failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private JsonElement ReadDeliveryProperty(JsonElement element, string name)
    {
        try
        {
            return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.ReadDeliveryProperty failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ReadDeliveryString(JsonElement element, string name)
    {
        try
        {
            var value = ReadDeliveryProperty(element, name);
            return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DeferredDxAiInvocationService.ReadDeliveryString failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <inheritdoc />
    public async Task<string> GetCodeGenerationBuildEvidenceAsync(Guid councilRunId, Guid reviewId, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            var candidates = await db.DeferredDxAiInvocations.AsNoTracking()
                .Where(item => item.CouncilRunId == councilRunId && item.FunctionName == "codegen.review.execute")
                .OrderByDescending(item => item.UpdatedAtUtc).Select(item => item.ResultSummary)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var candidate in candidates)
            {
                try
                {
                    using var json = JsonDocument.Parse(candidate);
                    if (json.RootElement.TryGetProperty("Value", out var value) && value.ValueKind == JsonValueKind.Object &&
                        value.TryGetProperty("ReviewId", out var id) && id.TryGetGuid(out var actual) && actual == reviewId &&
                        value.TryGetProperty("Status", out var status) && status.GetString() == CodeGenerationReviewStatuses.BuildFailed &&
                        value.TryGetProperty("BuildDiagnostics", out var diagnostic) && diagnostic.ValueKind == JsonValueKind.String)
                        return diagnostic.GetString() ?? string.Empty;
                }
                catch (JsonException exception) { logger.LogDebug(exception, "A deferred code-generation result is not a complete JSON receipt."); }
            }
            return string.Empty;
        }
        catch (Exception exception) { logger.LogError(exception, "Reading exact compiler evidence for Council {CouncilRunId} failed.", councilRunId); throw; }
    }
}
