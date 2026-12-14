namespace LocalGPT.BusinessObjects;

/// <summary>A versioned choice made before execution against a declared result contract.</summary>
public sealed record AcornDecision(
    Guid Id, string PolicyRevision, string Stage, string Intervention, string Reason,
    AcornDeliveryContract Contract, int AttemptLimit);

/// <summary>Identifies the authorized consumer, capability and verifier for a required effect.</summary>
public sealed record AcornDeliveryContract(
    Guid Id, string Capability, string Consumer, string Verifier, string InputSha256)
{
    /// <summary>Expected worksheet name, dimensions and typed cells including calculated values for a checked XLSX.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? ExpectedWorksheetSha256 { get; init; }
}

/// <summary>A bounded, attributable attempt and its last proven stage.</summary>
public sealed record ZergAttempt(
    Guid Id, Guid DecisionId, Guid? CouncilRunId, string Stage, string State,
    DateTimeOffset StartedUtc, DateTimeOffset? FinishedUtc = null);

/// <summary>Verified workbook delivery from the protected sender journal. Contains no cell data or document bytes.</summary>
public sealed record VerifiedWorkbookExecution(
    AcornDecision Decision, ZergAttempt Attempt, Guid PublicationId, Guid PageId, Guid ObjectId, string FileSha256);

/// <summary>Read-only link between a workbook decision, its single delivery attempt and an ungraded team outcome.</summary>
public sealed record WorkbookDeliveryEvidence(
    Guid GoalId, Guid CouncilRunId, Guid DecisionId, Guid AttemptId, int AttemptLimit, string PolicyRevision,
    string ReviewSha256, string WorksheetSha256, string FileSha256, string TeamEffectId,
    bool? OriginalBalancesMatched, int CorrectedCellCount);

/// <summary>Original checked failure retained with a revised submission even after history rolls over.</summary>
public sealed record GuestOutputMismatch(
    ZergAttempt Attempt, string SourceSha256, string ObservedOutputSha256, SessionSandboxRuntimeIdentity RuntimeIdentity);

/// <summary>A checked guest attempt and the measured failure it is trying to correct, if any.</summary>
public sealed record CheckedGuestExecution(AcornDecision Decision, ZergAttempt Attempt, GuestOutputMismatch? Previous = null);
