namespace LocalGPT.BusinessObjects;

/// <summary>Authenticated request to read part of a generated PublisherStudio media file.</summary>
internal sealed record PublisherMediaReadRequest(Guid CouncilCorrelationId, string ArtifactId, long Offset, int Count);

/// <summary>Generated media metadata and the requested bytes, when generation has completed.</summary>
internal sealed record PublisherMediaReadResult(string Status, string ArtifactId = "", string FileName = "",
    string ContentType = "", long Length = 0, long Offset = 0, byte[]? Data = null, string Sha256 = "",
    PublisherGraftMediaProvenance? Graft = null);

/// <summary>Tracks the source peer and first successful, matching media artifact for a Council request.</summary>
internal sealed record PublisherMediaDeliveryRegistration(string PeerId, Guid GoalId, string ContentType, DateTimeOffset ExpiresUtc,
    Guid[] RunIds, bool CouncilFinished = false, PublisherMediaDeliveryArtifact? Artifact = null);

/// <summary>Durable artifact identity and metadata. The path is resolved from the managed inventory on each read.</summary>
internal sealed record PublisherMediaDeliveryArtifact(string ArtifactId, string FileName, long Length, string Sha256,
    PublisherGraftMediaProvenance? Graft = null);

/// <summary>Verified training deployment used to generate the asset that was actually served.</summary>
internal sealed record PublisherGraftMediaProvenance(Guid DeploymentId, string CheckpointSha256, string AdapterSha256);
