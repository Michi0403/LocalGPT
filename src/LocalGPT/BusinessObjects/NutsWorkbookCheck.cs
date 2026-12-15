using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>A reviewer-assigned task label and digests only. A refusal control must have no expected worksheet.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NutsWorkbookFamily(string Id, string PromptSha256, bool NegativeControl,
    string? ExpectedWorksheetSha256, string? MovementsSha256);

/// <summary>Private stock reference pins, comparison settings and two independently specified baselines.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NutsWorkbookComparison(string ReferenceSourceSha256, string FamiliesSha256,
    string ConditionsSha256, string OrdinarySha256, string FixedSha256, int MaxActions, int MaxMilliseconds,
    int Repetitions, double MinimumGain);

/// <summary>Check a prospective set, or compare one existing delivery when GoalId is supplied.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NutsWorkbookCheck(NutsPolicyScope Scope, string Policy, IReadOnlyList<NutsWorkbookFamily> Families,
    Guid? GoalId = null)
{
    /// <summary>Optional planning for an unseen set of stock tasks. Never applicable to an existing goal.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NutsWorkbookComparison? Comparison { get; init; }
}

/// <summary>Exact UTF-8 bytes for the offline three-strategy evaluator. No assignments or approval.</summary>
public sealed record NutsWorkbookPlan(string Sha256, int PlannedRuns, byte[] PlanBytes);

/// <summary>Original screening inputs and the identity of the comparison retained by the reviewer.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record NutsWorkbookReservationRequest(NutsWorkbookCheck Check, Guid TrialId,
    DateTimeOffset FrozenAtUtc, string PlanSha256)
{
    // Keep approval and reservation digests from inline requests stable.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool UsePreparedFamiliesFile { get; init; }
}

/// <summary>Read-only diagnostics. Neither unseen inputs nor a matching worksheet prove a learned improvement.</summary>
public sealed record NutsWorkbookReport(string Finding, int AssessmentFamilies, int RefusalControls,
    bool? MatchesExpectedWorksheet = null, bool? OriginalBalancesMatched = null, int? CorrectedCellCount = null)
{
    /// <summary>Present only after successful screening of an explicit comparison request.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NutsWorkbookPlan? ComparisonPlan { get; init; }

    public bool CanDispatch => false;
    public bool CanActivate => false;
}

// Only the authenticated readback path can supply the author binding, never the HTTP caller.
internal sealed record WorkbookEffectBinding(string EffectId, string TeamKey, string Role, Guid? ProjectId,
    Guid? ProjectRevisionId, NutsRouteRevision Route, string PromptSha256, string? MovementsSha256);
internal sealed record WorkbookObservation(GoalExecutionState State, WorkbookDeliveryEvidence? Delivery = null,
    WorkbookEffectBinding? Author = null);
