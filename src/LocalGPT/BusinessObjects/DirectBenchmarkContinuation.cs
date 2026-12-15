namespace LocalGPT.BusinessObjects;

/// <summary>Maps a direct measurement child to its immutable parent plan. Ordinals start at one.</summary>
/// <param name="RunId">Parent benchmark run.</param>
/// <param name="PlanSha256">Digest of the parent plan bytes.</param>
/// <param name="ProfileOrdinal">Original route and settings position.</param>
/// <param name="TaskOrdinals">Parent task positions ordered by child task position.</param>
/// <param name="Revision">Installed revision selected for this child only.</param>
public sealed record DirectBenchmarkParent(Guid RunId, string PlanSha256, int ProfileOrdinal, int[] TaskOrdinals, string Revision)
{
    /// <summary>True only for a separately confirmed retry of recorded operational failures.</summary>
    public bool RetryOperational { get; init; }

    /// <summary>One-based position in the parent's continuation log. Older children need their original link.</summary>
    public int? LinkOrdinal { get; init; }
}

internal sealed record DirectBenchmarkPreview(Guid Parent, string PlanSha256, string Route, string Revision,
    bool OriginalRevisionKnown, int Missing, int Ambiguous, int OperationalFailures, int TimeoutSeconds,
    string Fingerprint, Guid[] Children, bool RetryOperational)
{
    internal int? MaximumSubjectAttempts { get; init; }
    internal int ExhaustedFailures { get; init; }
    internal int Calls => RetryOperational ? OperationalFailures - ExhaustedFailures : Missing;
    internal int RecoveredLinks { get; init; }
}
