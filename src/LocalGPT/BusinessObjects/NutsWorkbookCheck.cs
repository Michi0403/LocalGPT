using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>A reviewer-assigned task label and digests only. A refusal control must have no expected worksheet.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NutsWorkbookFamily(string Id, string PromptSha256, bool NegativeControl,
    string? ExpectedWorksheetSha256, string? MovementsSha256);

/// <summary>Check a prospective set, or compare one existing delivery when GoalId is supplied.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record NutsWorkbookCheck(NutsPolicyScope Scope, string Policy, IReadOnlyList<NutsWorkbookFamily> Families,
    Guid? GoalId = null);

/// <summary>Read-only diagnostics. Neither unseen inputs nor a matching worksheet prove a learned improvement.</summary>
public sealed record NutsWorkbookReport(string Finding, int AssessmentFamilies, int RefusalControls,
    bool? MatchesExpectedWorksheet = null, bool? OriginalBalancesMatched = null, int? CorrectedCellCount = null)
{
    public bool CanDispatch => false;
    public bool CanActivate => false;
}

// Only the authenticated readback path can supply the author binding, never the HTTP caller.
internal sealed record WorkbookEffectBinding(string EffectId, string TeamKey, string Role, Guid? ProjectId,
    Guid? ProjectRevisionId, NutsRouteRevision Route, string PromptSha256, string? MovementsSha256);
internal sealed record WorkbookObservation(GoalExecutionState State, WorkbookDeliveryEvidence? Delivery = null,
    WorkbookEffectBinding? Author = null);
