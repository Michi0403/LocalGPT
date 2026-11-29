namespace LocalGPT.BusinessObjects;

/// <summary>
/// Parameter-free view of one approval-gated DXFunction request recorded for a Council run; used as technical
/// delivery evidence by goal review. Parameters, results and payloads are deliberately excluded.
/// </summary>
/// <param name="DeferredInvocationId">Identifier of the deferred invocation.</param>
/// <param name="ApprovalRequestId">Human Collaboration request that gates the invocation.</param>
/// <param name="FunctionName">Requested DXFunction.</param>
/// <param name="Status">Deferred lifecycle status (pending approval, executing, completed, failed, declined).</param>
/// <param name="ResultStatus">Registry result status once executed; empty while pending.</param>
/// <param name="UpdatedAtUtc">Last status change.</param>
public sealed record DeferredDxAiInvocationSummary(
    Guid DeferredInvocationId,
    Guid ApprovalRequestId,
    string FunctionName,
    string Status,
    string ResultStatus,
    DateTime UpdatedAtUtc);

/// <summary>Exact destination expected by a linked goal, with the names of its specialized functions.</summary>
public sealed record GoalDeliveryRequirement(
    string CapabilityKey,
    string PeerId,
    string Target,
    string TargetParameter,
    IReadOnlyCollection<string> FunctionNames);

/// <summary>Dispatch identifiers written by the local function handler after it queued a request.</summary>
public sealed record DeferredDeliveryDispatch(Guid WorkItemId, Guid CorrelationId, Guid? RequestMessageId = null);

/// <summary>One matching deferred request and, if recorded, its exact dispatch references.</summary>
public sealed record DeferredGoalDeliveryEvidence(
    string CapabilityKey,
    DeferredDxAiInvocationSummary Request,
    DeferredDeliveryDispatch? Dispatch);
