using System.Text.Json;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.DataProtection;

namespace LocalGPT.Services.OneWire;

/// <summary>Joins an authenticated document creation receipt to the exact outgoing PublisherStudio request.</summary>
public sealed class PublisherDocumentDeliveryStore
{
    internal const string Capability = "publisher.document.create";
    internal const string ReceiptProperty = "DocumentCreation";

    private readonly JsonSerializerOptions wireReceiptOptions = new() { PropertyNameCaseInsensitive = true };
    private readonly object gate = new();
    private readonly Dictionary<Guid, List<TaskCompletionSource<Receipt>>> queries = [];
    private readonly string directory;
    private readonly IDataProtector protector;
    private readonly ILogger<PublisherDocumentDeliveryStore> logger;

    /// <summary>Uses the user's persistent application data protection keys and delivery directory.</summary>
    /// <param name="protection">Application data protection provider.</param>
    /// <param name="logger">Reports receipt metadata and storage errors.</param>
    public PublisherDocumentDeliveryStore(IDataProtectionProvider protection, ILogger<PublisherDocumentDeliveryStore> logger)
        : this(protection, logger, LocalGptApplicationDataPaths.ResolveUserPath("OneWire", "PublisherDocumentDeliveries")) { }

    internal PublisherDocumentDeliveryStore(IDataProtectionProvider protection, ILogger<PublisherDocumentDeliveryStore> logger, string directory)
    {
        this.directory = Path.GetFullPath(directory);
        this.logger = logger;
        protector = protection.CreateProtector("LocalGPT.OneWire.PublisherDocumentDeliveries.v1");
    }

    internal void RecordOutgoing(string peerId, OneWireEnvelope request)
    {
        if (request.MessageType != OneWireMessageType.Invoke || request.CapabilityKey != Capability ||
            !string.Equals(request.SourcePeerId, "localgpt", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(peerId, request.TargetPeerId, StringComparison.OrdinalIgnoreCase))
            return;

        if (request.MessageId == Guid.Empty || request.CorrelationId == Guid.Empty ||
            request.Properties is null || !request.Properties.TryGetValue("Parameters", out var parameters) ||
            parameters.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("A document creation requires complete delivery identifiers and parameters.");

        var requestedSession = Guid.Empty;
        if (parameters.TryGetProperty("sessionId", out var session) && session.ValueKind == JsonValueKind.String &&
            session.GetString() is { } value && !string.IsNullOrWhiteSpace(value) &&
            (!Guid.TryParse(value, out requestedSession) || requestedSession == Guid.Empty))
            throw new InvalidDataException("A document creation requires a valid requested editor session.");

        var expected = new Delivery(request.MessageId, request.CorrelationId, peerId, requestedSession, null);
        lock (gate)
        {
            var existing = Read(request.MessageId);
            if (existing is null)
                Write(expected, overwrite: false);
            else if (existing.CorrelationId != expected.CorrelationId || existing.RequestedSessionId != requestedSession ||
                !string.Equals(existing.PeerId, peerId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The original document creation request already has a different owner.");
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
                receipt.ObjectId == Guid.Empty || (receipt.RequestedSessionId != Guid.Empty && receipt.RequestedSessionId != receipt.SessionId))
                return false;

            lock (gate)
            {
                var expected = Read(requestId);
                if (expected is null || !Matches(expected, authenticatedPeerId, receipt.CorrelationId, receipt.RequestedSessionId) ||
                    (expected.Receipt is not null && expected.Receipt != receipt))
                    return false;
                if (expected.Receipt is null)
                    Write(expected with { Receipt = receipt }, overwrite: true);
                if (queries.TryGetValue(requestId, out var waiters))
                    foreach (var waiter in waiters)
                        waiter.TrySetResult(receipt);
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
        try
        {
            lock (gate)
            {
                var expected = Read(requestId);
                if (expected is null || !Matches(expected, peerId, correlationId, requestedSessionId))
                    return null;
                if (expected.Receipt is not null)
                    return expected.Receipt;
                if (!queries.TryGetValue(requestId, out var waiters))
                    queries.Add(requestId, waiters = []);
                query = new(TaskCreationOptions.RunContinuationsAsynchronously);
                waiters.Add(query);
            }

            var request = new OneWireEnvelope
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
            if (!await connections.SendAsync(peerId, request, cancellationToken).ConfigureAwait(false))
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

    private bool Matches(Delivery expected, string peerId, Guid correlationId, Guid sessionId) =>
        expected.CorrelationId == correlationId && expected.RequestedSessionId == sessionId &&
        string.Equals(expected.PeerId, peerId, StringComparison.OrdinalIgnoreCase);

    private Delivery? Read(Guid id)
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

    private void Write(Delivery delivery, bool overwrite)
    {
        Directory.CreateDirectory(directory);
        var destination = Path.Combine(directory, $"{delivery.RequestMessageId:N}.delivery");
        var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        var data = protector.Protect(JsonSerializer.SerializeToUtf8Bytes(delivery));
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

    internal sealed record Receipt(Guid RequestMessageId, Guid CorrelationId, string PeerId, Guid RequestedSessionId,
        Guid SessionId, Guid PublicationId, Guid PageId, Guid ObjectId, string Kind, int Page, string Presentation);

    private sealed record Delivery(Guid RequestMessageId, Guid CorrelationId, string PeerId, Guid RequestedSessionId, Receipt? Receipt);
}
