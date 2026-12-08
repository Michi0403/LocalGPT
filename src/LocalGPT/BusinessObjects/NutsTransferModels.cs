namespace LocalGPT.BusinessObjects;

/// <summary>One reviewed family of independently worded ordinary tasks and its frozen prompt digest.</summary>
public sealed record NutsTransferFamily(string Id, string PromptSha256, bool NegativeControl);

/// <summary>Immutable comparison contract recorded before either arm executes.</summary>
public sealed record NutsTransferManifest(int SchemaVersion, Guid Id, DateTimeOffset FrozenAtUtc,
    string BaselineRevision, string CandidateRevision, string ConditionsSha256, double MinimumGain,
    int Repetitions, IReadOnlyList<NutsTransferFamily> Families);

/// <summary>One observation joined to the actual Council run and independent evaluator receipt.
/// A null effect means that the evaluator could not measure a functional outcome.</summary>
public sealed record NutsTransferOutcome(string FamilyId, int Repetition, bool Candidate, Guid CouncilRunId,
    string EvaluatorReceiptId, DateTimeOffset StartedAtUtc, string Revision, string ConditionsSha256,
    string PromptSha256, bool? EffectPassed)
{
    internal bool SameModelRevisionInBothArms { get; init; }
}

public sealed record NutsTransferResult(bool Qualified, string Reason, long PlannedRuns, int ObservedRuns,
    int AssessedRuns, int HeldOutFamilies, int ControlFamilies, int BaselinePasses, int CandidatePasses,
    double? Gain, double? Lower95, double? Upper95)
{
    /// <summary>Optimistic gain if every missing measurement favors the candidate, with accepted outcomes fixed.</summary>
    public double? BestPossibleGain { get; init; }

    /// <summary>True when even the best completion would miss the frozen gate, or a required control has failed.</summary>
    public bool IsFutile { get; init; }
}
