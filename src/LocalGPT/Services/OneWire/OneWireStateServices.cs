using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Services.OneWire;

/// <summary>
/// Maintains the authoritative directory of one wire peer entries used for discovery, validation, and runtime lookup.
/// </summary>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class OneWirePeerRegistry(ILogger<OneWirePeerRegistry> logger) : IOneWirePeerRegistry
{
    /// <summary>
    /// Stores the in-memory peers collection maintained internally by <see cref="OneWirePeerRegistry"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<string, OneWirePeerAdvertisement> peers = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Retrieves peers in the one wire peer directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    public IReadOnlyList<OneWirePeerAdvertisement> GetPeers() {
    try
    {
        return peers.Values
        .OrderByDescending(peer => peer.IsConnected)
        .ThenByDescending(peer => peer.SeenUtc)
        .Select(Clone)
        .ToList();
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(GetPeers)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(GetPeers)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves peer in the one wire peer directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <returns>The one wire peer advertisement produced by the operation.</returns>
    public OneWirePeerAdvertisement? GetPeer(string peerId) {
    try
    {
        return peers.TryGetValue(peerId, out var peer) ? Clone(peer) : null;
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(GetPeer)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(GetPeer)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs upsert in the one wire peer directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peer">Peer value supplied to the one wire peer operation and used when producing its result.</param>
    public void Upsert(OneWirePeerAdvertisement peer)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(peer);
            ArgumentException.ThrowIfNullOrWhiteSpace(peer.PeerId);
            peer.SeenUtc = DateTimeOffset.UtcNow;
            peers.AddOrUpdate(peer.PeerId, _ => Clone(peer), (_, existing) =>
            {
                var connected = existing.IsConnected || peer.IsConnected;
                var replacement = Clone(peer);
                replacement.IsConnected = connected;
                return replacement;
            });
            logger.LogInformation("1-Wire peer {PeerId} advertised {CapabilityCount} capability entries.", peer.PeerId, peer.Capabilities.Count);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(Upsert)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(Upsert)} failed.");
        throw;
    }
}

    /// <summary>
    /// Sets connected in the one wire peer directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <param name="connected">Value indicating whether connected should apply to this operation.</param>
    public void SetConnected(string peerId, bool connected)
    {
    try
    {
            if (peers.TryGetValue(peerId, out var peer))
            {
                peer.IsConnected = connected;
                peer.SeenUtc = DateTimeOffset.UtcNow;
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(SetConnected)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(SetConnected)} failed.");
        throw;
    }
}

    /// <summary>
    /// Removes expired in the one wire peer directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="maximumAge">Maximum age value supplied to the one wire peer operation and used when producing its result.</param>
    public void RemoveExpired(TimeSpan maximumAge)
    {
    try
    {
            var cutoff = DateTimeOffset.UtcNow - maximumAge;
            foreach (var pair in peers.Where(pair => !pair.Value.IsConnected && pair.Value.SeenUtc < cutoff).ToArray())
                peers.TryRemove(pair.Key, out _);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(RemoveExpired)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(RemoveExpired)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs clone in the one wire peer directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peer">Peer value supplied to the one wire peer operation and used when producing its result.</param>
    /// <returns>The one wire peer advertisement produced by the operation.</returns>
    private OneWirePeerAdvertisement Clone(OneWirePeerAdvertisement peer) {
    try
    {
        return new()
    {
        PeerId = peer.PeerId,
        DisplayName = peer.DisplayName,
        Application = peer.Application,
        ApplicationVersion = peer.ApplicationVersion,
        HostName = peer.HostName,
        Address = peer.Address,
        ServicePort = peer.ServicePort,
        DiscoveryPort = peer.DiscoveryPort,
        WebBaseUrl = peer.WebBaseUrl,
        SeenUtc = peer.SeenUtc,
        IsConnected = peer.IsConnected,
        TransportKind = peer.TransportKind,
        SupportedTransports = peer.SupportedTransports.ToList(),
        Security = new OneWireSecurityDescriptor
        {
            HasRuntimeSecret = peer.Security.HasRuntimeSecret,
            SupportsSigning = peer.Security.SupportsSigning,
            SupportsEncryption = peer.Security.SupportsEncryption,
            SupportsMfaPairing = peer.Security.SupportsMfaPairing,
            KeyId = peer.Security.KeyId,
            Fingerprint = peer.Security.Fingerprint,
            KeyAgreementPublicKey = peer.Security.KeyAgreementPublicKey,
            SigningPublicKey = peer.Security.SigningPublicKey,
            PairingScheme = peer.Security.PairingScheme
        },
        Capabilities = peer.Capabilities.Select(capability => capability).ToList(),
        Skills = peer.Skills.Select(skill => skill).ToList(),
        UiFeatures = peer.UiFeatures.Select(feature => feature).ToList(),
        Hardware = peer.Hardware.Select(hardware => hardware).ToList()
    };
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(Clone)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePeerRegistry)}.{nameof(Clone)} failed.");
        throw;
    }
}
}

/// <summary>
/// Maintains the authoritative directory of one wire connection entries used for discovery, validation, and runtime lookup.
/// </summary>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
/// <param name="storyDeliveries">Records StoryEditor delivery identity before a request leaves this instance.</param>
/// <param name="documentDeliveries">Records document creation identity before dispatch.</param>
public sealed class OneWireConnectionRegistry(ILogger<OneWireConnectionRegistry> logger, PublisherStoryDeliveryStore storyDeliveries,
    PublisherDocumentDeliveryStore documentDeliveries) : IOneWireConnectionRegistry
{

    /// <summary>
    /// Stores the in-memory senders collection maintained internally by <see cref="OneWireConnectionRegistry"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<string, OneWireConnectionRegistration> senders = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// Stores the internal registration gate state used by <see cref="OneWireConnectionRegistry"/> while executing its surrounding workflow.
    /// </summary>
    private readonly object registrationGate = new();

    /// <summary>
    /// Performs register in the one wire connection directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <param name="sender">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    public void Register(string peerId, Func<OneWireEnvelope, CancellationToken, Task> sender) {
    try
    {
        RegisterOwned(peerId, sender);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(Register)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(Register)} failed.");
        throw;
    }
}

    /// <summary>
    /// Registers owned in the one wire connection directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <param name="sender">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The GUID produced by the operation.</returns>
    public Guid RegisterOwned(string peerId, Func<OneWireEnvelope, CancellationToken, Task> sender)
    {
    try
    {
            ArgumentException.ThrowIfNullOrWhiteSpace(peerId);
            ArgumentNullException.ThrowIfNull(sender);
            var registration = new OneWireConnectionRegistration(Guid.NewGuid(), sender);
            lock (registrationGate)
                senders[peerId] = registration;
            logger.LogInformation("Registered live 1-Wire connection {ConnectionId} for {PeerId}.", registration.Id, peerId);
            return registration.Id;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(RegisterOwned)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(RegisterOwned)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs unregister in the one wire connection directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    public void Unregister(string peerId)
    {
    try
    {
            OneWireConnectionRegistration? removed = null;
            lock (registrationGate)
                senders.TryRemove(peerId, out removed);
            if (removed is not null)
                logger.LogInformation("Removed live 1-Wire connection {ConnectionId} for {PeerId}.", removed.Id, peerId);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(Unregister)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(Unregister)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs unregister in the one wire connection directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <param name="registrationId">Identifier of the registration to use for this operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public bool Unregister(string peerId, Guid registrationId)
    {
    try
    {
            OneWireConnectionRegistration? removed = null;
            lock (registrationGate)
            {
                if (!senders.TryGetValue(peerId, out var current) || current.Id != registrationId)
                    return false;
                senders.TryRemove(peerId, out removed);
            }
            if (removed is not null)
                logger.LogInformation("Removed owned live 1-Wire connection {ConnectionId} for {PeerId}.", registrationId, peerId);
            return removed is not null;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(Unregister)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(Unregister)} failed.");
        throw;
    }
}

    /// <summary>
    /// Determines whether connected in the one wire connection directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public bool IsConnected(string peerId) {
    try
    {
        return senders.ContainsKey(peerId);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(IsConnected)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireConnectionRegistry)}.{nameof(IsConnected)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs send in the one wire connection directory so callers observe a consistent, authoritative runtime view.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <param name="envelope">Envelope value supplied to the one wire connection operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public async Task<bool> SendAsync(string peerId, OneWireEnvelope envelope, CancellationToken cancellationToken = default)
    {
        if (!senders.TryGetValue(peerId, out var registration))
            return false;
        cancellationToken.ThrowIfCancellationRequested();
        storyDeliveries.RecordOutgoing(peerId, envelope);
        documentDeliveries.RecordOutgoing(peerId, envelope);
        try
        {
            await registration.Sender(envelope, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        {
            logger.LogWarning(ex, "Could not send a 1-Wire message to {PeerId}; connection {ConnectionId} will be removed if it is still current.", peerId, registration.Id);
            Unregister(peerId, registration.Id);
            return false;
        }
    }
}

/// <summary>
/// Represents an one wire replay guard application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="policyData">One wire replay policy data service dependency used by the one wire replay guard workflow to provide the corresponding application capability.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class OneWireReplayGuard(
    IOneWireReplayPolicyDataService policyData,
    ILogger<OneWireReplayGuard> logger) : IOneWireReplayGuard
{
    /// <summary>
    /// Stores the in-memory accepted collection maintained internally by <see cref="OneWireReplayGuard"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<string, DateTimeOffset> accepted = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// Stores the internal cleanup counter state used by <see cref="OneWireReplayGuard"/> while executing its surrounding workflow.
    /// </summary>
    private int cleanupCounter;

    /// <summary>
    /// Attempts to accept for <see cref="OneWireReplayGuard"/>, keeping the operation consistent with the state and invariants of the surrounding one wire replay guard workflow.
    /// </summary>
    /// <param name="peerId">Identifier of the peer to use for this operation.</param>
    /// <param name="messageId">Identifier of the message to use for this operation.</param>
    /// <param name="createdUtc">Created utc value supplied to the one wire replay guard operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public bool TryAccept(string peerId, Guid messageId, DateTimeOffset createdUtc)
    {
    try
    {
            ArgumentException.ThrowIfNullOrWhiteSpace(peerId);
            if (messageId == Guid.Empty) return false;

            var now = DateTimeOffset.UtcNow;
            var policy = policyData.GetSnapshot();
            if (createdUtc < now - policy.Retention || createdUtc > now + policy.AllowedFutureSkew)
            {
                logger.LogWarning("Rejected 1-Wire message {MessageId} from {PeerId} because its timestamp is outside the accepted replay window.", messageId, peerId);
                return false;
            }

            var key = $"{peerId}\n{messageId:N}";
            if (!accepted.TryAdd(key, now.Add(policy.Retention)))
            {
                logger.LogWarning("Rejected replayed 1-Wire message {MessageId} from {PeerId}.", messageId, peerId);
                return false;
            }

            if (Interlocked.Increment(ref cleanupCounter) % policy.CleanupInterval == 0 || accepted.Count > policy.MaximumTrackedMessages)
            {
                foreach (var stale in accepted.Where(pair => pair.Value <= now).Select(pair => pair.Key).ToArray())
                    accepted.TryRemove(stale, out _);
            }
            return true;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireReplayGuard)}.{nameof(TryAccept)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireReplayGuard)}.{nameof(TryAccept)} failed.");
        throw;
    }
}
}

/// <summary>
/// Represents an one wire work spooler application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
/// <param name="documentDeliveries">Authenticates workbook readback before publishing downloads.</param>
/// <param name="workbookPolicy">Recognizes typed workbook operations and binds their parameters.</param>
public sealed class OneWireWorkSpooler(ILogger<OneWireWorkSpooler> logger, PublisherDocumentDeliveryStore? documentDeliveries = null, AcornWorkbookPolicy? workbookPolicy = null) : IOneWireWorkSpooler
{
    /// <summary>
    /// Stores the in-memory work items collection maintained internally by <see cref="OneWireWorkSpooler"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, OneWireWorkItem> workItems = new();

    /// <inheritdoc/>
    public event Action<Guid>? DocumentAvailable;

    /// <inheritdoc/>
    public event Action<Guid>? PeerFileTransferOffered;

    /// <inheritdoc/>
    public event Action<Guid>? ExternalResultApplied;
    /// <summary>
    /// Stores the internal queue state used by <see cref="OneWireWorkSpooler"/> while executing its surrounding workflow.
    /// </summary>
    private readonly ConcurrentQueue<Guid> queue = new();
    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to signal state owned by <see cref="OneWireWorkSpooler"/>.
    /// </summary>
    private readonly SemaphoreSlim signal = new(0);

    /// <summary>
    /// Performs enqueue for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the one wire work spooler operation and used when producing its result.</param>
    /// <returns>The one wire work item produced by the operation.</returns>
    /// <param name="documentConversationId">Local conversation that owns the returned Office file.</param>
    public OneWireWorkItem Enqueue(OneWireEnvelope envelope, Guid? documentConversationId = null)
    {
    try
    {
            var awaitsPeer = string.Equals(envelope.SourcePeerId, "localgpt", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(envelope.TargetPeerId)
                && !string.Equals(envelope.TargetPeerId, "localgpt", StringComparison.OrdinalIgnoreCase);
            var parameters = envelope.Properties?.GetValueOrDefault("Parameters") ?? default;
            var approvedDocumentKind = envelope.CapabilityKey == PublisherDocumentDeliveryStore.Capability &&
                parameters.ValueKind == JsonValueKind.Object &&
                parameters.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String
                ? kind.GetString()
                : null;
            var item = new OneWireWorkItem
            {
                CorrelationId = envelope.CorrelationId,
                SourcePeerId = envelope.SourcePeerId,
                CapabilityKey = envelope.CapabilityKey,
                RequestType = envelope.MessageType,
                ExecutionMode = envelope.ExecutionMode,
                NotBeforeUtc = envelope.NotBeforeUtc,
                Request = envelope,
                DocumentConversationId = documentConversationId,
                ApprovedDocumentKind = approvedDocumentKind,
                ApprovedWorkbookParametersSha256 = approvedDocumentKind == "spreadsheet" &&
                    workbookPolicy?.TryGetWorkbook(parameters, out _) == true ? workbookPolicy.Hash(parameters) : null,
                Status = awaitsPeer ? OneWireWorkStatus.Running : OneWireWorkStatus.Queued
            };
            if (awaitsPeer && IsTypedWorkbook(item))
            {
                item.Id = envelope.MessageId;
                var stored = workItems.GetOrAdd(item.Id, item);
                if (stored != item)
                {
                    if (!IsTypedWorkbook(stored) || stored.CorrelationId != item.CorrelationId ||
                        stored.DocumentConversationId != item.DocumentConversationId ||
                        !string.Equals(stored.Request.TargetPeerId, envelope.TargetPeerId, StringComparison.OrdinalIgnoreCase) ||
                        stored.ApprovedWorkbookParametersSha256 != item.ApprovedWorkbookParametersSha256)
                        throw new InvalidOperationException("The approved workbook operation already has different parameters or a different destination.");
                    return stored;
                }
            }
            else
                workItems[item.Id] = item;
            if (!awaitsPeer)
            {
                queue.Enqueue(item.Id);
                signal.Release();
            }
            logger.LogInformation("Queued 1-Wire work item {WorkItemId} for {CapabilityKey}.", item.Id, item.CapabilityKey);
            return item;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Enqueue)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Enqueue)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs dequeue for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The one wire work item produced by the operation.</returns>
    public async Task<OneWireWorkItem> DequeueAsync(CancellationToken cancellationToken)
    {
    try
    {
            while (true)
            {
                await signal.WaitAsync(cancellationToken).ConfigureAwait(false);
                if (!queue.TryDequeue(out var id) || !workItems.TryGetValue(id, out var item))
                    continue;
                if (item.NotBeforeUtc is { } notBefore && notBefore > DateTimeOffset.UtcNow)
                {
                    var delay = notBefore - DateTimeOffset.UtcNow;
                    if (delay > TimeSpan.Zero)
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                }
                return item;
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(DequeueAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(DequeueAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves snapshot for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    public IReadOnlyList<OneWireWorkItem> GetSnapshot() {
    try
    {
        return workItems.Values
        .OrderByDescending(item => item.CreatedUtc)
        .Take(250)
        .ToList();
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(GetSnapshot)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(GetSnapshot)} failed.");
        throw;
    }
}

    /// <inheritdoc />
    public IReadOnlyList<OneWireWorkItem> GetPendingDocuments(string peerId)
    {
        try
        {
            return workItems.Values.Where(i => i.DocumentConversationId != null && i.ApprovedDocumentKind != null &&
            i.Request.TargetPeerId == peerId && i.DocumentBytes == null).OrderBy(i => i.CreatedUtc).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OneWireWorkSpooler.GetPendingDocuments failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public OneWireWorkItem? GetDownload(Guid id)
    {
        try
        {
            return Get(id) ?? documentDeliveries?.RestoreDownload(id);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OneWireWorkSpooler.GetDownload failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private readonly ConcurrentDictionary<Guid, Lazy<bool>> restoredChats = new();

    /// <inheritdoc />
    public IReadOnlyList<OneWireWorkItem> GetConversation(Guid conversationId)
    {
        try
        {
            if (documentDeliveries != null)
                _ = restoredChats.GetOrAdd(conversationId, id => new Lazy<bool>(() =>
                {
                    foreach (var file in documentDeliveries.Restore(id)) workItems.TryAdd(file.Id, file);
                    return true;
                })).Value;
            return workItems.Values.Where(item => item.DocumentConversationId == conversationId)
                .OrderByDescending(item => item.CreatedUtc).ThenBy(item => item.Id).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OneWireWorkSpooler.GetConversation failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs get for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <returns>The one wire work item produced by the operation.</returns>
    public OneWireWorkItem? Get(Guid id) {
    try
    {
        return workItems.GetValueOrDefault(id);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Get)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Get)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs mark running for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    public void MarkRunning(Guid id) {
    try
    {
        Mutate(id, item => item.Status = OneWireWorkStatus.Running);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(MarkRunning)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(MarkRunning)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs mark pending approval for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="correlationId">Identifier of the correlation to use for this operation.</param>
    /// <param name="peerId">Authenticated sender of the approval or work result.</param>
    /// <param name="resultJson">Result json value supplied to the one wire work spooler operation and used when producing its result.</param>
    public void MarkPendingApproval(Guid correlationId, string peerId, string resultJson)
    {
    try
    {
            var item = FindByCorrelation(correlationId, peerId);
            if (item is null)
                return;
            Mutate(item.Id, current =>
            {
                current.Status = OneWireWorkStatus.PendingApproval;
                current.ResultJson = resultJson;
            });
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(MarkPendingApproval)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(MarkPendingApproval)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs complete for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="resultJson">Result json value supplied to the one wire work spooler operation and used when producing its result.</param>
    public void Complete(Guid id, string resultJson) {
    try
    {
        Mutate(id, item =>
    {
        item.Status = OneWireWorkStatus.Completed;
        item.ResultJson = resultJson;
        item.Error = string.Empty;
    });
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Complete)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Complete)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs fail for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="error">Error value supplied to the one wire work spooler operation and used when producing its result.</param>
    public void Fail(Guid id, string error) {
    try
    {
        Mutate(id, item =>
    {
        item.Status = OneWireWorkStatus.Failed;
        item.Error = error;
    });
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Fail)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Fail)} failed.");
        throw;
    }
}

    /// <summary>
    /// Applies external result for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="correlationId">Identifier of the correlation to use for this operation.</param>
    /// <param name="peerId">Authenticated sender of the approval or work result.</param>
    /// <param name="resultJson">Result json value supplied to the one wire work spooler operation and used when producing its result.</param>
    /// <param name="error">Error value supplied to the one wire work spooler operation and used when producing its result.</param>
    /// <param name="status">Status value supplied to the one wire work spooler operation and used when producing its result.</param>
    public void ApplyExternalResult(Guid correlationId, string peerId, string resultJson, string error, OneWireWorkStatus? status = null)
    {
    try
    {
            var item = FindByCorrelation(correlationId, peerId);
            if (item is null || item.CapabilityKey is "publisher.screen.capture" or "publisher.screen.record" &&
                item.Status is OneWireWorkStatus.Completed or OneWireWorkStatus.Cancelled or OneWireWorkStatus.Declined ||
                item.CapabilityKey == PublisherDocumentDeliveryStore.Capability &&
                (item.DocumentBytes != null || item.DocumentTransferId != null ||
                 item.Status is OneWireWorkStatus.Declined or OneWireWorkStatus.Cancelled))
                return;
            if (status is OneWireWorkStatus.Declined)
            {
                Mutate(item.Id, current =>
                {
                    current.Status = OneWireWorkStatus.Declined;
                    current.ResultJson = resultJson;
                    current.Error = error;
                });
                ExternalResultApplied?.Invoke(item.Id);
                return;
            }
            if (status is OneWireWorkStatus.Cancelled)
            {
                Mutate(item.Id, current =>
                {
                    current.Status = OneWireWorkStatus.Cancelled;
                    current.ResultJson = resultJson;
                    current.Error = error;
                });
                ExternalResultApplied?.Invoke(item.Id);
                return;
            }
            if (!string.IsNullOrWhiteSpace(error) || status is OneWireWorkStatus.Failed)
            {
                Fail(item.Id, error);
                ExternalResultApplied?.Invoke(item.Id);
                return;
            }

            if (item.CapabilityKey == "publisher.document.create")
                resultJson = ReadDocumentResult(item, resultJson);
            else if (item.CapabilityKey.StartsWith("publisher.", StringComparison.OrdinalIgnoreCase))
                resultJson = ReadPeerFileResult(item, resultJson);
            if (item.CapabilityKey is "publisher.screen.capture" or "publisher.screen.record" &&
                item.DocumentBytes == null && item.DocumentTransferId == null)
            {
                Fail(item.Id, "PublisherStudio did not return verifiable screen evidence. Select a source and approve a fresh capture.");
                ExternalResultApplied?.Invoke(item.Id);
                return;
            }
            if (item.ApprovedDocumentKind != null && item.DocumentBytes is null)
            {
                if (item.DocumentTransferId is null)
                {
                    Fail(item.Id, IsTypedWorkbook(item) ? "PublisherStudio did not return a verified workbook file." :
                        "The publication may have changed, but a verified document is missing. Request the original receipt.");
                    ExternalResultApplied?.Invoke(item.Id);
                    return;
                }
                Mutate(item.Id, current =>
                {
                    current.Status = OneWireWorkStatus.Running;
                    current.ResultJson = resultJson;
                });
            }
            else
                Complete(item.Id, resultJson);
            if (item.DocumentBytes is not null) documentDeliveries?.Remember(item);
            if (item.DocumentBytes is not null && item.DocumentConversationId is Guid conversationId)
                DocumentAvailable?.Invoke(conversationId);
            if (item.DocumentBytes is null && item.DocumentTransferId is not null)
                PeerFileTransferOffered?.Invoke(item.Id);
            ExternalResultApplied?.Invoke(item.Id);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(ApplyExternalResult)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(ApplyExternalResult)} failed.");
        throw;
    }
}

    /// <summary>
    /// Checks that a returned PublisherStudio document really is the approved format before it is offered for download.
    /// </summary>
    /// <param name="kind">Approved document kind.</param>
    /// <param name="bytes">Returned file bytes.</param>
    private void ValidateReturnedDocument(string kind, byte[] bytes)
    {
        try
        {
        switch (kind)
        {
            case "pdf":
                if (!bytes.AsSpan().StartsWith("%PDF-"u8) || bytes.AsSpan().LastIndexOf("%%EOF"u8) < 5)
                    throw new InvalidDataException("The returned file is not a complete PDF.");
                return;
            case "rtf":
                if (!bytes.AsSpan().StartsWith(@"{\rtf"u8))
                    throw new InvalidDataException("The returned file does not contain an RTF header.");
                return;
            case "doc":
            case "xls":
                // Word and Excel 97-2003 files are OLE compound documents.
                if (!bytes.AsSpan().StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }))
                    throw new InvalidDataException("The returned file does not contain a Word or Excel 97-2003 header.");
                return;
            case "mht":
                var archiveText = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
                if (!archiveText.Contains("multipart/related", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The returned file does not contain an MHT web archive.");
                return;
            case "html":
            case "txt":
            case "csv":
                // Strict UTF-8 decoding rejects binary data; HTML must also contain an html element.
                var text = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
                if (kind == "html" && !text.Contains("<html", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The returned file does not contain an HTML document.");
                return;
        }

        using var stream = new MemoryStream(bytes, writable: false);
        using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Read);
        string? ReadMimetype()
        {
            using var reader = new StreamReader(archive.GetEntry("mimetype")?.Open() ?? Stream.Null);
            return reader.ReadToEnd().Trim();
        }
        var valid = kind switch
        {
            "spreadsheet" => archive.GetEntry("[Content_Types].xml") is not null && archive.GetEntry("xl/workbook.xml") is not null,
            "text" => archive.GetEntry("[Content_Types].xml") is not null && archive.GetEntry("word/document.xml") is not null,
            "odt" => ReadMimetype() == "application/vnd.oasis.opendocument.text" && archive.GetEntry("content.xml") is not null,
            "epub" => ReadMimetype() == "application/epub+zip" && archive.GetEntry("META-INF/container.xml") is not null,
            _ => false
        };
        if (!valid)
            throw new InvalidDataException($"The returned file does not contain the expected {kind} document parts.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OneWireWorkSpooler.ValidateReturnedDocument failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    OneWireWorkItem IOneWireWorkSpooler.RestoreWorkbook(OneWireWorkItem work)
    {
        try
        {
            return workItems.GetOrAdd(work.Id, work);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OneWireWorkSpooler.RestoreWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsTypedWorkbook(OneWireWorkItem item)
    {
        try
        {
            return item.ApprovedWorkbookParametersSha256 is not null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OneWireWorkSpooler.IsTypedWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void VerifyTypedWorkbook(OneWireWorkItem item, byte[] bytes)
    {
        try
        {
            if (IsTypedWorkbook(item) && documentDeliveries?.VerifyWorkbookFile(item.Request.MessageId, bytes) != true)
                throw new InvalidDataException("The workbook file does not match the authenticated readback for the approved workbook.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OneWireWorkSpooler.VerifyTypedWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Extracts a completed PublisherStudio document before storing model-visible metadata.</summary>
    /// <param name="item">The correlated outgoing work item.</param>
    /// <param name="resultJson">The paired peer's result.</param>
    /// <returns>The result without file bytes, including the local download path when available.</returns>
    private string ReadDocumentResult(OneWireWorkItem item, string resultJson)
    {
        try
        {
            if (JsonNode.Parse(resultJson) is not JsonObject result)
                return resultJson;
            // Reject a misrouted offer before accepting inline data or asking the peer for chunks.
            var parameters = item.Request.Properties?.GetValueOrDefault("Parameters") ?? default;
            if (parameters.ValueKind == JsonValueKind.Object && parameters.TryGetProperty("targetPageId", out var target))
            {
                var response = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(resultJson)!;
                var fields = new Dictionary<string, JsonElement>(response, StringComparer.OrdinalIgnoreCase);
                if (target.ValueKind != JsonValueKind.String || !target.TryGetGuid(out var page) || page == Guid.Empty ||
                    !parameters.TryGetProperty("publicationId", out var doc) || doc.ValueKind != JsonValueKind.String ||
                    !doc.TryGetGuid(out var publication) || publication == Guid.Empty ||
                    !fields.TryGetValue("pageId", out var resultPage) || resultPage.ValueKind != JsonValueKind.String ||
                    !resultPage.TryGetGuid(out var placed) || placed != page ||
                    !fields.TryGetValue("publicationId", out var resultDoc) || resultDoc.ValueKind != JsonValueKind.String ||
                    !resultDoc.TryGetGuid(out var actual) || actual != publication ||
                    !fields.TryGetValue("objectId", out var resultObject) || resultObject.ValueKind != JsonValueKind.String ||
                    !resultObject.TryGetGuid(out var inserted) || inserted == Guid.Empty)
                    throw new InvalidDataException("PublisherStudio did not confirm the requested publication, page and object.");
            }
            var keys = result.Select(property => property.Key).ToArray();
            var bytesKey = keys.FirstOrDefault(key => string.Equals(key, "documentBytes", StringComparison.OrdinalIgnoreCase));
            var hasTransfer = keys.Any(key => string.Equals(key, "transfer", StringComparison.OrdinalIgnoreCase));
            if (bytesKey is null && !hasTransfer)
                return resultJson;
            var kindKey = keys.FirstOrDefault(key => string.Equals(key, "kind", StringComparison.OrdinalIgnoreCase));
            var kind = kindKey is null ? null : result[kindKey]?.GetValue<string>();
            if (item.ApprovedDocumentKind is null ||
                !string.Equals(kind, item.ApprovedDocumentKind, StringComparison.Ordinal))
                throw new InvalidDataException("The returned document format differs from the approved request.");
            if (hasTransfer && bytesKey is null)
                return ReadPeerFileResult(item, resultJson);
            var encoded = bytesKey is null ? null : result[bytesKey]?.GetValue<string>();
            if (bytesKey is not null)
                result.Remove(bytesKey);
            if (kind is "spreadsheet" or "text" or "pdf" or "rtf" or "odt" or "html" or "txt" or "epub" or "doc" or "mht" or "xls" or "csv" && !string.IsNullOrEmpty(encoded))
            {
                var bytes = Convert.FromBase64String(encoded);
                ValidateReturnedDocument(kind, bytes);
                VerifyTypedWorkbook(item, bytes);
                item.DocumentKind = kind;
                item.DocumentBytes = bytes;
                result["downloadUrl"] = $"/api/onewire/work/{item.Id:D}/document";
            }
            return result.ToJsonString();
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidOperationException or FormatException or InvalidDataException)
        {
            logger.LogWarning("Rejected invalid PublisherStudio document result for work {WorkItemId} ({ErrorType}).", item.Id, exception.GetType().Name);
            return new JsonObject { ["downloadError"] = "PublisherStudio returned invalid document data." }.ToJsonString();
        }
    }

    /// <summary>
    /// Extracts a file returned by any other PublisherStudio capability (media conversion, publication or website export).
    /// The peer names the kind, MIME type and file name; LocalGPT only offers the file after its content matches that MIME type.
    /// </summary>
    /// <param name="item">The correlated outgoing work item.</param>
    /// <param name="resultJson">The paired peer's result.</param>
    /// <returns>The result without file bytes, including the local download path when the file was verified.</returns>
    private string ReadPeerFileResult(OneWireWorkItem item, string resultJson)
    {
        try
        {
            if (JsonNode.Parse(resultJson) is not JsonObject result)
                return resultJson;
            string? Take(string name)
            {
                var key = result.Select(property => property.Key).FirstOrDefault(candidate => string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase));
                if (key is null) return null;
                var value = result[key] is JsonValue node && node.TryGetValue<string>(out var text) ? text : null;
                if (name == "documentBytes") result.Remove(key);
                return value;
            }
            var encoded = Take("documentBytes");
            // Screen evidence predates document transfers. Keep its original result contract for older readers.
            string? captureExtension = null;
            if (item.CapabilityKey is "publisher.screen.capture" or "publisher.screen.record" &&
                Take("dataUrl") is { } data && encoded is null)
            {
                var type = Take("mimeType")?.Split(';')[0].Trim().ToLowerInvariant();
                captureExtension = (item.CapabilityKey, type) switch
                {
                    ("publisher.screen.capture", "image/png") => "png",
                    ("publisher.screen.capture", "image/jpeg") => "jpg",
                    ("publisher.screen.record", "video/webm") => "webm",
                    ("publisher.screen.record", "video/mp4") => "mp4",
                    _ => throw new InvalidDataException("Unexpected screen capture type.")
                };
                var marker = data.IndexOf(";base64,", StringComparison.OrdinalIgnoreCase);
                if (marker < 1 || !data.StartsWith("data:" + type + ";", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("The selected source did not return matching encoded media.");
                encoded = data[(marker + 8)..];
                if (encoded.Length == 0) throw new InvalidDataException("The screen capture is empty.");
            }
            var transferKey = result.Select(property => property.Key).FirstOrDefault(key => string.Equals(key, "transfer", StringComparison.OrdinalIgnoreCase));
            var transfer = transferKey is null ? null : result[transferKey] as JsonObject;
            if (string.IsNullOrEmpty(encoded) && transfer is null)
                return resultJson;
            var kind = captureExtension ?? (Take("kind") ?? string.Empty).Trim().ToLowerInvariant();
            var mimeType = (Take("mimeType") ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant();
            var fileName = Path.GetFileName(Take("fileName") ?? string.Empty);
            foreach (var invalid in Path.GetInvalidFileNameChars())
                fileName = fileName.Replace(invalid, '-');
            if (kind.Length == 0 || kind.Any(character => !char.IsAsciiLetterOrDigit(character)) || mimeType.Length == 0)
                throw new InvalidDataException("The returned file has no valid kind or MIME type.");
            if (fileName.Length == 0 || !string.Equals(Path.GetExtension(fileName).TrimStart('.'), kind, StringComparison.OrdinalIgnoreCase))
                fileName = $"PublisherStudio.{kind}";

            if (string.IsNullOrEmpty(encoded))
            {
                // Large files arrive in chunks: record the announcement; the transfer service reads and verifies the chunks.
                string? Field(string name) => transfer!.FirstOrDefault(property => string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase)).Value is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
                var lengthNode = transfer!.FirstOrDefault(property => string.Equals(property.Key, "length", StringComparison.OrdinalIgnoreCase)).Value;
                var transferId = Field("transferId");
                var sha256 = Field("sha256");
                if (!Guid.TryParse(transferId, out _) || lengthNode is not JsonValue lengthValue || !lengthValue.TryGetValue<long>(out var length) || length <= 0 ||
                    sha256 is not { Length: 64 } || !sha256.All(char.IsAsciiHexDigit))
                    throw new InvalidDataException("The announced file transfer is incomplete.");
                item.DocumentKind = kind;
                item.DocumentMimeType = mimeType;
                item.DocumentFileName = fileName;
                item.DocumentTransferId = transferId;
                item.DocumentTransferLength = length;
                item.DocumentTransferSha256 = sha256;
                result["downloadPending"] = true;
                logger.LogInformation("PublisherStudio announced a {Kind} file of {Bytes} bytes for work {WorkItemId}; reading it in chunks.", kind, length, item.Id);
                return result.ToJsonString();
            }

            var bytes = Convert.FromBase64String(encoded);
            ValidateReturnedPeerFile(mimeType, bytes);
            item.DocumentKind = kind;
            item.DocumentMimeType = mimeType;
            item.DocumentFileName = fileName;
            item.DocumentBytes = bytes;
            result["downloadUrl"] = $"/api/onewire/work/{item.Id:D}/document";
            logger.LogInformation("Verified a {Kind} file ({MimeType}, {Bytes} bytes) returned by {CapabilityKey} for work {WorkItemId}.", kind, mimeType, bytes.Length, item.CapabilityKey, item.Id);
            return result.ToJsonString();
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidOperationException or FormatException or InvalidDataException)
        {
            logger.LogWarning("Rejected invalid PublisherStudio file result for work {WorkItemId} ({ErrorType}).", item.Id, exception.GetType().Name);
            return new JsonObject { ["downloadError"] = "PublisherStudio returned a file that does not match its declared format." }.ToJsonString();
        }
    }

    /// <inheritdoc/>
    public void AttachPeerFile(Guid id, byte[] bytes)
    {
        try
        {
            var item = Get(id) ?? throw new KeyNotFoundException("The work item that announced the file no longer exists.");
            if (item.DocumentMimeType is not { Length: > 0 } mimeType || item.DocumentTransferSha256 is not { } expected)
                throw new InvalidOperationException("The work item has no pending PublisherStudio file transfer.");
            if (bytes.LongLength != item.DocumentTransferLength ||
                !string.Equals(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The assembled file does not match the length and SHA-256 that PublisherStudio announced.");
            if (item.CapabilityKey == "publisher.document.create" && item.DocumentKind is { } documentKind)
                ValidateReturnedDocument(documentKind, bytes);
            else
                ValidateReturnedPeerFile(mimeType, bytes);
            VerifyTypedWorkbook(item, bytes);
            Mutate(id, current =>
            {
                if (current.ApprovedDocumentKind != null)
                {
                    current.Status = OneWireWorkStatus.Completed;
                    current.Error = "";
                }
                current.DocumentBytes = bytes;
                current.DocumentTransferId = null;
                if (JsonNode.Parse(current.ResultJson) is JsonObject result)
                {
                    result.Remove("downloadPending");
                    result["downloadUrl"] = $"/api/onewire/work/{current.Id:D}/document";
                    current.ResultJson = result.ToJsonString();
                }
            });
            documentDeliveries?.Remember(item);
            logger.LogInformation("Verified the chunked {Kind} file ({Bytes} bytes) for work {WorkItemId}.", item.DocumentKind, bytes.Length, id);
            if (item.DocumentConversationId is Guid conversationId)
                DocumentAvailable?.Invoke(conversationId);
            if (IsTypedWorkbook(item))
                ExternalResultApplied?.Invoke(id);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Rejected the assembled PublisherStudio file for work {WorkItemId}.", id);
            throw;
        }
    }

    /// <inheritdoc/>
    public void FailPeerFile(Guid id, string reason)
    {
        try
        {
            Mutate(id, current =>
            {
                current.DocumentTransferId = null;
                if (current.ApprovedDocumentKind != null)
                {
                    current.Status = OneWireWorkStatus.Failed;
                    current.Error = IsTypedWorkbook(current) ? "The verified workbook transfer failed." : "Document transfer failed. Check the original receipt.";
                }
                var result = JsonNode.Parse(string.IsNullOrWhiteSpace(current.ResultJson) ? "{}" : current.ResultJson) as JsonObject ?? new JsonObject();
                result.Remove("downloadPending");
                result["downloadError"] = reason;
                current.ResultJson = result.ToJsonString();
            });
            logger.LogWarning("The chunked PublisherStudio file for work {WorkItemId} could not be read: {Reason}", id, reason);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not record the failed PublisherStudio file transfer for work {WorkItemId}.", id);
            throw;
        }
    }

    /// <inheritdoc/>
    public void CompactResult(Guid id)
    {
        try
        {
            Mutate(id, current => current.ResultJson = new JsonObject { ["chunk"] = "consumed" }.ToJsonString());
            logger.LogTrace("Compacted consumed chunk result {WorkItemId}.", id);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not compact chunk result {WorkItemId}.", id);
            throw;
        }
    }

    /// <summary>Checks that a returned media or export file really has the content of its declared MIME type.</summary>
    /// <param name="mimeType">Declared lower-case MIME type without parameters.</param>
    /// <param name="bytes">Returned file bytes.</param>
    private void ValidateReturnedPeerFile(string mimeType, byte[] bytes)
    {
        try
        {
            bool At(int offset, ReadOnlySpan<byte> signature) => bytes.Length >= offset + signature.Length && bytes.AsSpan(offset, signature.Length).SequenceEqual(signature);
            string Utf8() => new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
            bool IsJsonObject()
            {
                using var document = JsonDocument.Parse(bytes);
                return document.RootElement.ValueKind == JsonValueKind.Object;
            }
            var family = mimeType.Split('/')[0];
            var valid = mimeType switch
            {
                "image/png" => At(0, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]),
                "image/jpeg" => At(0, [0xFF, 0xD8, 0xFF]),
                "image/gif" => At(0, "GIF8"u8),
                "image/webp" => At(0, "RIFF"u8) && At(8, "WEBP"u8),
                "image/avif" => At(4, "ftyp"u8) && (At(8, "avif"u8) || At(8, "avis"u8)),
                "image/bmp" => At(0, "BM"u8),
                "image/tiff" => At(0, [0x49, 0x49, 0x2A, 0x00]) || At(0, [0x4D, 0x4D, 0x00, 0x2A]),
                "image/svg+xml" => Utf8().Contains("<svg", StringComparison.OrdinalIgnoreCase),
                "text/html" => Utf8().Contains("<html", StringComparison.OrdinalIgnoreCase),
                "application/json" => IsJsonObject(),
                "application/pdf" => At(0, "%PDF-"u8),
                "application/zip" or "application/x-zip-compressed" => At(0, [0x50, 0x4B, 0x03, 0x04]) || At(0, [0x50, 0x4B, 0x05, 0x06]),
                "video/webm" or "audio/webm" or "video/x-matroska" or "audio/x-matroska" => At(0, [0x1A, 0x45, 0xDF, 0xA3]),
                "video/ogg" or "audio/ogg" or "application/ogg" => At(0, "OggS"u8),
                "audio/mpeg" => At(0, "ID3"u8) || (bytes.Length > 1 && bytes[0] == 0xFF && (bytes[1] & 0xE0) == 0xE0),
                "audio/aac" => At(0, "ID3"u8) || (bytes.Length > 1 && bytes[0] == 0xFF && (bytes[1] & 0xF6) == 0xF0),
                "audio/wav" or "audio/x-wav" or "audio/wave" => At(0, "RIFF"u8) && At(8, "WAVE"u8),
                "video/x-msvideo" => At(0, "RIFF"u8) && At(8, "AVI "u8),
                "audio/flac" or "audio/x-flac" => At(0, "fLaC"u8),
                "video/mp2t" => bytes.Length > 0 && bytes[0] == 0x47,
                _ when family is "video" or "audio" && At(4, "ftyp"u8) => true,
                _ => throw new InvalidDataException($"LocalGPT cannot verify returned {mimeType} files.")
            };
            if (!valid)
                throw new InvalidDataException($"The returned file does not contain {mimeType} data.");
        }
        catch (Exception exception)
        {
            logger.LogDebug(exception, "A returned PublisherStudio file failed {MimeType} verification.", mimeType);
            throw;
        }
    }

    /// <summary>
    /// Finds by correlation for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="correlationId">Identifier of the correlation to use for this operation.</param>
    /// <param name="peerId">Authenticated sender of the approval or work result.</param>
    /// <returns>The one wire work item produced by the operation.</returns>
    private OneWireWorkItem? FindByCorrelation(Guid correlationId, string peerId) {
    try
    {
        return workItems.Values
        .OrderByDescending(candidate => candidate.CreatedUtc)
        .FirstOrDefault(candidate => candidate.CorrelationId == correlationId && string.Equals(candidate.Request.TargetPeerId, peerId, StringComparison.OrdinalIgnoreCase));
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(FindByCorrelation)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(FindByCorrelation)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs mutate for <see cref="OneWireWorkSpooler"/>, keeping the operation consistent with the state and invariants of the surrounding one wire work spooler workflow.
    /// </summary>
    /// <param name="id">Identifier of the resource to use for this operation.</param>
    /// <param name="mutation">Mutation value supplied to the one wire work spooler operation and used when producing its result.</param>
    private void Mutate(Guid id, Action<OneWireWorkItem> mutation)
    {
    try
    {
            if (!workItems.TryGetValue(id, out var item))
                return;
            mutation(item);
            item.UpdatedUtc = DateTimeOffset.UtcNow;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Mutate)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWireWorkSpooler)}.{nameof(Mutate)} failed.");
        throw;
    }
}
}
/// <summary>
/// Owns persistence and retrieval of one wire pending council state, keeping storage-specific behavior behind a focused application abstraction.
/// </summary>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class OneWirePendingCouncilStore(
    ILogger<OneWirePendingCouncilStore> logger) : IOneWirePendingCouncilStore
{
    /// <summary>
    /// Stores the in-memory pending collection maintained internally by <see cref="OneWirePendingCouncilStore"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, OneWirePendingCouncilRequest> pending = new();

    /// <summary>
    /// Performs upsert in the one wire pending council persistence workflow while keeping storage-specific behavior contained within <see cref="OneWirePendingCouncilStore"/>.
    /// </summary>
    /// <param name="envelope">Envelope value supplied to the one wire pending council operation and used when producing its result.</param>
    /// <param name="approvalRequestId">Identifier of the approval request to use for this operation.</param>
    public void Upsert(OneWireEnvelope envelope, Guid? approvalRequestId)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(envelope);
            pending.AddOrUpdate(
                envelope.CorrelationId,
                _ => new OneWirePendingCouncilRequest
                {
                    Envelope = envelope,
                    ApprovalRequestId = approvalRequestId,
                    QueuedUtc = DateTimeOffset.UtcNow
                },
                (_, existing) =>
                {
                    existing.Envelope = envelope;
                    existing.ApprovalRequestId = approvalRequestId ?? existing.ApprovalRequestId;
                    return existing;
                });
            logger.LogTrace("Upserted pending 1-Wire council request {CorrelationId}.", envelope.CorrelationId);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePendingCouncilStore)}.{nameof(Upsert)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePendingCouncilStore)}.{nameof(Upsert)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves snapshot in the one wire pending council persistence workflow while keeping storage-specific behavior contained within <see cref="OneWirePendingCouncilStore"/>.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    public IReadOnlyList<OneWirePendingCouncilRequest> GetSnapshot()
    {
    try
    {
            var snapshot = pending.Values
                .OrderBy(item => item.QueuedUtc)
                .ToList();
            logger.LogTrace("Captured {PendingCount} pending 1-Wire council request(s).", snapshot.Count);
            return snapshot;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePendingCouncilStore)}.{nameof(GetSnapshot)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePendingCouncilStore)}.{nameof(GetSnapshot)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs remove in the one wire pending council persistence workflow while keeping storage-specific behavior contained within <see cref="OneWirePendingCouncilStore"/>.
    /// </summary>
    /// <param name="correlationId">Identifier of the correlation to use for this operation.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    public bool Remove(Guid correlationId, out OneWirePendingCouncilRequest? request)
    {
    try
    {
            var removed = pending.TryRemove(correlationId, out request);
            logger.LogTrace("Removed pending 1-Wire council request {CorrelationId}: {Removed}.", correlationId, removed);
            return removed;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePendingCouncilStore)}.{nameof(Remove)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePendingCouncilStore)}.{nameof(Remove)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs mark checked in the one wire pending council persistence workflow while keeping storage-specific behavior contained within <see cref="OneWirePendingCouncilStore"/>.
    /// </summary>
    /// <param name="correlationId">Identifier of the correlation to use for this operation.</param>
    public void MarkChecked(Guid correlationId)
    {
    try
    {
            if (pending.TryGetValue(correlationId, out var request))
            {
                request.LastCheckedUtc = DateTimeOffset.UtcNow;
                logger.LogTrace("Marked pending 1-Wire council request {CorrelationId} as checked.", correlationId);
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OneWirePendingCouncilStore)}.{nameof(MarkChecked)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OneWirePendingCouncilStore)}.{nameof(MarkChecked)} failed.");
        throw;
    }
}
}

