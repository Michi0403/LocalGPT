using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;

namespace LocalGPT.Services;

/// <summary>Matches a returned workbook to its requested delivery.</summary>
public sealed partial class GoalExecutionService
{
    private bool IsVerifiedWorkbookGoal(string context, string peerId, IEnumerable<string> requiredCapabilities)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(peerId) &&
        requiredCapabilities.Contains(PublisherDocumentDeliveryStore.Capability, StringComparer.OrdinalIgnoreCase) &&
        string.Equals(ReadDeliveryTarget(context, "WorkbookDeliveryBoundary"), "VerifiedTypedWorkbook", StringComparison.Ordinal) &&
        Guid.TryParse(ReadDeliveryTarget(context, "SessionId"), out var session) && session != Guid.Empty;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.IsVerifiedWorkbookGoal failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsWorkbookOnlyVerificationPending(GoalExecutionCheckpoint checkpoint)
    {
        try
        {
            return checkpoint.State == GoalExecutionState.NeedsVerification && checkpoint.RequiredFunctions.Count == 0 &&
        checkpoint.KeyaccountExpectedArtifacts == 0 &&
        IsVerifiedWorkbookGoal(checkpoint.ExternalProjectContextJson, checkpoint.RequestingPeerId, checkpoint.RequiredCapabilities) &&
        checkpoint.RequiredCapabilities.All(capability =>
            string.Equals(capability, PublisherDocumentDeliveryStore.Capability, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(capability, "publisher.business-context", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(capability, "publisher.documentation.profile", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.IsWorkbookOnlyVerificationPending failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<GoalExecutionCheckpoint?> ReconcileVerifiedWorkbookGoalAsync(Guid goalId, CancellationToken cancellationToken)
    {
        try
        {
            using var lease = await ledger.AcquireAsync(goalId, cancellationToken).ConfigureAwait(false);
            var checkpoint = await ledger.LoadAsync(goalId, cancellationToken).ConfigureAwait(false);
            if (checkpoint is null || !IsWorkbookOnlyVerificationPending(checkpoint) ||
                !Guid.TryParse(ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "SessionId"), out var sessionId))
                return checkpoint;

            if (documentDeliveries.ReadVerifiedGoalWorkbook(goalId, checkpoint.RequestingPeerId, sessionId) is { } workbook)
                await RefreshApprovalGatedRequestsAsync(checkpoint, cancellationToken, workbook).ConfigureAwait(false);
            else if (documentDeliveries.ReadRejectedGoalWorkbook(goalId, checkpoint.RequestingPeerId, sessionId) is { } attempt)
            {
                if (checkpoint.Receipts.Any(row => row.Evidence.Any(item => item.Kind == "WorkbookReadbackRejected")))
                    return checkpoint;
                foreach (var receipt in checkpoint.Receipts.Where(item => item.CouncilRunId != Guid.Empty))
                {
                    var requests = await ObserveApprovalGatedRequestsAsync(checkpoint, receipt.CouncilRunId, cancellationToken)
                        .ConfigureAwait(false);
                    var sent = requests.FirstOrDefault(item => item.Kind == DispatchedDeliveryRequest &&
                        item.CapabilityKey == PublisherDocumentDeliveryStore.Capability &&
                        item.DeliveryDispatch is { } dispatch && IsGoalDispatch(checkpoint, dispatch));
                    if (sent is null) continue;
                    receipt.Evidence.Add(new GoalExecutionEvidence
                    {
                        Kind = "WorkbookReadbackRejected", Succeeded = false, CouncilRunId = receipt.CouncilRunId,
                        Source = $"Attempt {attempt.Id:D}. {PublisherDocumentDeliveryStore.WorksheetRejected}",
                        CapabilityKey = sent.CapabilityKey, DeliveryDispatch = sent.DeliveryDispatch
                    });
                    await ledger.SaveAsync(checkpoint, cancellationToken).ConfigureAwait(false);
                    break;
                }
            }
            return checkpoint;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ReconcileVerifiedWorkbookGoalAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<bool> RequestWorkbookHandoffAsync(GoalExecutionCheckpoint checkpoint, MultiModelCouncilRequest request,
        MultiModelCouncilResult result, CancellationToken cancellationToken)
    {
        try
        {
            if (result.RunId == Guid.Empty || !string.IsNullOrEmpty(result.FailureCode) ||
                !IsVerifiedWorkbookGoal(checkpoint.ExternalProjectContextJson, checkpoint.RequestingPeerId, checkpoint.RequiredCapabilities) ||
                !Guid.TryParse(ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "SessionId"), out var sessionId) || sessionId == Guid.Empty ||
                checkpoint.Receipts.Any(receipt => receipt.Evidence.Any(evidence => evidence.BalanceCheck is not null ||
                    evidence.Kind is PendingDeliveryRequest or DispatchedDeliveryRequest &&
                    evidence.CapabilityKey == PublisherDocumentDeliveryStore.Capability)))
                return false;

            using var context = JsonDocument.Parse(checkpoint.ExternalProjectContextJson);
            if (!context.RootElement.TryGetProperty("Page", out var pageElement) || pageElement.ValueKind != JsonValueKind.Number ||
                !pageElement.TryGetInt32(out var page) || page < 1)
                return false;

            var scope = serviceScopeFactory.CreateAsyncScope();
            await using var configuredScope = scope.ConfigureAwait(false);
            var services = scope.ServiceProvider;
            var workbookPolicy = services.GetRequiredService<AcornWorkbookPolicy>();
            // Score only model-supplied rows. The operator's sheet name cannot change the training verdict.
            bool? cellsAccepted = workbookPolicy.TryReadResultCandidate(result, out var workbook)
                ? workbookPolicy.CanSubmitCells(workbook) : null;
            if (request.SaveToMemory)
                await services.GetRequiredService<CouncilLearningCandidateService>()
                    .ObserveWorkbookProposalAsync(request, result, cellsAccepted, cancellationToken).ConfigureAwait(false);
            if (cellsAccepted is null)
            {
                logger.LogInformation("Goal {GoalId} did not yield a structured workbook candidate to submit for review.", checkpoint.GoalId);
                return false;
            }

            if (!workbookPolicy.TryBindWorksheetName(context.RootElement, workbook, out var boundWorkbook))
            {
                logger.LogWarning("Goal {GoalId} has an invalid exact worksheet name. No approval was requested.", checkpoint.GoalId);
                return false;
            }
            workbook = boundWorkbook;
            if (!cellsAccepted.Value)
            {
                logger.LogWarning("Goal {GoalId} contains unsupported workbook cells or SUM references. No approval was requested.", checkpoint.GoalId);
                return false;
            }
            var requestedBy = "ACORN verified workbook handoff";
            var checks = context.RootElement.EnumerateObject().Where(field =>
                field.Name.Equals("WorkbookBalanceRows", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (checks.Length != 0)
            {
                if (checks.Length != 1 || !checks[0].NameEquals("WorkbookBalanceRows") ||
                    checkpoint.Receipts.SelectMany(row => row.Evidence).Any(item =>
                        item.CapabilityKey == PublisherDocumentDeliveryStore.Capability && IsDeliveryRequestObservation(item)) ||
                    checkpoint.Receipts.Where(row => row.CouncilRunId == result.RunId).ToArray() is not [var step] ||
                    step.Answer != result.FinalAnswer || step.State != GoalExecutionState.Running)
                    return false;

                var movements = checks[0].Value;
                var ready = workbookPolicy.TryReviewBalances(movements, workbook, out var reviewed, out var changes);
                var contextHash = WorkbookSourceDigest(checkpoint.ExternalProjectContextJson);
                var answerHash = WorkbookSourceDigest(step.Answer);
                var matched = ready && changes.Length == 0;
                step.Evidence.Add(new GoalExecutionEvidence
                {
                    Kind = "WorkbookBalanceCheck", CouncilRunId = result.RunId, Succeeded = matched,
                    Source = matched ? "The proposed balances and total matched the supplied movements." :
                        ready ? "The proposed balances or total require correction." :
                        "Check the supplied movements, row labels, row order and numeric column. No workbook was submitted.",
                    BalanceCheck = new(contextHash, answerHash, matched ? workbookPolicy.Hash(reviewed) : null, [])
                });
                if (ready && !matched)
                {
                    requestedBy = changes.Length <= 12 ? "ACORN workbook review after correcting " + string.Join(", ", changes)
                        : $"ACORN workbook review after correcting {changes.Length} cells in column B";
                    step.Evidence.Add(new GoalExecutionEvidence
                    {
                        Kind = "WorkbookBalanceRevision", CouncilRunId = result.RunId, Succeeded = true,
                        Source = requestedBy, BalanceCheck = new(contextHash, answerHash, workbookPolicy.Hash(reviewed), changes)
                    });
                    result.Warnings.Add(requestedBy + ". Review the corrected worksheet before approving delivery.");
                }
                // Write the original verdict and the exact review input before contacting the approval broker.
                await ledger.SaveAsync(checkpoint, cancellationToken).ConfigureAwait(false);
                if (!ready)
                {
                    result.Warnings.Add(step.Evidence[^1].Source);
                    return false;
                }
                if (request.SaveToMemory)
                    await services.GetRequiredService<CouncilLearningCandidateService>()
                        .ObserveWorkbookBalanceAsync(request, result, workbookPolicy.Hash(movements), matched, cancellationToken)
                        .ConfigureAwait(false);
                workbook = reviewed;
            }
            var ambient = services.GetRequiredService<IAmbientLocalGptContext>();
            using var councilContext = ambient.PushCouncil(result.RunId, 0, "Verified workbook handoff");
            var registry = services.GetRequiredService<IDxAiFunctionRegistry>();
            var proposed = await registry.InvokeAsync(DeferredDxAiInvocationService.OrganicBrokerFunction, new DxAiFunctionInvocationRequest
            {
                OperationId = checkpoint.GoalId,
                RequestedBy = requestedBy,
                Parameters = JsonSerializer.SerializeToElement(new
                {
                    peerId = checkpoint.RequestingPeerId,
                    capabilityKey = PublisherDocumentDeliveryStore.Capability,
                    payload = WorkbookPayload(checkpoint, sessionId, page, workbook)
                })
            }, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Structured workbook proposal for Goal {GoalId} returned {Status}; the requested cells were omitted.",
                checkpoint.GoalId, proposed.Status);
            return proposed.Status == "HumanApprovalPending" || proposed.Succeeded;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.RequestWorkbookHandoffAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private JsonElement WorkbookPayload(GoalExecutionCheckpoint checkpoint, Guid sessionId, int page, JsonElement workbook)
    {
        try
        {
            var requestedTitle = ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "WorkbookTitle");
            var title = string.IsNullOrWhiteSpace(requestedTitle) ? workbook.GetProperty("sheetName").GetString() : requestedTitle;
            return JsonSerializer.SerializeToElement(new { kind = "spreadsheet", title, sessionId, page, workbook });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.WorkbookPayload failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string WorkbookSourceDigest(string value)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.WorkbookSourceDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool MatchesWorkbookReview(GoalExecutionCheckpoint checkpoint, GoalExecutionStepReceipt step, string inputSha256)
    {
        try
        {
            using var context = JsonDocument.Parse(checkpoint.ExternalProjectContextJson);
            var checks = step.Evidence.Where(item => item.BalanceCheck is not null).ToArray();
            var fields = context.RootElement.EnumerateObject().Where(field =>
                field.Name.Equals("WorkbookBalanceRows", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (fields.Length == 0) return checks.Length == 0;
            if (fields.Length != 1 || !fields[0].NameEquals("WorkbookBalanceRows") ||
                checks is not ([{ Kind: "WorkbookBalanceCheck", Succeeded: true }] or
                    [{ Kind: "WorkbookBalanceCheck", Succeeded: false }, { Kind: "WorkbookBalanceRevision", Succeeded: true }]))
                return false;
            var contextHash = WorkbookSourceDigest(checkpoint.ExternalProjectContextJson);
            var answerHash = WorkbookSourceDigest(step.Answer);
            return string.Equals(checks[^1].BalanceCheck!.ReviewSha256, inputSha256, StringComparison.OrdinalIgnoreCase) && checks.All(item =>
                item.CouncilRunId == step.CouncilRunId && item.BalanceCheck!.ContextSha256 == contextHash &&
                item.BalanceCheck.AnswerSha256 == answerHash);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.MatchesWorkbookReview failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
