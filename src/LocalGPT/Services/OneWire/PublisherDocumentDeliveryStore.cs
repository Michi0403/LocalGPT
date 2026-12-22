using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.DataProtection;

namespace LocalGPT.Services.OneWire;

/// <summary>Joins an authenticated document creation receipt to the exact outgoing PublisherStudio request.</summary>
public sealed class PublisherDocumentDeliveryStore
{
    internal const string Capability = "publisher.document.create";
    internal const string ReceiptProperty = "DocumentCreation";
    internal const string WorksheetRejected = "LocalGPT could not verify the returned worksheet against the approved cells and calculations. Inspect the existing workbook in PublisherStudio before requesting another delivery.";

    private readonly JsonSerializerOptions wireReceiptOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly object gate = new();
    private readonly Dictionary<Guid, List<TaskCompletionSource<Receipt>>> queries = [];
    private readonly string directory;
    private readonly IDataProtector protector;
    private readonly IDataProtector downloads;
    private readonly AcornWorkbookPolicy workbookPolicy;
    private readonly WorkbookGoalReconciliationService? workbookReconciliation;
    private readonly ILogger<PublisherDocumentDeliveryStore> logger;

    /// <summary>Uses the user's persistent application data protection keys and delivery directory.</summary>
    /// <param name="protection">Application data protection provider.</param>
    /// <param name="logger">Reports receipt metadata and storage errors.</param>
    /// <param name="workbookPolicy">Selects the workbook verification contract.</param>
    /// <param name="workbookReconciliation">Schedules local Goal verification after the workbook file check.</param>
    public PublisherDocumentDeliveryStore(IDataProtectionProvider protection, ILogger<PublisherDocumentDeliveryStore> logger,
        AcornWorkbookPolicy workbookPolicy, WorkbookGoalReconciliationService? workbookReconciliation = null)
        : this(protection, logger, LocalGptApplicationDataPaths.ResolveUserPath("OneWire", "PublisherDocumentDeliveries"), workbookPolicy)
    {
        this.workbookReconciliation = workbookReconciliation;
    }

    internal PublisherDocumentDeliveryStore(IDataProtectionProvider protection, ILogger<PublisherDocumentDeliveryStore> logger, string directory,
        AcornWorkbookPolicy? workbookPolicy = null)
    {
        this.directory = Path.GetFullPath(directory);
        this.logger = logger;
        this.workbookPolicy = workbookPolicy ?? new AcornWorkbookPolicy(logger);
        protector = protection.CreateProtector("LocalGPT.OneWire.PublisherDocumentDeliveries.v1");
        downloads = protection.CreateProtector("LocalGPT.OneWire.ChatDocument.v1");
    }

    internal bool HasTranscriptDispatch(Guid requestId)
    {
        try
        {
            lock (gate)
                return Read(requestId)?.TranscriptTarget is not null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.HasTranscriptDispatch failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void RecordOutgoing(string peerId, OneWireEnvelope request)
    {
        try
        {
            RecordDispatch(peerId, request);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.RecordOutgoing failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool RecordApprovedWorkbook(string peerId, OneWireEnvelope request, Guid? conversationId)
    {
        try
        {
            return RecordDispatch(peerId, request, claimedWorkbook: true, conversationId);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.RecordApprovedWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool RecordApprovedTranscript(string peerId, OneWireEnvelope request, Guid? conversationId)
    {
        try
        {
            return RecordDispatch(peerId, request, conversationId: conversationId, claimedTranscript: true);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.RecordApprovedTranscript failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool RecordDispatch(string peerId, OneWireEnvelope request, bool claimedWorkbook = false, Guid? conversationId = null,
        bool claimedTranscript = false)
    {
        try
        {
            if (request.MessageType != OneWireMessageType.Invoke || request.CapabilityKey != Capability ||
                !string.Equals(request.SourcePeerId, "localgpt", StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(peerId, request.TargetPeerId, StringComparison.OrdinalIgnoreCase))
            {
                if (claimedWorkbook || claimedTranscript)
                    throw new InvalidOperationException("The approved document does not have a valid request and receiver.");
                return false;
            }

            if (request.MessageId == Guid.Empty || request.CorrelationId == Guid.Empty ||
                request.Properties is null || !request.Properties.TryGetValue("Parameters", out var parameters) ||
                parameters.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("A document creation requires complete delivery identifiers and parameters.");

            var requestedSession = Guid.Empty;
            if (parameters.TryGetProperty("sessionId", out var session) && session.ValueKind == JsonValueKind.String &&
                session.GetString() is { } value && !string.IsNullOrWhiteSpace(value) &&
                (!Guid.TryParse(value, out requestedSession) || requestedSession == Guid.Empty))
                throw new InvalidDataException("A document creation requires a valid requested editor session.");

            TranscriptDestination? transcriptTarget = null;
            if (parameters.TryGetProperty("transcript", out var transcript))
            {
                if (requestedSession == Guid.Empty ||
                    !parameters.TryGetProperty("publicationId", out var publication) || publication.ValueKind != JsonValueKind.String ||
                    !publication.TryGetGuid(out var publicationId) || publicationId == Guid.Empty ||
                    !parameters.TryGetProperty("page", out var page) || !page.TryGetInt32(out var pageNumber) || pageNumber < 1 ||
                    transcript.Deserialize<PublisherGraftTranscript>(wireReceiptOptions) is not { } source)
                    throw new InvalidDataException("A verified transcript requires exact source and destination identities.");
                transcriptTarget = new(publicationId, pageNumber, source);
            }

            var decision = workbookPolicy.TryGetWorkbook(parameters, out var workbook)
                ? workbookPolicy.Decide(request.MessageId, peerId, workbook)
                : null;
            var attempt = decision is null ? null : new ZergAttempt(request.MessageId, decision.Id, null,
                "delivery", "dispatched", DateTimeOffset.UtcNow);
            PageDestination? pageTarget = null;
            if (parameters.TryGetProperty("targetPageId", out var target))
            {
                if (requestedSession == Guid.Empty || target.ValueKind != JsonValueKind.String || !target.TryGetGuid(out var pageId) ||
                    pageId == Guid.Empty || !parameters.TryGetProperty("publicationId", out var pub) || pub.ValueKind != JsonValueKind.String ||
                    !pub.TryGetGuid(out var pubId) || pubId == Guid.Empty || !parameters.TryGetProperty("page", out var position) ||
                    position.ValueKind != JsonValueKind.Number || !position.TryGetInt32(out var index) || index < 1)
                    throw new InvalidDataException("A bound delivery needs an exact session, publication and page.");
                pageTarget = new(pubId, pageId, index);
            }
            var expected = new Delivery(request.MessageId, request.CorrelationId, peerId, requestedSession, null,
                decision, attempt, decision is null && transcriptTarget is null && pageTarget is null ? null : workbookPolicy.Hash(parameters),
                WorkbookOwnerRecorded: claimedWorkbook, ConversationId: conversationId, TranscriptTarget: transcriptTarget, PageTarget: pageTarget);
            if (claimedWorkbook && decision is null)
                throw new InvalidOperationException("The approved operation does not contain a typed workbook.");
            if (claimedTranscript && (transcriptTarget is null || decision is not null))
                throw new InvalidOperationException("The approved operation does not contain an exact verified transcript.");
            lock (gate)
            {
                var existing = Read(request.MessageId);
                if (existing is null)
                {
                    if (transcriptTarget is not null && !claimedTranscript)
                        throw new InvalidOperationException("Verified transcript provenance must come from the approved LocalGPT Whisper action.");
                    Write(expected, overwrite: false);
                    return false;
                }
                if (!Matches(existing, peerId, expected.CorrelationId, requestedSession) ||
                    existing.ApprovedPayloadSha256 != expected.ApprovedPayloadSha256 || existing.TranscriptTarget != transcriptTarget || existing.PageTarget != pageTarget ||
                    (claimedWorkbook && existing.WorkbookOwnerRecorded && existing.ConversationId != conversationId))
                    throw new InvalidOperationException("The original document creation request already has a different owner or payload.");
                if (claimedWorkbook && !existing.WorkbookOwnerRecorded)
                    Write(existing with { WorkbookOwnerRecorded = true, ConversationId = conversationId }, overwrite: true);
                return true;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.RecordDispatch failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal OneWireWorkItem? ReadWorkbookForReconciliation(Guid id, Guid? conversationId)
    {
        try
        {
            lock (gate)
            {
                var delivery = Read(id);
                if (delivery is not { WorkbookOwnerRecorded: true, ApprovedPayloadSha256: { } parametersHash } ||
                    delivery.ConversationId != conversationId || delivery.Decision is null)
                    return null;
                var rejected = IsRejectedWorksheet(delivery);
                return new OneWireWorkItem
                {
                    Id = delivery.RequestMessageId,
                    CorrelationId = delivery.CorrelationId,
                    SourcePeerId = "localgpt",
                    CapabilityKey = Capability,
                    RequestType = OneWireMessageType.Invoke,
                    Status = rejected ? OneWireWorkStatus.Failed : OneWireWorkStatus.Running,
                    Error = rejected ? WorksheetRejected : string.Empty,
                    DocumentConversationId = conversationId,
                    ApprovedDocumentKind = "spreadsheet",
                    ApprovedWorkbookParametersSha256 = parametersHash,
                    Request = new OneWireEnvelope
                    {
                        MessageId = delivery.RequestMessageId,
                        CorrelationId = delivery.CorrelationId,
                        SourcePeerId = "localgpt",
                        TargetPeerId = delivery.PeerId,
                        CapabilityKey = Capability,
                        MessageType = OneWireMessageType.Invoke
                    }
                };
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.ReadWorkbookForReconciliation failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool TryRecordResult(string authenticatedPeerId, OneWireEnvelope response, JsonElement payload)
    {
        if (response.MessageType != OneWireMessageType.WorkResult || response.CapabilityKey != Capability ||
            response.ReplyToMessageId is not { } requestId || requestId == Guid.Empty ||
            !string.Equals(authenticatedPeerId, response.SourcePeerId, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(response.TargetPeerId, "localgpt", StringComparison.OrdinalIgnoreCase))
            return false;

        try
        {
            var receipt = payload.Deserialize<Receipt>(wireReceiptOptions);
            if (receipt is null || receipt.RequestMessageId != requestId || receipt.CorrelationId != response.CorrelationId ||
                !string.Equals(receipt.PeerId, "localgpt", StringComparison.OrdinalIgnoreCase) ||
                receipt.SessionId == Guid.Empty || receipt.PublicationId == Guid.Empty || receipt.PageId == Guid.Empty ||
                receipt.ObjectId == Guid.Empty)
                return false;

            lock (gate)
            {
                var expected = Read(requestId);
                if (expected is null || !Matches(expected, authenticatedPeerId, receipt.CorrelationId, receipt.RequestedSessionId) ||
                    (expected.Receipt is not null && expected.Receipt != receipt) ||
                    (expected.PageTarget is { } page && (page.PublicationId != receipt.PublicationId ||
                        page.PageId != receipt.PageId || page.Page != receipt.Page)) ||
                    (receipt.RequestedSessionId != Guid.Empty && receipt.RequestedSessionId != receipt.SessionId &&
                        (expected.PageTarget is null || expected.Decision != null || expected.TranscriptTarget != null)) ||
                    (expected.TranscriptTarget is { } transcript
                        ? response.SecurityMode != OneWireSecurityMode.EncryptedAndSigned || receipt.Transcript != transcript.Source ||
                            receipt.PublicationId != transcript.PublicationId || receipt.Page != transcript.Page || receipt.Kind != "text"
                        : receipt.Transcript is not null) ||
                    (expected.Decision is null ? receipt.Workbook is not null :
                        response.SecurityMode != OneWireSecurityMode.EncryptedAndSigned || !MatchesWorkbook(expected.Decision, receipt)))
                    return false;
                if (expected.Receipt is null)
                    Write(expected with { Receipt = receipt }, overwrite: true);
                if (expected.Decision is null || expected.WorkbookFileVerified)
                    Notify(requestId, receipt);
                return true;
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not join document creation receipt {RequestMessageId}: {ErrorType}.", requestId, exception.GetType().Name);
            return false;
        }
    }

    internal JsonElement? ReadResultReceipt(string resultJson)
    {
        if (string.IsNullOrWhiteSpace(resultJson))
            return null;

        try
        {
            using var result = JsonDocument.Parse(resultJson);
            if (result.RootElement.ValueKind != JsonValueKind.Object)
                return null;
            foreach (var property in result.RootElement.EnumerateObject())
                if (string.Equals(property.Name, ReceiptProperty, StringComparison.OrdinalIgnoreCase))
                    return property.Value.Clone();
            return null;
        }
        catch (JsonException)
        {
            logger.LogDebug("The document result did not contain valid JSON for a creation receipt.");
            return null;
        }
    }

    internal async Task<Receipt?> RefreshAsync(IOneWireConnectionRegistry connections, string peerId, Guid requestId,
        Guid correlationId, Guid requestedSessionId, CancellationToken cancellationToken)
    {
        TaskCompletionSource<Receipt>? query = null;
        bool typedWorkbook;
        try
        {
            lock (gate)
            {
                var expected = Read(requestId);
                if (expected is null || !Matches(expected, peerId, correlationId, requestedSessionId) || IsRejectedWorksheet(expected))
                    return null;
                if (expected.Receipt is not null && (expected.Decision is null || expected.WorkbookFileVerified))
                    return expected.Receipt;
                typedWorkbook = expected.Decision is not null;
                if (!queries.TryGetValue(requestId, out var waiters))
                    queries.Add(requestId, waiters = []);
                query = new(TaskCreationOptions.RunContinuationsAsynchronously);
                waiters.Add(query);
            }

            if (!await RequestStatusAsync(connections, peerId, requestId, correlationId, requestedSessionId, typedWorkbook, cancellationToken).ConfigureAwait(false))
                return null;
            return await query.Task.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (TimeoutException) { return null; }
        catch (Exception exception)
        {
            logger.LogWarning("Could not refresh document creation receipt {RequestMessageId}: {ErrorType}.", requestId, exception.GetType().Name);
            return null;
        }
        finally
        {
            lock (gate)
            {
                if (query is not null && queries.TryGetValue(requestId, out var waiters) &&
                    waiters.Remove(query) && waiters.Count == 0)
                    queries.Remove(requestId);
            }
        }
    }

    internal Task<bool> RequestWorkbookReconciliationAsync(IOneWireConnectionRegistry connections, string peerId,
        Guid requestId, Guid correlationId, CancellationToken cancellationToken)
    {
        try
        {
            Guid requestedSessionId;
            lock (gate)
            {
                var existing = Read(requestId);
                if (existing?.Decision is null || !Matches(existing, peerId, correlationId, existing.RequestedSessionId) ||
                    IsRejectedWorksheet(existing))
                    return Task.FromResult(false);
                requestedSessionId = existing.RequestedSessionId;
            }
            return RequestStatusAsync(connections, peerId, requestId, correlationId, requestedSessionId,
                typedWorkbook: true, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.RequestWorkbookReconciliationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<bool> RecoverAsync(IOneWireConnectionRegistry connections, OneWireWorkItem item, CancellationToken token)
    {
        if (item.DocumentBytes != null || item.DocumentTransferId != null || item.DocumentConversationId == null ||
            item.CapabilityKey != Capability || item.ApprovedDocumentKind == null ||
            item.Status is OneWireWorkStatus.Declined or OneWireWorkStatus.Cancelled) return false;
        try
        {
            var order = item.Request;
            Delivery? saved;
            lock (gate) saved = Read(order.MessageId);
            if (saved == null || saved.TranscriptTarget != null || saved.Decision != null ||
                !Matches(saved, order.TargetPeerId, order.CorrelationId, saved.RequestedSessionId)) return false;
            return await RequestStatusAsync(connections, saved.PeerId, order.MessageId, saved.CorrelationId,
                saved.RequestedSessionId, false, token, true).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("Cannot query delivery {Id} ({Type}).", item.Id, ex.GetType().Name);
            return false;
        }
    }

    internal Task<bool> RequestStatusAsync(IOneWireConnectionRegistry connections, string peerId, Guid requestId,
        Guid correlationId, Guid requestedSessionId, bool typedWorkbook, CancellationToken cancellationToken, bool returnExisting = false)
    {
        try
        {
            var status = new OneWireEnvelope
            {
                MessageType = OneWireMessageType.WorkStatusRequest,
                SourcePeerId = "localgpt",
                TargetPeerId = peerId,
                CorrelationId = correlationId,
                CapabilityKey = Capability,
                Properties = new Dictionary<string, JsonElement>
                {
                    ["OriginalRequestMessageId"] = JsonSerializer.SerializeToElement(requestId),
                    ["RequestedSessionId"] = JsonSerializer.SerializeToElement(requestedSessionId)
                }
            };
            if (typedWorkbook)
                status.Properties["TypedWorkbook"] = JsonSerializer.SerializeToElement(true);
            if (returnExisting)
                status.Properties["ExistingDocument"] = JsonSerializer.SerializeToElement(true);
            return connections.SendAsync(peerId, status, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.RequestStatusAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Closes a typed delivery only after the actual downloadable bytes match its authenticated readback.</summary>
    internal bool VerifyWorkbookFile(Guid requestId, byte[] bytes)
    {
        try
        {
            Delivery? original;
            lock (gate) original = Read(requestId);
            if (original?.Decision is not { } decision || IsRejectedWorksheet(original) ||
                original.Receipt is not { Workbook: { } workbook } receipt ||
                !MatchesWorkbook(decision, receipt) ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), workbook.Sha256, StringComparison.OrdinalIgnoreCase))
                return false;
            // Parsing a file must not block other deliveries. Recheck the protected binding before committing the verdict.
            var verified = original.WorkbookFileVerified || workbookPolicy.MatchesWorksheet(decision, workbook, bytes);
            lock (gate)
            {
                var delivery = Read(requestId);
                if (delivery?.Decision != decision || delivery.Receipt != receipt || IsRejectedWorksheet(delivery))
                    return false;
                if (!delivery.WorkbookFileVerified)
                {
                    // Only a file matching the authenticated hash can establish a content failure.
                    // A missing or damaged transfer above is still recoverable under the same operation.
                    Write(delivery with
                    {
                        WorkbookFileVerified = verified,
                        Attempt = delivery.Attempt is null ? null : delivery.Attempt with
                        {
                            Stage = "readback", State = verified ? "verified" : "rejected", FinishedUtc = DateTimeOffset.UtcNow
                        }
                    }, overwrite: true);
                    if (delivery.WorkbookOwnerRecorded && delivery.CorrelationId == requestId)
                        workbookReconciliation?.Request(requestId);
                    if (!verified)
                    {
                        logger.LogWarning("Workbook {RequestMessageId} failed independent worksheet verification.", requestId);
                        return false;
                    }
                }
                Notify(requestId, receipt);
                return true;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.VerifyWorkbookFile failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsRejectedWorksheet(Delivery delivery)
    {
        try
        {
            return !delivery.WorkbookFileVerified && delivery.Attempt is { Stage: "readback", State: "rejected", FinishedUtc: not null };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.IsRejectedWorksheet failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Receipt? ReadVerifiedGoalWorkbook(Guid goalId, string peerId, Guid sessionId)
    {
        try
        {
            return ReadGoalWorkbook(goalId, peerId, sessionId) is { WorkbookFileVerified: true } delivery ? delivery.Receipt : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.ReadVerifiedGoalWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal ZergAttempt? ReadRejectedGoalWorkbook(Guid goalId, string peerId, Guid sessionId)
    {
        try
        {
            return ReadGoalWorkbook(goalId, peerId, sessionId) is { } delivery && IsRejectedWorksheet(delivery) ? delivery.Attempt : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.ReadRejectedGoalWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Delivery? ReadGoalWorkbook(Guid goalId, string peerId, Guid sessionId)
    {
        try
        {
            lock (gate)
            {
                var delivery = ReadWorkbookProof(goalId);
                if (delivery is not { WorkbookOwnerRecorded: true, Decision: { } decision,
                        Receipt: { Workbook: not null } receipt } ||
                    !Matches(delivery, peerId, goalId, sessionId) || receipt.RequestMessageId != goalId ||
                    receipt.CorrelationId != goalId || receipt.RequestedSessionId != sessionId || receipt.SessionId != sessionId ||
                    !MatchesWorkbook(decision, receipt))
                    return null;
                return delivery;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.ReadGoalWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Inspection must never assign a run to an unattributed attempt or refresh a receiver.
    internal (string PayloadHash, string TargetIdentity)? ReadWorkbookBinding(Guid goalId, Guid runId, string peerId, Guid sessionId, VerifiedWorkbookExecution proof)
    {
        try
        {
            var delivery = ReadGoalWorkbook(goalId, peerId, sessionId);
            if (delivery is not { WorkbookFileVerified: true, Decision: { } decision, ApprovedPayloadSha256.Length: 64,
                Receipt: { Workbook: { } workbook } native,
                Attempt: { Stage: "readback", State: "verified", FinishedUtc: { } finished } attempt } ||
                delivery.RequestMessageId != goalId || decision.Id != goalId || decision.Contract.Id != goalId ||
                decision.AttemptLimit != 1 || attempt.Id != goalId || attempt.DecisionId != decision.Id ||
                attempt.CouncilRunId != runId || finished < attempt.StartedUtc ||
                proof != new VerifiedWorkbookExecution(decision, attempt, native.PublicationId, native.PageId, native.ObjectId, workbook.Sha256))
                return null;
            return (delivery.ApprovedPayloadSha256, ReceiverIdentity(native, decision.Contract.ExpectedWorksheetSha256));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.ReadWorkbookBinding failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string ReceiverIdentity(Receipt native, string? worksheet)
    {
        try
        {
            var identity = $"{native.SessionId:D}/{native.PublicationId:D}/{native.PageId:D}/{native.ObjectId:D}";
            if (native.Workbook is not { } verified) return identity;
            identity += $"/{verified.Verifier}/{verified.ContentSha256}/{verified.Sha256}";
            return worksheet is null ? identity : identity + "/" + worksheet;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.ReceiverIdentity failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal VerifiedWorkbookExecution? AttributeVerifiedWorkbook(Receipt native, Guid councilRunId, string peerId,
        Guid sessionId, bool requireOwner)
    {
        try
        {
            if (councilRunId == Guid.Empty || native.Workbook is not { } workbook)
                return null;
            lock (gate)
            {
                var delivery = ReadWorkbookProof(native.RequestMessageId);
                if (delivery is not { WorkbookFileVerified: true, Decision: { } decision,
                        Attempt: { Stage: "readback", State: "verified", FinishedUtc: not null } attempt } ||
                    (requireOwner && !delivery.WorkbookOwnerRecorded) || delivery.Receipt != native ||
                    !Matches(delivery, peerId, native.CorrelationId, sessionId) ||
                    decision.Id != native.RequestMessageId || decision.Contract.Id != decision.Id ||
                    attempt.DecisionId != decision.Id || !MatchesWorkbook(decision, native) ||
                    attempt.CouncilRunId is Guid originalRun && originalRun != councilRunId)
                    return null;
                // Return the same attributed attempt on replay, retaining both original timestamps.
                if (attempt.CouncilRunId is null)
                {
                    attempt = attempt with { CouncilRunId = councilRunId };
                    Write(delivery with { Attempt = attempt }, overwrite: true);
                }
                return new(decision, attempt, native.PublicationId, native.PageId, native.ObjectId, workbook.Sha256);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.AttributeVerifiedWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Delivery? ReadWorkbookProof(Guid requestId)
    {
        try
        {
            return Read(requestId);
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or InvalidDataException
            or IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Could not read protected workbook evidence for operation {RequestMessageId} ({ErrorType}).",
                requestId, exception.GetType().Name);
            return null;
        }
    }

    private void Notify(Guid requestId, Receipt receipt)
    {
        try
        {
            if (queries.TryGetValue(requestId, out var waiters))
                foreach (var waiter in waiters)
                    waiter.TrySetResult(receipt);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.Notify failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool MatchesWorkbook(AcornDecision decision, Receipt receipt)
    {
        try
        {
            return receipt.Kind == "spreadsheet" &&
        receipt.Workbook is { RowCount: > 0, ColumnCount: > 0, PopulatedCellCount: > 0, FormulaCount: >= 0 } workbook &&
        workbook.Verifier == decision.Contract.Verifier && !string.IsNullOrWhiteSpace(workbook.SheetName) &&
        workbook.Sha256 is { Length: 64 } && workbook.Sha256.All(char.IsAsciiHexDigit) &&
        string.Equals(workbook.ContentSha256, decision.Contract.InputSha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.MatchesWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool Matches(Delivery expected, string peerId, Guid correlationId, Guid sessionId)
    {
        try
        {
            return expected.CorrelationId == correlationId && expected.RequestedSessionId == sessionId &&
        string.Equals(expected.PeerId, peerId, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.Matches failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Retain the verified document with its chat. Never persist the prompt, approval payload,
    // a transfer handle or a replayable envelope. Ignore partially written or mismatched returns.
    private sealed record ReturnedDocument(Guid Chat, Guid Work, Guid RequestId, Guid Correlation, string Peer,
        string Order, DateTimeOffset Created, DateTimeOffset Updated, string Kind, byte[] Bytes);

    internal void Remember(OneWireWorkItem item)
    {
        if (item.CapabilityKey != Capability || item.DocumentConversationId is not Guid chat || chat == Guid.Empty ||
            item.Status != OneWireWorkStatus.Completed || item.DocumentBytes is not { Length: > 0 } bytes ||
            item.DocumentKind is not { } kind || item.ApprovedDocumentKind != kind) return;
        try
        {
            var order = item.Request;
            var saved = new ReturnedDocument(chat, item.Id, order.MessageId, item.CorrelationId, order.TargetPeerId,
                order.WorkOrderKey?.StartsWith("chat-file:", StringComparison.Ordinal) == true ? order.WorkOrderKey : "",
                item.CreatedUtc, item.UpdatedUtc, kind, bytes);
            var path = Path.Combine(directory, $"{chat:N}-{item.Id:N}.returned");
            if (File.Exists(path)) return;
            Directory.CreateDirectory(directory);
            AtomicWrite(path, downloads.Protect(JsonSerializer.SerializeToUtf8Bytes(saved)), false);
        }
        catch (Exception ex)
        {
            logger.LogWarning("Cannot retain returned document {Id} ({Type}).", item.Id, ex.GetType().Name);
            item.Error = "Download this copy before closing LocalGPT. The file could not be saved with the chat.";
        }
    }

    internal IReadOnlyList<OneWireWorkItem> Restore(Guid chat)
    {
        try
        {
            return RestoreFiles(chat, null);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.Restore failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // A native preview tab may reload before its chat. Only recover that exact protected return.
    internal OneWireWorkItem? RestoreDownload(Guid work)
    {
        try
        {
            var matches = RestoreFiles(null, work);
            return matches.Count == 1 ? matches[0] : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.RestoreDownload failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<OneWireWorkItem> RestoreFiles(Guid? chat, Guid? work)
    {
        var items = new List<OneWireWorkItem>();
        if (chat.HasValue == work.HasValue || chat == Guid.Empty || work == Guid.Empty || !Directory.Exists(directory)) return items;
        var pattern = chat.HasValue ? $"{chat:N}-*.returned" : $"*-{work:N}.returned";
        try
        {
            foreach (var path in Directory.EnumerateFiles(directory, pattern))
            {
                try
                {
                    if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) continue;
                    var saved = JsonSerializer.Deserialize<ReturnedDocument>(downloads.Unprotect(File.ReadAllBytes(path)));
                    if (saved == null || saved.Chat == Guid.Empty || saved.Work == Guid.Empty || saved.Bytes is not { Length: > 0 } ||
                        (chat.HasValue && saved.Chat != chat) || (work.HasValue && saved.Work != work) ||
                        Path.GetFileName(path) != $"{saved.Chat:N}-{saved.Work:N}.returned") continue;
                    var placement = Read(saved.RequestId)?.Receipt;
                    items.Add(new OneWireWorkItem
                    {
                        Id = saved.Work, CorrelationId = saved.Correlation, SourcePeerId = "localgpt",
                        CapabilityKey = Capability, RequestType = OneWireMessageType.Invoke, DocumentConversationId = saved.Chat,
                        CreatedUtc = saved.Created, UpdatedUtc = saved.Updated, Status = OneWireWorkStatus.Completed,
                        ApprovedDocumentKind = saved.Kind, DocumentKind = saved.Kind, DocumentBytes = saved.Bytes,
                        ResultJson = placement == null ? "" : JsonSerializer.Serialize(placement),
                        Request = new OneWireEnvelope { MessageId = saved.RequestId, CorrelationId = saved.Correlation,
                            SourcePeerId = "localgpt", TargetPeerId = saved.Peer, WorkOrderKey = saved.Order, CapabilityKey = Capability }
                    });
                }
                catch (Exception ex) when (ex is IOException or CryptographicException or JsonException or UnauthorizedAccessException)
                {
                    logger.LogWarning("Unreadable protected document skipped ({Type}).", ex.GetType().Name);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Cannot enumerate saved downloads ({Type}).", ex.GetType().Name);
        }
        return items;
    }

    private Delivery? Read(Guid id)
    {
        try
        {
            try
            {
                var data = File.ReadAllBytes(Path.Combine(directory, $"{id:N}.delivery"));
                var delivery = JsonSerializer.Deserialize<Delivery>(protector.Unprotect(data));
                return delivery?.RequestMessageId == id ? delivery
                    : throw new InvalidDataException("The document creation delivery has an unexpected request identity.");
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.Read failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void Write(Delivery delivery, bool overwrite)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var destination = Path.Combine(directory, $"{delivery.RequestMessageId:N}.delivery");
            AtomicWrite(destination, protector.Protect(JsonSerializer.SerializeToUtf8Bytes(delivery)), overwrite);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.Write failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void AtomicWrite(string destination, byte[] data, bool overwrite)
    {
        try
        {
            var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, destination, overwrite);
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning("Could not remove a temporary document delivery receipt: {ErrorType}.", exception.GetType().Name);
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherDocumentDeliveryStore.AtomicWrite failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal sealed record Receipt(Guid RequestMessageId, Guid CorrelationId, string PeerId, Guid RequestedSessionId,
        Guid SessionId, Guid PublicationId, Guid PageId, Guid ObjectId, string Kind, int Page, string Presentation,
        WorkbookReadback? Workbook = null, PublisherGraftTranscript? Transcript = null);

    internal sealed record WorkbookReadback(string SheetName, int RowCount, int ColumnCount, int PopulatedCellCount,
        int FormulaCount, string Sha256, string ContentSha256, string Verifier);

    private sealed record PageDestination(Guid PublicationId, Guid PageId, int Page);
    private sealed record TranscriptDestination(Guid PublicationId, int Page, PublisherGraftTranscript Source);

    private sealed record Delivery(Guid RequestMessageId, Guid CorrelationId, string PeerId, Guid RequestedSessionId,
        Receipt? Receipt, AcornDecision? Decision = null, ZergAttempt? Attempt = null, string? ApprovedPayloadSha256 = null,
        bool WorkbookFileVerified = false, bool WorkbookOwnerRecorded = false, Guid? ConversationId = null, TranscriptDestination? TranscriptTarget = null, PageDestination? PageTarget = null);
}
