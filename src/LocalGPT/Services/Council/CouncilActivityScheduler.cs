using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services.Council;

/// <summary>Claims one occurrence at a time. A restart never repeats a dispatched model or peer call.</summary>
public sealed class CouncilActivityScheduler(
    IDbContextFactory<LocalGptMemoryDbContext> database, IDatabaseInitializationService initialization,
    IServiceScopeFactory scopes, ActivityCalendar calendar, ScheduledDeliveryCheck deliveries, ScheduledAnswerReview answers, ILogger<CouncilActivityScheduler> logger)
    : BackgroundService, ICouncilActivityScheduler
{
    private readonly JsonSerializerOptions json = new() { RespectNullableAnnotations = true, AllowDuplicateProperties = false };
    private readonly SemaphoreSlim wake = new(0, 1);
    private readonly SemaphoreSlim dispatch = new(1, 1);
    private readonly object sync = new();
    private DateTime openedUtc = DateTime.UtcNow;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> uncertain = new();
    private readonly Dictionary<Guid, CancellationTokenSource> active = [];
    public event Action? Changed;

    private void Publish()
    {
        try
        {
            lock (sync) { if (wake.CurrentCount == 0) wake.Release(); }
            foreach (var subscriber in Changed?.GetInvocationList() ?? [])
            {
                try { ((Action)subscriber)(); }
                catch (Exception ex) { logger.LogWarning("Schedule view unavailable ({Reason}).", ex.GetType().Name); }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.Publish failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private ActivityEntry Read(ScheduledCouncilActivity item)
    {
        try
        {
            item.DueUtc = DateTime.SpecifyKind(item.DueUtc, DateTimeKind.Utc);
            return new(item, JsonSerializer.Deserialize<CouncilActivityPlan>(item.PlanJson, json) ?? throw new JsonException(),
                item.ResultJson.Length == 0 ? null : JsonSerializer.Deserialize<ScheduledOutcome>(item.ResultJson, json));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.Read failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<IReadOnlyList<ActivityEntry>> ListAsync(bool unreadOnly, CancellationToken token)
    {
        try
        {
            await initialization.InitializeAsync(token);
            await using var db = await database.CreateDbContextAsync(token);
            await using var scope = scopes.CreateAsyncScope();
            var terms = scope.ServiceProvider.GetRequiredService<ILocalGptVocabularyService>().Get();
            var decisions = db.DeferredDxAiInvocations;
            // Read the occurrence and its decisions in one snapshot, even for receipts from older builds.
            var rows = await db.ScheduledCouncilActivities.AsNoTracking()
                .Where(x => !unreadOnly || x.ReadUtc == null).OrderBy(x => x.DueUtc).ThenBy(x => x.Id)
                .Select(x => new
                {
                    Item = x,
                    Pending = x.Phase == ActivityPhase.Running &&
                        decisions.Any(d => d.CouncilRunId == x.Id && d.Status == terms.DeferredPendingApproval),
                    Declined = (x.Phase == ActivityPhase.Completed || x.Phase == ActivityPhase.Warning || x.Phase == ActivityPhase.Review) &&
                        decisions.Any(d => d.CouncilRunId == x.Id && d.Status == terms.DeferredDeclined),
                    Failed = (x.Phase == ActivityPhase.Completed || x.Phase == ActivityPhase.Warning || x.Phase == ActivityPhase.Review) &&
                        decisions.Any(d => d.CouncilRunId == x.Id && d.Status == terms.DeferredFailed)
                }).ToListAsync(token);
            var list = new List<ActivityEntry>();
            foreach (var snapshot in rows)
            {
                var row = snapshot.Item;
                try
                {
                    var entry = Read(row);
                    var council = entry.Plan.Kind == ScheduledActivityKind.Council || entry.Plan.CouncilReview;
                    if (council && snapshot.Pending)
                        entry = entry with { Result = (entry.Result ?? new ScheduledOutcome("", Run: row.Id)) with
                            { Warning = "Waiting for your decision in Approvals & team." } };
                    else if (council && CouncilProblem(snapshot.Declined, snapshot.Failed) is { } reason)
                    {
                        row.Phase = ActivityPhase.Failed;
                        entry = entry with { Result = (entry.Result ?? new ScheduledOutcome("", Run: row.Id)) with
                            { Failed = true, NeedsReview = false, Warning = reason } };
                    }
                    else if (row.Phase == ActivityPhase.Completed && entry.Plan.Kind is ScheduledActivityKind.SoloChat or ScheduledActivityKind.Council &&
                        entry.Result is { } result)
                    {
                        var reviewed = answers.Assess(entry.Plan, result);
                        if (reviewed.Failed || reviewed.Warning != null)
                        {
                            row.Phase = reviewed.Failed ? ActivityPhase.Failed : ActivityPhase.Warning;
                            entry = entry with { Result = reviewed };
                        }
                    }
                    list.Add(entry);
                }
                catch (JsonException)
                {
                    list.Add(new(row, new() { Title = row.Title }, new("This plan could not be read. Cancel it and create a fresh plan.", Failed: true)));
                }
            }
            return list;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.ListAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private ScheduledCouncilActivity New(CouncilActivityPlan p, DateTime due, Guid series, int position)
    {
        try
        {
            return new()
    {
        Id = Guid.NewGuid(), SeriesId = series, Position = position, PlanJson = JsonSerializer.Serialize(p, json),
        DueUtc = due, Title = p.Title.Trim(), Version = Guid.NewGuid(),
        Phase = p.AfterSeries.HasValue && !p.TriggerId.HasValue ? ActivityPhase.Waiting : ActivityPhase.Planned
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.New failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task<Guid> ScheduleAsync(CouncilActivityPlan plan, Guid? replacing, Guid? expectedVersion, CancellationToken token)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(plan);
            var p = JsonSerializer.Deserialize<CouncilActivityPlan>(JsonSerializer.Serialize(plan, json), json)!;
            p.TriggerId = null;
            p.AnchorPosition = 0;
            p.Start = DateTime.SpecifyKind(p.Start, DateTimeKind.Unspecified);
            if (string.IsNullOrWhiteSpace(p.Title) || p.Title.Length > 160 || !Enum.IsDefined(p.Repeat) || !Enum.IsDefined(p.Kind)
                || p.Interval <= 0 || p.DurationMinutes <= 0 || p.Until < p.Start || p.Repeat == ActivityRepeat.Weekdays && p.Interval != 1)
                throw new InvalidOperationException("Check the title, repeat interval, duration and end date.");
            if (p.Repeat == ActivityRepeat.Weekdays && p.Start.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
                throw new InvalidOperationException("Choose a weekday for the first meeting.");
            var due = calendar.ToUtc(p.Start, p.Zone);
            await initialization.InitializeAsync(token);
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IScheduledActivityRunner>().ValidateAsync(p, token);
            await using var db = await database.CreateDbContextAsync(token);
            await using var tx = await db.Database.BeginTransactionAsync(token);
            var series = Guid.NewGuid();
            var position = 0;
            ScheduledCouncilActivity? old = null;
            if (replacing.HasValue)
            {
                old = await db.ScheduledCouncilActivities.SingleAsync(x => x.Id == replacing, token);
                if (old.Version != expectedVersion || old.Phase is not (ActivityPhase.Planned or ActivityPhase.Waiting))
                    throw new InvalidOperationException("This event changed. Refresh the calendar before editing.");
                series = old.SeriesId;
                position = old.Position;
                var prior = Read(old).Plan;
                // Editing a title in February must not turn a monthly 31st into the 28th.
                if (due == old.DueUtc && prior.Zone == p.Zone && prior.Repeat == p.Repeat && prior.Interval == p.Interval)
                {
                    p.Start = prior.Start;
                    p.AnchorPosition = prior.AnchorPosition;
                }
                else p.AnchorPosition = position;
            }
            if (p.AfterSeries is { } parent)
            {
                var pending = await db.ScheduledCouncilActivities.AsNoTracking()
                    .Where(x => x.SeriesId == parent && (x.Phase == ActivityPhase.Planned || x.Phase == ActivityPhase.Running ||
                            x.Phase == ActivityPhase.Waiting || x.Phase == ActivityPhase.Review)).OrderBy(x => x.Position).FirstOrDefaultAsync(token);
                if (pending == null || p.Repeat != ActivityRepeat.Once)
                    throw new InvalidOperationException("Select an active predecessor. Follow-ups inherit its cadence.");
                due = pending.DueUtc;
                var seen = new HashSet<Guid> { series };
                while (pending != null)
                {
                    if (!seen.Add(pending.SeriesId)) throw new InvalidOperationException("Choose a dependency without a loop.");
                    var next = Read(pending).Plan.AfterSeries;
                    pending = next == null ? null : await db.ScheduledCouncilActivities.AsNoTracking()
                        .Where(x => x.SeriesId == next).OrderByDescending(x => x.Position).FirstOrDefaultAsync(token);
                }
            }
            else if (due < DateTime.UtcNow.AddMinutes(-1))
                throw new InvalidOperationException("Choose a future start or use Run now.");
            var row = New(p, due, series, position);
            if (old == null) db.Add(row);
            else
            {
                row.Id = old.Id;
                db.Entry(old).CurrentValues.SetValues(row);
            }
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
            Publish();
            return row.Id;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.ScheduleAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task MarkReadAsync(Guid id, CancellationToken token)
    {
        try
        {
            await using var db = await database.CreateDbContextAsync(token);
            var row = await db.ScheduledCouncilActivities.SingleAsync(x => x.Id == id, token);
            if (row.EndedUtc == null) return;
            if (row.Phase == ActivityPhase.Review)
            {
                // A decision may have arrived after the original review receipt. Only a
                // confirmed failure is dismissible while the stored phase still says Review.
                var plan = Read(row).Plan;
                if (!(plan.Kind == ScheduledActivityKind.Council || plan.CouncilReview) ||
                    await CouncilDecisionAsync(db, row.Id, token) is null || await AwaitingDecisionAsync(db, row.Id, token)) return;
            }
            row.ReadUtc = DateTime.UtcNow;
            row.Version = Guid.NewGuid();
            await db.SaveChangesAsync(token);
            Publish();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.MarkReadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task CancelAsync(Guid id, Guid version, CancellationToken token)
    {
        try
        {
            await using var db = await database.CreateDbContextAsync(token);
            var row = await db.ScheduledCouncilActivities.SingleAsync(x => x.Id == id, token);
            if (version != row.Version) throw new InvalidOperationException("The schedule changed. Refresh and retry.");
            if (row.Phase == ActivityPhase.Running)
            {
                lock (sync) { if (active.TryGetValue(id, out var operation)) operation.Cancel(); }
                return;
            }
            if (row.Phase is not (ActivityPhase.Planned or ActivityPhase.Waiting or ActivityPhase.Review)) return;
            Finish(row, ActivityPhase.Cancelled, new("Cancelled in the calendar. No further runs of this plan are scheduled."));
            await db.SaveChangesAsync(token);
            Publish();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.CancelAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Yield();
            while (!stoppingToken.IsCancellationRequested)
            {
                try { await CheckDueAsync(stoppingToken); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    logger.LogWarning("Scheduler storage unavailable. No action will be replayed ({Reason}).", ex.GetType().Name);
                }
                await wake.WaitAsync(TimeSpan.FromSeconds(15), stoppingToken);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.ExecuteAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool recovered;
    public bool StorageUnavailable { get; private set; }

    internal async Task CheckDueAsync(CancellationToken token)
    {
        try
        {
            await dispatch.WaitAsync(token);
            try
            {
                await initialization.InitializeAsync(token);
                if (!recovered || StorageUnavailable || !uncertain.IsEmpty)
                {
                    await RecoverAsync(token);
                    if (StorageUnavailable)
                    {
                        openedUtc = DateTime.UtcNow;
                        StorageUnavailable = false;
                        Publish();
                    }
                }
                await DispatchAsync(null, null, null, token);
                await CheckDeliveriesAsync(token);
            }
            catch (Exception) when (!token.IsCancellationRequested)
            {
                if (!StorageUnavailable)
                {
                    StorageUnavailable = true;
                    Publish();
                }
                throw;
            }
            finally { dispatch.Release(); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.CheckDueAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task RecoverAsync(CancellationToken token)
    {
        try
        {
            await using var db = await database.CreateDbContextAsync(token);
            var ids = uncertain.Keys.ToArray();
            var rows = await db.ScheduledCouncilActivities
                .Where(x => x.Phase == ActivityPhase.Running ||
                            x.Phase == ActivityPhase.Planned && ids.Contains(x.Id))
                .ToListAsync(token);
            var changed = false;
            foreach (var row in rows.Where(x => !recovered || uncertain.ContainsKey(x.Id)))
            {
                changed = true;
                ScheduledOutcome? prior = null;
                try { if (row.ResultJson.Length > 0) prior = JsonSerializer.Deserialize<ScheduledOutcome>(row.ResultJson, json); }
                catch (JsonException) { logger.LogWarning("Interrupted activity {Id} has an unreadable receipt.", row.Id); }
                Finish(row, ActivityPhase.Interrupted, new(
                    "Outcome unknown. LocalGPT stopped or could not verify storage. Check existing outputs before starting another run.",
                    Run: row.Id, ReviewHash: prior?.ReviewHash, ApprovalNote: prior?.ApprovalNote));
            }
            await db.SaveChangesAsync(token);
            uncertain.Clear();
            recovered = true;
            if (changed) Publish();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.RecoverAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public async Task ApproveImportAsync(Guid id, Guid version, string selectionHash, string? approvalNote, CancellationToken token)
    {
        try
        {
            if (StorageUnavailable) throw new InvalidOperationException("Storage is unavailable.");
            if (!await dispatch.WaitAsync(0, token)) throw new InvalidOperationException("A scheduled job is running. Please review again when it finishes.");
            try { await DispatchAsync(id, version, selectionHash, token, approvalNote?.Trim()); }
            finally { dispatch.Release(); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.ApproveImportAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void Finish(ScheduledCouncilActivity row, ActivityPhase phase, ScheduledOutcome result)
    {
        try
        {
            row.Version = Guid.NewGuid();
            row.EndedUtc = DateTime.UtcNow;
            row.Phase = phase;
            row.ReadUtc = null;
            row.ResultJson = JsonSerializer.Serialize(result, json);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.Finish failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task ClaimAndVerifyAsync(LocalGptMemoryDbContext db, ScheduledCouncilActivity row, DateTime now, CancellationToken token)
    {
        try
        {
            // A connection or a rolled-back probe is insufficient. Commit the actual
            // occurrence before starting work and independently read its exact version.
            row.Phase = ActivityPhase.Running;
            row.StartedUtc = now;
            row.EndedUtc = null;
            row.Version = Guid.NewGuid();
            if (!uncertain.TryAdd(row.Id, 0)) throw new InvalidOperationException("Unresolved schedule claim.");
            if (await db.SaveChangesAsync(token) != 1) throw new InvalidOperationException("Schedule claim was not saved.");
            await using var witness = await database.CreateDbContextAsync(token);
            var claim = await witness.ScheduledCouncilActivities.AsNoTracking().SingleAsync(x => x.Id == row.Id, token);
            if (claim.Version != row.Version || claim.Phase != ActivityPhase.Running || claim.DueUtc != row.DueUtc ||
                claim.PlanJson != row.PlanJson || claim.ResultJson != row.ResultJson || claim.StartedUtc != row.StartedUtc || claim.SeriesId != row.SeriesId)
                throw new InvalidOperationException("The schedule claim could not be verified.");
            Publish();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.ClaimAndVerifyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ScheduledCouncilActivity?> NextDueAsync(LocalGptMemoryDbContext db, DateTime now, bool reportsOnly,
        CancellationToken token)
    {
        try
        {
            var due = db.ScheduledCouncilActivities.Where(x => x.Phase == ActivityPhase.Planned && x.DueUtc <= now)
                .OrderBy(x => x.DueUtc).ThenBy(x => x.Id);
            if (!reportsOnly) return await due.FirstOrDefaultAsync(token);
            foreach (var candidate in await due.ToListAsync(token))
            {
                try
                {
                    if (Read(candidate).Plan is { CouncilReview: false, Kind: ScheduledActivityKind.FolderReport or ScheduledActivityKind.BenchmarkReport })
                        return candidate;
                }
                catch (JsonException) { /* The normal dispatcher records unreadable plans as failed. */ }
            }
            return null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.NextDueAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<bool> AwaitingDecisionAsync(LocalGptMemoryDbContext db, Guid id, CancellationToken token)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var pending = scope.ServiceProvider.GetRequiredService<ILocalGptVocabularyService>().Get().DeferredPendingApproval;
            return await db.DeferredDxAiInvocations.AsNoTracking().AnyAsync(x => x.CouncilRunId == id && x.Status == pending, token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.AwaitingDecisionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string?> CouncilDecisionAsync(LocalGptMemoryDbContext db, Guid id, CancellationToken token)
    {
        try
        {
            var states = await db.DeferredDxAiInvocations.AsNoTracking().Where(x => x.CouncilRunId == id)
                .Select(x => x.Status).Distinct().ToListAsync(token);
            if (states.Count == 0) return null;
            await using var scope = scopes.CreateAsyncScope();
            var terms = scope.ServiceProvider.GetRequiredService<ILocalGptVocabularyService>().Get();
            return CouncilProblem(states.Contains(terms.DeferredDeclined), states.Contains(terms.DeferredFailed));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.CouncilDecisionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? CouncilProblem(bool declined, bool failed)
    {
        try
        {
            return declined ? "A Council request was declined. Check the session before retrying." :
        failed ? "A Council operation failed. Review the session and its outputs." : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.CouncilProblem failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ScheduledOutcome> ObserveCouncilAsync(Task<ScheduledOutcome> work, Guid id, CancellationToken token)
    {
        // Keep a single owner of the dispatcher. Only local report exports can run alongside the Council.
        // Each has an independent scope, committed claim and cancellation handle.
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(token);
        try
        {
            var pending = false;
            while (!work.IsCompleted && !token.IsCancellationRequested)
            {
                var tick = wake.WaitAsync(TimeSpan.FromSeconds(15), waiting.Token);
                if (await Task.WhenAny(work, tick) == work) break;
                await tick;
                if (work.IsCompleted) break;
                await using var witness = await database.CreateDbContextAsync(token);
                var current = await AwaitingDecisionAsync(witness, id, token);
                if (current != pending)
                {
                    pending = current;
                    Publish();
                }
                await DispatchAsync(null, null, null, token, reportsOnly: true);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            StorageUnavailable = true;
            logger.LogWarning("Calendar checks paused during a Council run ({Reason}).", ex.GetType().Name);
            Publish();
        }
        finally { waiting.Cancel(); }
        return await work;
    }

    private async Task DispatchAsync(Guid? approvalId, Guid? version, string? hash, CancellationToken token,
        string? approvalNote = null, bool reportsOnly = false)
    {
        try
        {
            await using var db = await database.CreateDbContextAsync(token);
            var now = DateTime.UtcNow;
            var row = approvalId == null
                ? await NextDueAsync(db, now, reportsOnly, token)
                : await db.ScheduledCouncilActivities.SingleAsync(x => x.Id == approvalId, token);
            if (row == null) return;
            ActivityEntry entry;
            try { entry = Read(row); }
            catch (JsonException)
            {
                Finish(row, ActivityPhase.Failed, new("The stored settings cannot be read. Create a fresh plan.", Failed: true));
                await db.SaveChangesAsync(token);
                Publish();
                return;
            }
            var plan = entry.Plan;
            if (approvalId != null && (row.Version != version || row.Phase != ActivityPhase.Review || plan.Kind != ScheduledActivityKind.KnowledgeSync
                || string.IsNullOrEmpty(hash) || entry.Result?.ReviewHash != hash))
                throw new InvalidOperationException("This review is no longer current. Reopen the event.");
            if (approvalId != null)
            {
                // The note is audit data only. The version and exact reviewed digest above authorize this action.
                row.ResultJson = JsonSerializer.Serialize(entry.Result! with { ApprovalNote = approvalNote }, json);
            }
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
            lock (sync) active.Add(row.Id, cancel);
            try
            {
                var missed = approvalId == null && row.DueUtc < openedUtc;
                if (!missed)
                    await ClaimAndVerifyAsync(db, row, now, token);

                ScheduledOutcome result;
                ActivityPhase end;
                try
                {
                    if (missed)
                    {
                        result = new("LocalGPT or its storage was unavailable at the scheduled time. Run now, reschedule or dismiss.");
                        end = ActivityPhase.Missed;
                    }
                    else
                    {
                        await using var scope = scopes.CreateAsyncScope();
                        var runner = scope.ServiceProvider.GetRequiredService<IScheduledActivityRunner>();
                        cancel.Token.ThrowIfCancellationRequested();
                        var work = approvalId == null ? runner.RunAsync(row.Id, plan, cancel.Token)
                            : runner.ImportReviewedAsync(row.Id, plan, hash!, cancel.Token);
                        var council = plan.Kind == ScheduledActivityKind.Council || plan.CouncilReview;
                        result = council ? await ObserveCouncilAsync(work, row.Id, token) : await work;
                        if (council && await CouncilDecisionAsync(db, row.Id, cancel.Token) is { } reason)
                            result = result with { Failed = true, NeedsReview = false, Warning = reason };
                        end = result.Failed ? ActivityPhase.Failed : result.NeedsReview ? ActivityPhase.Review :
                            result.Warning != null ? ActivityPhase.Warning : ActivityPhase.Completed;
                    }

                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested)
                {
                    end = token.IsCancellationRequested ? ActivityPhase.Interrupted : ActivityPhase.Cancelled;
                    result = new("Execution stopped. Check prior outputs before starting another run.", Run: row.Id);
                }
                catch (Exception ex)
                {
                    logger.LogWarning("Scheduled activity {Id} stopped ({Reason}).", row.Id, ex.GetType().Name);
                    end = ActivityPhase.Failed;
                    result = new(ex is ActivityUnavailableException ? ex.Message :
                        "The activity could not finish. Check the source, provider and permissions before retrying.", Run: row.Id, Failed: true);
                }

                if (approvalId != null) result = result with { ApprovalNote = approvalNote, ReviewHash = hash };
                await StoreAsync(db, row, plan, end, result);
                uncertain.TryRemove(row.Id, out _);
                Publish();
            }
            finally { lock (sync) active.Remove(row.Id); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.DispatchAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private async Task StoreAsync(LocalGptMemoryDbContext db, ScheduledCouncilActivity row, CouncilActivityPlan plan,
        ActivityPhase end, ScheduledOutcome result)
    {
        try
        {
            Finish(row, end, result);
            var missed = end == ActivityPhase.Missed;
            if (missed) row.StartedUtc = null;
            await using var tx = await db.Database.BeginTransactionAsync(CancellationToken.None);
            if (end is not (ActivityPhase.Review or ActivityPhase.Interrupted or ActivityPhase.Cancelled))
            {
                if (plan.AfterSeries == null && calendar.Next(plan, row.Position, row.EndedUtc!.Value) is { } next)
                    db.Add(New(plan, next.Utc, row.SeriesId, next.Position));
                if (plan.AfterSeries is { } parent)
                {
                    var future = await db.ScheduledCouncilActivities.AsNoTracking()
                        .Where(x => x.SeriesId == parent && (x.Phase == ActivityPhase.Planned || x.Phase == ActivityPhase.Waiting))
                        .OrderBy(x => x.DueUtc).FirstOrDefaultAsync();
                    if (future != null)
                        db.Add(New(plan with { TriggerId = null }, future.DueUtc, row.SeriesId, row.Position + 1));
                }
                if (end == ActivityPhase.Completed)
                {
                    var waiting = await db.ScheduledCouncilActivities.Where(x => x.Phase == ActivityPhase.Waiting).ToListAsync();
                    foreach (var child in waiting)
                    {
                        if (Read(child).Plan is not { } link || link.AfterSeries != row.SeriesId) continue;
                        child.PlanJson = JsonSerializer.Serialize(link with { TriggerId = row.Id }, json);
                        child.DueUtc = row.EndedUtc!.Value;
                        child.Phase = ActivityPhase.Planned;
                        child.Version = Guid.NewGuid();
                    }
                }
            }
            await db.SaveChangesAsync(CancellationToken.None);
            await tx.CommitAsync(CancellationToken.None);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.StoreAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task CheckDeliveriesAsync(CancellationToken token)
    {
        try
        {
            await using var db = await database.CreateDbContextAsync(token);
            var reviews = await db.ScheduledCouncilActivities.Where(x => x.Phase == ActivityPhase.Review)
                .OrderBy(x => x.DueUtc).ToListAsync(token);
            if (reviews.Count == 0) return;
            await using var scope = scopes.CreateAsyncScope();
            foreach (var row in reviews)
            {
                var entry = Read(row);
                if (entry.Result?.Operations is not { Count: > 0 } ids) continue;
                var vocabulary = scope.ServiceProvider.GetRequiredService<ILocalGptVocabularyService>().Get();
                var requests = await db.DeferredDxAiInvocations.AsNoTracking()
                    .Where(x => x.ConversationId == row.Id && ids.Contains(x.OperationId))
                    .Select(x => new { x.OperationId, x.Status, x.ResultStatus }).ToListAsync(token);
                var declined = requests.Any(x => x.Status == vocabulary.DeferredDeclined);
                var failed = declined || requests.Any(x => x.Status == vocabulary.DeferredFailed);
                var statuses = declined ? "Approval declined. Follow-ups are on hold. Check any other pending requests in Approvals." :
                    string.Join(", ", requests.Select(x => string.IsNullOrWhiteSpace(x.ResultStatus) ? x.Status : x.ResultStatus));
                if (!failed && entry.Plan.Kind == ScheduledActivityKind.Api)
                {
                    if (requests.Any(x => x.Status == vocabulary.DeferredCompletedElsewhere))
                    {
                        await StoreAsync(db, row, entry.Plan, ActivityPhase.Interrupted, entry.Result with
                        {
                            NeedsReview = false, Summary = "Another operation used the approval. Verify the outcome before scheduling more work."
                        });
                        Publish();
                        break;
                    }
                    if (!ids.All(id => requests.Any(x => x.OperationId == id && x.Status == vocabulary.DeferredCompleted))) continue;
                }
                else if (!failed)
                {
                    var spool = scope.ServiceProvider.GetRequiredService<IOneWireWorkSpooler>();
                    var outcome = deliveries.Check(entry, spool.GetSnapshot());
                    if (outcome == null) continue;
                    await StoreAsync(db, row, entry.Plan, outcome.Failed ? ActivityPhase.Failed :
                        outcome.Warning != null ? ActivityPhase.Warning : ActivityPhase.Completed,
                        outcome with { Operations = ids, Run = entry.Result.Run });
                    Publish();
                    break;
                }
                await StoreAsync(db, row, entry.Plan, failed ? ActivityPhase.Failed : ActivityPhase.Completed,
                    entry.Result with { NeedsReview = false, Failed = failed, Summary = statuses });
                Publish();
                break;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilActivityScheduler.CheckDeliveriesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

}

public sealed class ActivityUnavailableException(string message) : InvalidOperationException(message);
