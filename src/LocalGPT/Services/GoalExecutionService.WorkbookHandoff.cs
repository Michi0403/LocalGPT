using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;

namespace LocalGPT.Services;

public sealed partial class GoalExecutionService
{
    private bool IsVerifiedWorkbookGoal(string context, string peerId, IEnumerable<string> requiredCapabilities) =>
        !string.IsNullOrWhiteSpace(peerId) &&
        requiredCapabilities.Contains(PublisherDocumentDeliveryStore.Capability, StringComparer.OrdinalIgnoreCase) &&
        string.Equals(ReadDeliveryTarget(context, "WorkbookDeliveryBoundary"), "VerifiedTypedWorkbook", StringComparison.Ordinal) &&
        Guid.TryParse(ReadDeliveryTarget(context, "SessionId"), out var session) && session != Guid.Empty;

    private bool IsWorkbookOnlyVerificationPending(GoalExecutionCheckpoint checkpoint) =>
        checkpoint.State == GoalExecutionState.NeedsVerification && checkpoint.RequiredFunctions.Count == 0 &&
        checkpoint.KeyaccountExpectedArtifacts == 0 &&
        IsVerifiedWorkbookGoal(checkpoint.ExternalProjectContextJson, checkpoint.RequestingPeerId, checkpoint.RequiredCapabilities) &&
        checkpoint.RequiredCapabilities.All(capability =>
            string.Equals(capability, PublisherDocumentDeliveryStore.Capability, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(capability, "publisher.business-context", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(capability, "publisher.documentation.profile", StringComparison.OrdinalIgnoreCase));

    internal async Task<GoalExecutionCheckpoint?> ReconcileVerifiedWorkbookGoalAsync(Guid goalId, CancellationToken cancellationToken)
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

    private async Task<bool> RequestWorkbookHandoffAsync(GoalExecutionCheckpoint checkpoint, MultiModelCouncilRequest request,
        MultiModelCouncilResult result, CancellationToken cancellationToken)
    {
        if (result.RunId == Guid.Empty || !string.IsNullOrEmpty(result.FailureCode) ||
            !IsVerifiedWorkbookGoal(checkpoint.ExternalProjectContextJson, checkpoint.RequestingPeerId, checkpoint.RequiredCapabilities) ||
            !Guid.TryParse(ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "SessionId"), out var sessionId) || sessionId == Guid.Empty ||
            checkpoint.Receipts.Any(receipt => receipt.Evidence.Any(evidence => evidence.Kind is PendingDeliveryRequest or DispatchedDeliveryRequest &&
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
        var requestedTitle = ReadDeliveryTarget(checkpoint.ExternalProjectContextJson, "WorkbookTitle");
        var title = string.IsNullOrWhiteSpace(requestedTitle) ? workbook.GetProperty("sheetName").GetString() : requestedTitle;
        var ambient = services.GetRequiredService<IAmbientLocalGptContext>();
        using var councilContext = ambient.PushCouncil(result.RunId, 0, "Verified workbook handoff");
        var registry = services.GetRequiredService<IDxAiFunctionRegistry>();
        var proposed = await registry.InvokeAsync(DeferredDxAiInvocationService.OrganicBrokerFunction, new DxAiFunctionInvocationRequest
        {
            OperationId = checkpoint.GoalId,
            RequestedBy = "ACORN verified workbook handoff",
            Parameters = JsonSerializer.SerializeToElement(new
            {
                peerId = checkpoint.RequestingPeerId,
                capabilityKey = PublisherDocumentDeliveryStore.Capability,
                payload = new { kind = "spreadsheet", title, sessionId, page, workbook }
            })
        }, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Structured workbook proposal for Goal {GoalId} returned {Status}; the requested cells were omitted.",
            checkpoint.GoalId, proposed.Status);
        return proposed.Status == "HumanApprovalPending" || proposed.Succeeded;
    }
}
