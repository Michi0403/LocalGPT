using LocalGPT.BusinessObjects;

namespace LocalGPT.Interfaces;

/// <summary>
/// Defines the contract for deferred DevExpress AI invocation behavior, allowing callers to depend on the capability without coupling to a concrete implementation.
/// </summary>
public interface IDeferredDxAiInvocationService
{
    /// <summary>Checks for a prior request for these exact review bytes and context. This never grants approval.</summary>
    Task<bool> HasReviewExecutionRequestAsync(Guid councilRunId, DxAiFunctionInvocationRequest execution,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Performs queue as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="functionName">Function name value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="approvalRequestId">Identifier of the approval request to use for this operation.</param>
    /// <param name="correlationId">Identifier of the correlation to use for this operation.</param>
    /// <param name="councilRunId">Identifier of the council run to use for this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="localWebAssemblyOperator">Whether the trusted local terminal originated this WebAssembly request.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    Task QueueAsync(
        string functionName,
        DxAiFunctionInvocationRequest request,
        Guid approvalRequestId,
        string correlationId,
        Guid? councilRunId,
        CancellationToken cancellationToken = default,
        bool localWebAssemblyOperator = false);

    /// <summary>
    /// Executes approved for heartbeat as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="councilRunId">Identifier of the council run to use for this operation.</param>
    /// <param name="councilRound">Council round value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    Task<IReadOnlyList<DeferredDxAiExecutionOutcome>> ExecuteApprovedForHeartbeatAsync(
        Guid councilRunId,
        int councilRound,
        CancellationToken cancellationToken = default);

    /// <summary>Checks whether this Council run still owns one or more exact deferred invocations awaiting a local human approval decision.</summary>
    /// <param name="councilRunId">Identifier of the Council run.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="functionName">Optional registered function name used to narrow the pending approval check.</param>
    /// <returns><see langword="true"/> while at least one invocation remains pending approval.</returns>
    Task<bool> HasPendingApprovalForRunAsync(
        Guid councilRunId,
        CancellationToken cancellationToken = default,
        string? functionName = null);

    /// <summary>
    /// Executes approved for approval request as part of the deferred DevExpress AI invocation service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="approvalRequestId">Identifier of the approval request to use for this operation.</param>
    /// <param name="councilRound">Council round value supplied to the deferred DevExpress AI invocation operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    Task<IReadOnlyList<DeferredDxAiExecutionOutcome>> ExecuteApprovedForApprovalRequestAsync(
        Guid approvalRequestId,
        int councilRound = 0,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the approval-gated function requests one Council run recorded, as technical evidence for goal review.
    /// Parameters and results are never returned.
    /// </summary>
    /// <param name="councilRunId">Identifier of the Council run.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>Function name, status and timestamps of each recorded request.</returns>
    Task<IReadOnlyList<DeferredDxAiInvocationSummary>> GetForRunAsync(
        Guid councilRunId,
        CancellationToken cancellationToken = default);

    /// <summary>Lists all recorded requests in a Council run whose function name matches the supplied scope.</summary>
    Task<IReadOnlyList<DeferredDxAiInvocationSummary>> GetForRunFunctionsAsync(
        Guid councilRunId,
        IReadOnlyCollection<string> functionNames,
        CancellationToken cancellationToken = default);
    /// <summary>Projects matching Publisher delivery records without exposing the approved parameters or result payload.</summary>
    Task<IReadOnlyList<DeferredGoalDeliveryEvidence>> GetForRunDeliveryAsync(
        Guid councilRunId,
        IReadOnlyList<GoalDeliveryRequirement> requirements,
        CancellationToken cancellationToken = default);
    /// <summary>Retrieves only the compiler diagnostics of an exact completed code-generation review owned by the Council.</summary>
    /// <param name="councilRunId">Owning Council run.</param>
    /// <param name="reviewId">Exact reviewed source generation.</param>
    /// <param name="cancellationToken">Cancels retrieval.</param>
    /// <returns>Persisted compiler diagnostics or an empty string if unavailable.</returns>
    Task<string> GetCodeGenerationBuildEvidenceAsync(Guid councilRunId, Guid reviewId, CancellationToken cancellationToken = default);
}
