namespace LocalGPT.BusinessObjects;

/// <summary>A versioned choice made before execution against a declared result contract.</summary>
public sealed record AcornDecision(
    Guid Id, string PolicyRevision, string Stage, string Intervention, string Reason,
    AcornDeliveryContract Contract, int AttemptLimit);

/// <summary>Identifies the authorized consumer, capability and verifier for a required effect.</summary>
public sealed record AcornDeliveryContract(
    Guid Id, string Capability, string Consumer, string Verifier, string InputSha256);

/// <summary>A bounded, attributable attempt and its last proven stage.</summary>
public sealed record ZergAttempt(
    Guid Id, Guid DecisionId, Guid? CouncilRunId, string Stage, string State,
    DateTimeOffset StartedUtc, DateTimeOffset? FinishedUtc = null);

/// <summary>Verified workbook delivery from the protected sender journal. Contains no cell data or document bytes.</summary>
public sealed record VerifiedWorkbookExecution(
    AcornDecision Decision, ZergAttempt Attempt, Guid PublicationId, Guid PageId, Guid ObjectId, string FileSha256);
