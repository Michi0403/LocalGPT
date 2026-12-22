namespace LocalGPT.BusinessObjects;

/// <summary>Runtime-only attribution from the resolved route and role of one participant request.</summary>
internal sealed record CouncilNativeToolParticipant(Guid RunId, string Role, string RouteKey, string ModelRevision)
{
    // Bounded by the fixed set of input codes. Never stores model arguments.
    internal System.Collections.Concurrent.ConcurrentDictionary<string, byte> InputFeedback { get; } = new();
}

/// <summary>Coordinator-observed evidence from an ordinary Council. Raw request and response text stay in the originating run.</summary>
public sealed class CouncilLearningEvidence
{
    public string Id { get; set; } = string.Empty;
    public string CandidateId { get; set; } = string.Empty;
    public Guid RunId { get; set; }
    public Guid? ChatRunId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? ProjectRevisionId { get; set; }
    public string TeamKey { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public string RouteKey { get; set; } = string.Empty;
    public string ModelRevision { get; set; } = string.Empty;
    public int Round { get; set; }
    public string Phase { get; set; } = string.Empty;
    public string EvidenceKind { get; set; } = string.Empty;
    public string Evaluator { get; set; } = string.Empty;
    public string EvaluatorRevision { get; set; } = string.Empty;
    public string SourceSha256 { get; set; } = string.Empty;
    public string PromptSha256 { get; set; } = string.Empty;
    public string? ExecutionConditionsSha256 { get; set; }
    public string RelatedRouteKey { get; set; } = string.Empty;
    public string RelatedSourceSha256 { get; set; } = string.Empty;
    public bool? Passed { get; set; }
    public DateTime ObservedUtc { get; set; }
}

/// <summary>An operator's triage of the exact set of failures visible on a learning candidate.</summary>
public sealed class CouncilLearningDecision
{
    public long Id { get; set; }
    public string CandidateId { get; set; } = string.Empty;
    public string EvidenceVersion { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public DateTime DecidedUtc { get; set; }
    public DateTime? RemindUtc { get; set; }
}

/// <summary>A group of observed failures for one evaluator, project, role, team and exact model route.</summary>
public sealed record CouncilLearningCandidate(string Id, string EvidenceVersion, string State,
    DateTime? RemindUtc, IReadOnlyList<CouncilLearningEvidence> Evidence);
