using LocalGPT.BusinessObjects;

namespace LocalGPT.Interfaces;

/// <summary>Schedules Council activities and tracks their results.</summary>
public interface ICouncilActivityScheduler
{
    event Action? Changed;
    bool StorageUnavailable { get; }
    Task<IReadOnlyList<ActivityEntry>> ListAsync(bool unreadOnly, CancellationToken token);
    Task<Guid> ScheduleAsync(CouncilActivityPlan plan, Guid? replacing, Guid? expectedVersion, CancellationToken token);
    Task CancelAsync(Guid id, Guid version, CancellationToken token);
    Task ApproveImportAsync(Guid id, Guid version, string selectionHash, string? approvalNote, CancellationToken token);
    Task MarkReadAsync(Guid id, CancellationToken token);
}

public interface IScheduledActivityRunner
{
    Task<ScheduledOutcome> RunAsync(Guid id, CouncilActivityPlan plan, CancellationToken token);
    Task<ScheduledOutcome> ImportReviewedAsync(Guid id, CouncilActivityPlan plan, string selectionHash, CancellationToken token);
    Task ValidateAsync(CouncilActivityPlan plan, CancellationToken token);
    IReadOnlyList<DxaichatFunctionInfo> Functions();
    IReadOnlyList<ScheduledEndpoint> Endpoints();
}
