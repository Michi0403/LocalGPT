using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using System.Text.Json;

namespace LocalGPT.Services.OneWire;

/// <summary>Executes one approved workbook effect and reconciles the original request following an uncertain send.</summary>
/// <param name="spooler">Owns work and downloadable result state.</param>
/// <param name="connections">Sends tasks and status queries to connected peers.</param>
/// <param name="deliveries">Joins results to the original approved operation.</param>
/// <param name="policy">Validates the typed cells before reserving a work item.</param>
/// <param name="organicSupport">Produces ordinary invocation status responses.</param>
/// <param name="diagnosticLogger">Receives operation failures without user or document content.</param>
public sealed class ZergWorkbookDelivery(ILogger<ZergWorkbookDelivery> diagnosticLogger,
    IOneWireWorkSpooler spooler,
    IOneWireConnectionRegistry connections,
    PublisherDocumentDeliveryStore deliveries,
    AcornWorkbookPolicy policy,
    IOrganicDxFunctionSupport organicSupport)
{
    internal OneWireWorkItem? RestoreApprovedWorkbook(Guid requestId, Guid? conversationId)
    {
        try
        {
            return deliveries.ReadWorkbookForReconciliation(requestId, conversationId) is { } workbook
            ? spooler.RestoreWorkbook(workbook) : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ZergWorkbookDelivery.RestoreApprovedWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<bool> ReconcileAsync(OneWireWorkItem workbook, CancellationToken cancellationToken)
    {
        try
        {
            return deliveries.RequestWorkbookReconciliationAsync(connections, workbook.Request.TargetPeerId,
            workbook.Request.MessageId, workbook.CorrelationId, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ZergWorkbookDelivery.ReconcileAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<DxAiFunctionInvocationResult> DispatchAsync(OneWireEnvelope envelope,
        DxAiFunctionInvocationRequest invocation, CancellationToken cancellationToken)
    {
        try
        {
            if (!invocation.UserConfirmed || invocation.OperationId is not { } operationId || operationId == Guid.Empty ||
                envelope.NotBeforeUtc is not null ||
                envelope.ExecutionMode is not (OneWireExecutionMode.Once or OneWireExecutionMode.SequentialSpool) ||
                envelope.Properties?["Parameters"] is not { } parameters ||
                !parameters.TryGetProperty("kind", out var kind) || kind.ValueKind != JsonValueKind.String ||
                kind.GetString() != "spreadsheet" || parameters.TryGetProperty("content", out _))
                return organicSupport.Invalid("A typed workbook requires one approved spreadsheet operation with structured cells and no CSV content.");
            if (!policy.TryGetWorkbook(parameters, out var workbook) || !policy.CanSubmitCells(workbook))
                return organicSupport.Invalid("The approved worksheet contains unsupported cells or SUM references.");

            envelope.MessageId = operationId;
            envelope.CorrelationId = operationId;
            envelope.WorkOrderKey = $"workbook:{operationId:N}";
            var peerId = envelope.TargetPeerId;
            var work = spooler.Enqueue(envelope, invocation.ConversationId);

            if (!ReferenceEquals(work.Request, envelope))
            {
                if (work.Status == OneWireWorkStatus.Failed &&
                    !await ReconcileAsync(work, cancellationToken).ConfigureAwait(false))
                    return new DxAiFunctionInvocationResult { Status = "Failed", Error = work.Error };
                return organicSupport.Queued(work, peerId, envelope.CapabilityKey);
            }

            var alreadyRecorded = deliveries.RecordApprovedWorkbook(peerId, envelope, invocation.ConversationId);
            if (alreadyRecorded ? await ReconcileAsync(work, cancellationToken).ConfigureAwait(false)
                : await connections.SendAsync(peerId, envelope, cancellationToken).ConfigureAwait(false))
            {
                return organicSupport.Queued(work, peerId, envelope.CapabilityKey);
            }

            const string error = "PublisherStudio did not acknowledge the workbook. Recover the original operation before requesting another workbook.";
            spooler.Fail(work.Id, error);
            return new DxAiFunctionInvocationResult { Status = "Failed", Error = error };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ZergWorkbookDelivery.DispatchAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
