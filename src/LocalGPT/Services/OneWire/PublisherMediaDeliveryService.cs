using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services.OneWire;

/// <summary>Relays verified generation results to the peer that requested the Council session.</summary>
public sealed class PublisherMediaDeliveryService
{
    internal const string CapabilityKey = "localgpt.media.delivery.read";
    private readonly ILocalAiArtifactService artifacts;
    private readonly IOptionsMonitor<OneWireOptions> options;
    private readonly IServiceScopeFactory scopeFactory;
    private readonly ILocalGptVocabularyService vocabulary;
    private readonly ILogger<PublisherMediaDeliveryService> logger;
    private readonly IDataProtector protector;
    private readonly string storePath;
    private readonly object gate = new();
    private Dictionary<Guid, PublisherMediaDeliveryRegistration> requests;

    /// <summary>Uses the user's persistent application data protection keys for delivery receipts.</summary>
    public PublisherMediaDeliveryService(ILocalAiArtifactService artifacts, IOptionsMonitor<OneWireOptions> options,
        IServiceScopeFactory scopeFactory, ILocalGptVocabularyService vocabulary, IDataProtectionProvider protection,
        ILogger<PublisherMediaDeliveryService> logger)
        : this(artifacts, options, scopeFactory, vocabulary, protection, logger,
            LocalGptApplicationDataPaths.ResolveUserPath("OneWire", "PublisherMediaDeliveries", "receipts.bin")) { }

    internal PublisherMediaDeliveryService(ILocalAiArtifactService artifacts, IOptionsMonitor<OneWireOptions> options,
        IServiceScopeFactory scopeFactory, ILocalGptVocabularyService vocabulary, IDataProtectionProvider protection,
        ILogger<PublisherMediaDeliveryService> logger, string storePath)
    {
        this.artifacts = artifacts;
        this.options = options;
        this.scopeFactory = scopeFactory;
        this.vocabulary = vocabulary;
        this.logger = logger;
        this.storePath = Path.GetFullPath(storePath);
        protector = protection.CreateProtector("LocalGPT.OneWire.PublisherMediaDeliveries.v1");
        requests = Load();
    }

    internal void Register(Guid correlationId, string peerId, Guid goalId, string projectContextJson)
    {
        if (correlationId == Guid.Empty || goalId == Guid.Empty || string.IsNullOrWhiteSpace(peerId) || string.IsNullOrWhiteSpace(projectContextJson))
            return;

        string? kind;
        try
        {
            using var context = JsonDocument.Parse(projectContextJson);
            kind = context.RootElement.ValueKind == JsonValueKind.Object &&
                context.RootElement.TryGetProperty("publisherMediaKind", out var element) && element.ValueKind == JsonValueKind.String
                ? element.GetString() : null;
        }
        catch (JsonException error)
        {
            logger.LogDebug(error, "Ignored invalid PublisherStudio media context for Council {CorrelationId}.", correlationId);
            return;
        }

        var contentType = kind switch
        {
            "picture" => "image/png",
            "video" => "video/mp4",
            "audio" => "audio/wav",
            _ => null
        };
        if (contentType is null) return;

        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            if (requests.TryGetValue(correlationId, out var existing) && existing.ExpiresUtc > now)
            {
                if (!string.Equals(existing.PeerId, peerId, StringComparison.OrdinalIgnoreCase) ||
                    existing.GoalId != goalId || existing.ContentType != contentType)
                    throw new InvalidOperationException("The media delivery request already has a different owner or content type.");
                return;
            }

            Save(correlationId, new PublisherMediaDeliveryRegistration(peerId, goalId, contentType,
                now.AddMinutes(Math.Max(1, options.CurrentValue.PublisherMediaDeliveryMinutes)), []));
        }
    }

    internal void TrackRun(string correlationId, Guid goalId, Guid runId)
    {
        try
        {
            if (!Guid.TryParse(correlationId, out var id) || runId == Guid.Empty) return;
            lock (gate)
            {
                if (requests.TryGetValue(id, out var delivery) && delivery.GoalId == goalId &&
                    delivery.ExpiresUtc > DateTimeOffset.UtcNow &&
                    !requests.Values.Any(request => request.ExpiresUtc > DateTimeOffset.UtcNow && request.RunIds.Contains(runId)))
                    Save(id, delivery with { RunIds = [.. delivery.RunIds, runId] });
            }
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not associate PublisherStudio media with Council run {RunId}.", runId);
        }
    }

    internal void CompleteCouncil(Guid correlationId, Guid goalId)
    {
        try
        {
            lock (gate)
            {
                if (requests.TryGetValue(correlationId, out var delivery) && delivery.GoalId == goalId && !delivery.CouncilFinished &&
                    delivery.ExpiresUtc > DateTimeOffset.UtcNow)
                    Save(correlationId, delivery with { CouncilFinished = true });
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException)
        {
            logger.LogWarning(error, "Could not finish the PublisherStudio media request {CorrelationId}.", correlationId);
        }
    }

    internal void Record(Guid? runId, DxAiFunctionInvocationResult result)
    {
        if (runId is not Guid id || !result.Succeeded ||
            result.Value is not LocalAiRuntimeJobResult { Succeeded: true } job)
            return;

        var contentType = GetGenerationContentType(result.FunctionName);
        if (contentType is null) return;

        try
        {
            PublisherGraftMediaProvenance? graft = null;
            var hasGenerationAdapter = job.Metadata.ContainsKey("graft_deployment_id") || job.Metadata.ContainsKey("graft_checkpoint_sha256")
                || job.Metadata.ContainsKey("graft_adapter_sha256");
            var hasEditTest = job.Metadata.ContainsKey("graft_edit_test_deployment_id") || job.Metadata.ContainsKey("graft_edit_test_checkpoint_sha256")
                || job.Metadata.ContainsKey("graft_edit_test_adapter_sha256") || job.Metadata.ContainsKey("graft_edit_test_approval_sha256");
            if (hasGenerationAdapter || hasEditTest)
            {
                var prefix = hasEditTest ? "graft_edit_test_" : "graft_";
                var checkpointHash = job.Metadata.GetValueOrDefault(prefix + "checkpoint_sha256");
                var adapterHash = job.Metadata.GetValueOrDefault(prefix + "adapter_sha256");
                var compatibleFunction = hasEditTest
                    ? result.FunctionName == "localai.image.edit.workspace"
                    : result.FunctionName is "localai.image.generate" or "localai.video.generate" or "localai.video.from-image.workspace";
                if ((hasGenerationAdapter && hasEditTest) || !compatibleFunction
                    || (hasEditTest && !IsSha256(job.Metadata.GetValueOrDefault("graft_edit_test_approval_sha256")))
                    || !Guid.TryParseExact(job.Metadata.GetValueOrDefault(prefix + "deployment_id"), "N", out var deploymentId)
                    || deploymentId == Guid.Empty || !IsSha256(checkpointHash) || !IsSha256(adapterHash) || !IsSha256(job.ArtifactSha256))
                    throw new InvalidDataException("The trained media receipt is missing verified deployment or artifact identity.");
                graft = new PublisherGraftMediaProvenance(deploymentId, checkpointHash!, adapterHash!);
            }
            var artifact = artifacts.Resolve(job.ArtifactId, job.ArtifactFileName);
            if (artifact?.ContentType != contentType || artifact.Length <= 0) return;
            lock (gate)
            {
                var (correlationId, delivery) = requests.FirstOrDefault(pair =>
                    pair.Value.ExpiresUtc > DateTimeOffset.UtcNow && pair.Value.RunIds.Contains(id));
                if (delivery is not null && delivery.ContentType == contentType && delivery.Artifact is null)
                    Save(correlationId, delivery with
                    {
                        Artifact = new PublisherMediaDeliveryArtifact(artifact.ArtifactId, artifact.FileName, artifact.Length, job.ArtifactSha256, graft)
                    });
            }
        }
        catch (Exception error)
        {
            logger.LogWarning(error, "Could not associate a generated asset with Council run {RunId}.", runId);
        }
    }

    private bool IsSha256(string? value)
    {
        try
        {
            return value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherMediaDeliveryService.IsSha256 failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<PublisherMediaReadResult> ReadAsync(string peerId, PublisherMediaReadRequest request, CancellationToken cancellationToken)
    {
        PublisherMediaDeliveryArtifact? published;
        string contentType;
        Guid[] completedRunIds;
        lock (gate)
        {
            if (!requests.TryGetValue(request.CouncilCorrelationId, out var delivery) ||
                delivery.ExpiresUtc <= DateTimeOffset.UtcNow || !string.Equals(delivery.PeerId, peerId, StringComparison.OrdinalIgnoreCase))
                return new("Unavailable");
            published = delivery.Artifact;
            contentType = delivery.ContentType;
            if (published is null && !delivery.CouncilFinished)
                return new("Waiting");
            completedRunIds = delivery.RunIds;
        }

        if (published is null)
        {
            var scope = scopeFactory.CreateAsyncScope();
            await using var configuredScope = scope.ConfigureAwait(false);
            var deferred = scope.ServiceProvider.GetRequiredService<IDeferredDxAiInvocationService>();
            var statuses = vocabulary.Get();
            foreach (var runId in completedRunIds)
            {
                var invocations = await deferred.GetForRunAsync(runId, cancellationToken).ConfigureAwait(false);
                if (invocations.Any(item => GetGenerationContentType(item.FunctionName) == contentType &&
                    (item.Status == statuses.DeferredPendingApproval || item.Status == statuses.DeferredExecuting)))
                    return new("Waiting");
            }
            lock (gate)
            {
                if (!requests.TryGetValue(request.CouncilCorrelationId, out var delivery) ||
                    delivery.ExpiresUtc <= DateTimeOffset.UtcNow || !string.Equals(delivery.PeerId, peerId, StringComparison.OrdinalIgnoreCase))
                    return new("Unavailable");
                published = delivery.Artifact;
            }
            if (published is null) return new("CompletedWithoutFile");
        }
        var artifact = artifacts.Resolve(published.ArtifactId, published.FileName);
        if (artifact is null || artifact.Length != published.Length || artifact.ContentType != contentType)
            return new("Unavailable");
        if (request.Offset < 0 || request.Offset >= artifact.Length ||
            (request.Offset != 0 || !string.IsNullOrEmpty(request.ArtifactId)) && request.ArtifactId != artifact.ArtifactId)
            return new("Unavailable");

        // Leave space for metadata, base64 expansion, and the encrypted envelope.
        var wireLimit = Math.Min(options.CurrentValue.MaximumMessageBytes, OneWireProtocol.MaximumMessageBytes);
        var chunkLimit = (wireLimit - 2048) / 4;
        if (chunkLimit <= 0 || request.Count <= 0) return new("Unavailable");
        var count = (int)Math.Min(Math.Min(request.Count, chunkLimit), artifact.Length - request.Offset);
        var data = new byte[count];
        try
        {
            var file = new FileStream(artifact.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
            await using (file.ConfigureAwait(false))
            {
                if (file.Length != artifact.Length) return new("Unavailable");
                file.Position = request.Offset;
                await file.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (IOException error)
        {
            logger.LogDebug(error, "Generated artifact {ArtifactId} is no longer readable.", artifact.ArtifactId);
            return new("Unavailable");
        }

        return new("Ready", artifact.ArtifactId, artifact.FileName, artifact.ContentType, artifact.Length, request.Offset, data,
            published.Sha256, published.Graft);
    }

    private Dictionary<Guid, PublisherMediaDeliveryRegistration> Load()
    {
        try
        {
            var data = protector.Unprotect(File.ReadAllBytes(storePath));
            return Unexpired(JsonSerializer.Deserialize<Dictionary<Guid, PublisherMediaDeliveryRegistration>>(data) ?? []);
        }
        catch (FileNotFoundException) { return []; }
        catch (DirectoryNotFoundException) { return []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            logger.LogWarning(error, "Could not recover PublisherStudio media receipts.");
            return [];
        }
    }

    // Called under gate. Publish the new in-memory state only once the receipt is durable.
    private void Save(Guid correlationId, PublisherMediaDeliveryRegistration delivery)
    {
        try
        {
            var updated = Unexpired(requests);
            updated[correlationId] = delivery;
            var directory = Path.GetDirectoryName(storePath)!;
            Directory.CreateDirectory(directory);
            var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
            var data = protector.Protect(JsonSerializer.SerializeToUtf8Bytes(updated));
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, storePath, overwrite: true);
                requests = updated;
            }
            finally
            {
                try { File.Delete(temporary); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    logger.LogWarning(error, "Could not remove a temporary PublisherStudio media receipt.");
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherMediaDeliveryService.Save failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Dictionary<Guid, PublisherMediaDeliveryRegistration> Unexpired(
        Dictionary<Guid, PublisherMediaDeliveryRegistration> deliveries)
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            return deliveries.Where(pair => pair.Value.ExpiresUtc > now).ToDictionary();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherMediaDeliveryService.Unexpired failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? GetGenerationContentType(string functionName)
    {
        try
        {
            return functionName switch
    {
        "localai.image.generate" or "localai.image.edit.workspace" => "image/png",
        "localai.video.generate" or "localai.video.from-image.workspace" => "video/mp4",
        "localai.audio.generate" => "audio/wav",
        _ => null
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PublisherMediaDeliveryService.GetGenerationContentType failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
