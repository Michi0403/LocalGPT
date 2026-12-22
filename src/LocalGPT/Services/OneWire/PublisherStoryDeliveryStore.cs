using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.DataProtection;

namespace LocalGPT.Services.OneWire;

/// <summary>Persists the expected owner of a StoryEditor effect before dispatch and joins its authenticated result.</summary>
public sealed class PublisherStoryDeliveryStore
{
    internal const string Capability = "publisher.text.insert.propose";
    internal const string ReceiptProperty = "StoryProposal";

    private readonly object gate = new();
    private readonly Dictionary<Guid, TaskCompletionSource<Receipt>> statusQueries = [];
    private readonly string directory;
    private readonly IDataProtector protector;
    private readonly ILogger<PublisherStoryDeliveryStore> logger;

    /// <summary>Uses the current user's application data and persistent protection keys.</summary>
    /// <param name="protection">Application data protection provider.</param>
    /// <param name="logger">Records storage and receipt diagnostics.</param>
    public PublisherStoryDeliveryStore(IDataProtectionProvider protection, ILogger<PublisherStoryDeliveryStore> logger)
        : this(protection, logger, LocalGptApplicationDataPaths.ResolveUserPath("OneWire", "PublisherStoryDeliveries"))
    {
    }

    internal PublisherStoryDeliveryStore(IDataProtectionProvider protection, ILogger<PublisherStoryDeliveryStore> logger, string directory)
    {
        this.directory = Path.GetFullPath(directory);
        this.logger = logger;
        protector = protection.CreateProtector("LocalGPT.OneWire.PublisherStoryDeliveries.v1");
    }

    internal void RecordOutgoing(string peerId, OneWireEnvelope request)
    {
        if (request.MessageType != OneWireMessageType.Invoke || request.CapabilityKey != Capability
            || !string.Equals(request.SourcePeerId, "localgpt", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(peerId, request.TargetPeerId, StringComparison.OrdinalIgnoreCase)
            || request.Properties is null || !request.Properties.TryGetValue("Parameters", out var parameters)
            || parameters.ValueKind != JsonValueKind.Object || !parameters.TryGetProperty("target", out var value)
            || value.ValueKind != JsonValueKind.String || value.GetString() is not { } target
            || !target.StartsWith("StoryEditor:", StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            var segments = target.Split(':', 3);
            if (segments.Length != 3 || !Guid.TryParseExact(segments[1], "D", out var storyId) || storyId == Guid.Empty
                || string.IsNullOrWhiteSpace(segments[2]) || request.MessageId == Guid.Empty || request.CorrelationId == Guid.Empty)
                throw new InvalidDataException("A StoryEditor request requires complete delivery identifiers.");

            lock (gate)
            {
                var expected = new Delivery(request.MessageId, request.CorrelationId, peerId, target, storyId, null);
                var existing = Read(request.MessageId);
                if (existing is null)
                    Write(expected, overwrite: false);
                else if (existing with { Receipt = null } != expected)
                    throw new InvalidOperationException("The original wire request already has a different delivery owner.");
            }
        }
        catch (Exception exception)
        {
            logger.LogError("Could not record the expected StoryEditor delivery {RequestMessageId}: {ErrorType}.",
                request.MessageId, exception.GetType().Name);
            throw;
        }
    }

    internal bool TryRecordResult(string authenticatedPeerId, OneWireEnvelope response, JsonElement payload)
    {
        if (!string.Equals(authenticatedPeerId, response.SourcePeerId, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(response.TargetPeerId, "localgpt", StringComparison.OrdinalIgnoreCase)
            || response.MessageType != OneWireMessageType.WorkResult || response.CapabilityKey != Capability
            || response.ReplyToMessageId is not { } requestId || requestId == Guid.Empty)
            return false;

        try
        {
            var receipt = payload.Deserialize<Receipt>();
            if (receipt is null || receipt.RequestMessageId != requestId || receipt.CorrelationId != response.CorrelationId
                || !string.Equals(receipt.PeerId, "localgpt", StringComparison.OrdinalIgnoreCase)
                || receipt.UpdatedUtc == default || !Enum.IsDefined(receipt.Status))
                return false;

            lock (gate)
            {
                var expected = Read(requestId);
                if (expected is null || expected.CorrelationId != receipt.CorrelationId || expected.StoryId != receipt.StoryId
                    || !string.Equals(expected.PeerId, authenticatedPeerId, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(expected.Target, receipt.Target, StringComparison.Ordinal))
                    return false;

                var previous = expected.Receipt;
                if (previous != receipt)
                {
                    if (previous is not null && (previous.IsTerminal
                        || receipt.Status < previous.Status || receipt.UpdatedUtc < previous.UpdatedUtc))
                        return false;
                    Write(expected with { Receipt = receipt }, overwrite: true);
                }
                if (statusQueries.TryGetValue(requestId, out var query))
                    query.TrySetResult(receipt);
                return true;
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not join the StoryEditor receipt {RequestMessageId}: {ErrorType}.",
                requestId, exception.GetType().Name);
            return false;
        }
    }

    internal Receipt? Get(string peerId, Guid requestId, Guid correlationId, string target)
    {
        try
        {
            lock (gate)
            {
                var expected = Read(requestId);
                return expected is not null && expected.CorrelationId == correlationId
                    && string.Equals(expected.PeerId, peerId, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(expected.Target, target, StringComparison.Ordinal)
                    ? expected.Receipt : null;
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning("Could not read the StoryEditor outcome {RequestMessageId}: {ErrorType}.",
                requestId, exception.GetType().Name);
            return null;
        }
    }

    internal async Task<Receipt?> RefreshAsync(IOneWireConnectionRegistry connections, string peerId, Guid requestId,
        Guid correlationId, string target, CancellationToken cancellationToken)
    {
        TaskCompletionSource<Receipt>? query = null;
        Receipt? previous = null;
        try
        {
            lock (gate)
            {
                var expected = Read(requestId);
                if (expected is null || expected.CorrelationId != correlationId
                    || !string.Equals(expected.PeerId, peerId, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(expected.Target, target, StringComparison.Ordinal))
                    return null;

                previous = expected.Receipt;
                if (previous is not null && previous.IsTerminal)
                    return previous;

                if (!statusQueries.TryGetValue(requestId, out query))
                {
                    query = new TaskCompletionSource<Receipt>(TaskCreationOptions.RunContinuationsAsynchronously);
                    statusQueries.Add(requestId, query);
                }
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
                    ["Target"] = JsonSerializer.SerializeToElement(target)
                }
            };
            if (!connections.IsConnected(peerId)
                || !await connections.SendAsync(peerId, request, cancellationToken).ConfigureAwait(false))
                return previous;

            return await query.Task.WaitAsync(TimeSpan.FromSeconds(2), cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (TimeoutException) { return Get(peerId, requestId, correlationId, target) ?? previous; }
        catch (Exception exception)
        {
            logger.LogWarning("Could not refresh the StoryEditor receipt {RequestMessageId}: {ErrorType}.",
                requestId, exception.GetType().Name);
            return previous;
        }
        finally
        {
            lock (gate)
            {
                if (query is not null && statusQueries.TryGetValue(requestId, out var active) && active == query)
                    statusQueries.Remove(requestId);
            }
        }
    }

    private Delivery? Read(Guid requestId)
    {
        try
        {
            try
            {
                var path = Path.Combine(directory, $"{requestId:N}.delivery");
                var data = File.ReadAllBytes(path);
                var delivery = JsonSerializer.Deserialize<Delivery>(protector.Unprotect(data));
                return delivery?.RequestMessageId == requestId
                    ? delivery : throw new InvalidDataException("The delivery record has an unexpected request identity.");
            }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherStoryDeliveryStore.Read failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void Write(Delivery delivery, bool overwrite)
    {
        try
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
                    logger.LogWarning("Could not remove a temporary StoryEditor delivery file: {ErrorType}.", exception.GetType().Name);
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherStoryDeliveryStore.Write failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    [JsonConverter(typeof(JsonStringEnumConverter<ReviewStatus>))]
    internal enum ReviewStatus { Pending, Applying, Applied, Corrected, Declined }

    internal sealed record Receipt(Guid RequestMessageId, Guid CorrelationId, string PeerId, string Target,
        Guid StoryId, ReviewStatus Status, DateTimeOffset UpdatedUtc)
    {
        [JsonIgnore]
        public bool IsTerminal => Status is ReviewStatus.Applied or ReviewStatus.Corrected or ReviewStatus.Declined;
    }

    private sealed record Delivery(Guid RequestMessageId, Guid CorrelationId, string PeerId, string Target,
        Guid StoryId, Receipt? Receipt);
}
