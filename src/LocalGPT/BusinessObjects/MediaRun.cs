namespace LocalGPT.BusinessObjects;

/// <summary>A display-only view of a media request. Never carries prompt text, local paths or transcription content.</summary>
public sealed record MediaRun(Guid Id, string Kind, string Model, string Settings, DateTime CreatedUtc,
    DateTime? StartedUtc, DateTime? FinishedUtc, string State, string Outcome, string Device, string? Preview,
    string? Sha256, Guid? Conversation, Guid? Council, Guid? Approval, int Attempts, bool Benchmark = false, Guid? InputRunId = null,
    IReadOnlyList<string>? Frames = null, string? Publication = null);

/// <summary>Portable, untrusted benchmark evidence. Media must already belong to this profile's artifact store.</summary>
public sealed record MediaBenchmarkReceipt(Guid Id, LocalAiCapability Capability, string Model, string Revision,
    DateTime StartedUtc, double Seconds, string Device, bool Completed, int? Width, int? Height, int? Steps,
    int? Frames, int? FramesPerSecond, double? GuidanceScale, long? Seed, string? ArtifactId, string? ArtifactFileName,
    string? ArtifactSha256, Guid? InputRunId, int? ReferenceWords, int? WordErrors, bool MemoryLimit = false,
    bool Cancelled = false, bool PrecisionUnsupported = false);
