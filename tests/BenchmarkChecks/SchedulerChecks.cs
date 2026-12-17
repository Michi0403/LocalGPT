using LocalGPT.BusinessObjects;
using LocalGPT.WireProtocol;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services.Council;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace LocalGPT.Validation;

/// <summary>Drive the production dispatch loop one tick at a time against disposable on-disk SQLite files.</summary>
internal sealed class SchedulerChecks
{
    private sealed class Initialization : IDatabaseInitializationService
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Probe : IScheduledActivityRunner
    {
        public List<Guid> Calls { get; } = [];
        public bool Fail { get; set; }
        public bool Warn { get; set; }
        public Task<ScheduledOutcome> RunAsync(Guid id, CouncilActivityPlan plan, CancellationToken token)
        {
            Calls.Add(id);
            return Task.FromResult(new ScheduledOutcome("Fixture receipt", Failed: Fail, Warning: Warn ? "Review required" : null));
        }

        public Task ValidateAsync(CouncilActivityPlan plan, CancellationToken token) => Task.CompletedTask;
        public Task<ScheduledOutcome> ImportReviewedAsync(Guid id, CouncilActivityPlan plan, string selectionHash, CancellationToken token)
            => throw new InvalidOperationException();
        public IReadOnlyList<DxaichatFunctionInfo> Functions() => [];
        public IReadOnlyList<ScheduledEndpoint> Endpoints() => [];
    }

    private enum Fault { None, ReadOnly, SuppressClaim, LostReceipt }

    private sealed class Storage(string file) : SaveChangesInterceptor, IDbContextFactory<LocalGptMemoryDbContext>
    {
        public Fault Current { get; set; }
        public LocalGptMemoryDbContext CreateDbContext()
        {
            var connection = new SqliteConnectionStringBuilder
            {
                DataSource = file, Pooling = false,
                Mode = Current == Fault.ReadOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate
            };
            return new(new DbContextOptionsBuilder<LocalGptMemoryDbContext>()
                .UseSqlite(connection.ToString()).AddInterceptors(this).Options);
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var changes = eventData.Context!.ChangeTracker.Entries<ScheduledCouncilActivity>().Where(x => x.State == EntityState.Modified);
            if (Current == Fault.SuppressClaim && changes.Any(x => x.Entity.Phase == ActivityPhase.Running))
                return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
            if (Current == Fault.LostReceipt && changes.Any(x => x.Entity.Phase == ActivityPhase.Completed))
                throw new IOException("Simulated storage loss after execution.");
            return ValueTask.FromResult(result);
        }
    }

    private void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    // Independent readback for a reviewed, single-document scheduler fixture. Never initialize or migrate this database.
    internal async Task VerifyImportAsync(string file, string selection, string document, int count, string tag)
    {
        Check(count > 0 && selection.Length == 64 && selection.All(Uri.IsHexDigit), "Invalid review arguments.");
        var storage = new Storage(file) { Current = Fault.ReadOnly };
        await using var db = storage.CreateDbContext();
        var activity = await db.ScheduledCouncilActivities.AsNoTracking()
            .SingleAsync(row => row.Phase == ActivityPhase.Completed && row.ResultJson.Contains(selection));
        var receipt = System.Text.Json.JsonSerializer.Deserialize<ScheduledOutcome>(activity.ResultJson);
        Check(receipt?.ReviewHash == selection && !string.IsNullOrWhiteSpace(receipt.ApprovalNote) &&
            !receipt.Failed && !receipt.NeedsReview, "The approved import receipt was incomplete.");
        var bytes = await File.ReadAllBytesAsync(document);
        var sourceHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        var passages = await db.CouncilKnowledgeEntries.AsNoTracking()
            .Where(x => x.Scope == CouncilKnowledgeEntry.PassageScope && x.SourceHash == sourceHash)
            .Select(x => new { x.Id, x.Tags, x.VerificationStatus, x.ReviewStatus, x.IsUserApproved, x.Content })
            .ToListAsync();
        Check(passages.Count == count && passages.Select(x => x.Id).Distinct().Count() == count, "Unexpected passage count.");
        var source = System.Text.Encoding.UTF8.GetString(bytes);
        Check(passages.All(x => x.Tags.Split(';', StringSplitOptions.TrimEntries).Contains(tag) &&
            !x.IsUserApproved && x.VerificationStatus == "SourceBacked" && x.ReviewStatus == "NeedsUserReview" &&
            x.Content.Length > 0 && source.Contains(x.Content, StringComparison.Ordinal)), "Passage, label or review state mismatch.");
        Console.WriteLine($"PASS approved import receipt and {count} distinct, labeled, source-backed passages pending editorial review.");
    }

    internal async Task RunAsync()
    {
        var temp = Directory.CreateTempSubdirectory("LocalGPT-calendar-");
        try
        {
            var token = CancellationToken.None;
            var db = new Storage(Path.Combine(temp.FullName, "calendar.db"));
            await using (var context = db.CreateDbContext()) await context.Database.EnsureCreatedAsync(token);
            var calls = new Probe();
            await using var container = new ServiceCollection().AddSingleton<IScheduledActivityRunner>(calls).BuildServiceProvider();
            var calendar = new ActivityCalendar();
            CouncilActivityScheduler Open() => new(db, new Initialization(), container.GetRequiredService<IServiceScopeFactory>(),
                calendar, new ScheduledDeliveryCheck(), new ScheduledAnswerReview(), NullLogger<CouncilActivityScheduler>.Instance);
            CouncilActivityPlan Plan(string title) => new() { Title = title, Zone = "UTC", Start = DateTime.UtcNow };
            using var scheduler = Open();
            await scheduler.CheckDueAsync(token);
            foreach (var fault in new[] { Fault.ReadOnly, Fault.SuppressClaim, Fault.LostReceipt })
            {
                var id = await scheduler.ScheduleAsync(Plan(fault.ToString()), null, null, token);
                var count = calls.Calls.Count;
                db.Current = fault;
                var blocked = false;
                try { await scheduler.CheckDueAsync(token); }
                catch (DbUpdateException e) when (fault == Fault.ReadOnly && e.InnerException is SqliteException { SqliteErrorCode: 8 }) { blocked = true; }
                catch (InvalidOperationException e) when (fault == Fault.SuppressClaim && e.Message.Contains("verified", StringComparison.Ordinal)) { blocked = true; }
                catch (IOException) when (fault == Fault.LostReceipt) { blocked = true; }
                Check(blocked && scheduler.StorageUnavailable, "A database fault did not pause dispatch.");
                var expected = count + (fault == Fault.LostReceipt ? 1 : 0);
                Check(calls.Calls.Count == expected, "The runner bypassed its durable claim.");
                db.Current = Fault.None;
                await scheduler.CheckDueAsync(token);
                await scheduler.CheckDueAsync(token);
                var saved = (await scheduler.ListAsync(true, token)).Single(e => e.Item.Id == id);
                Check(saved.Item.Phase == ActivityPhase.Interrupted && calls.Calls.Count == expected, "An uncertain occurrence was replayed.");
                Console.WriteLine($"PASS {fault} · {expected - count} executions, no replay");
            }

            var offline = await scheduler.ScheduleAsync(Plan("Offline") with { Start = DateTime.UtcNow.AddSeconds(-5), Repeat = ActivityRepeat.Hourly }, null, null, token);
            using var reopened = Open();
            var before = calls.Calls.Count;
            await reopened.CheckDueAsync(token);
            await reopened.CheckDueAsync(token);
            var history = await reopened.ListAsync(true, token);
            var missed = history.Single(e => e.Item.Id == offline);
            Check(missed.Item.Phase == ActivityPhase.Missed && missed.Item.StartedUtc == null && calls.Calls.Count == before, "An offline occurrence ran.");
            Check(history.Count(e => e.Item.SeriesId == missed.Item.SeriesId && e.Item.Phase == ActivityPhase.Planned && e.Item.DueUtc > DateTime.UtcNow) == 1, "The next regular slot was lost.");
            await reopened.MarkReadAsync(offline, token);
            Check(!(await reopened.ListAsync(true, token)).Any(e => e.Item.Id == offline) &&
                (await reopened.ListAsync(false, token)).Any(e => e.Item.Id == offline), "Dismissing an alert lost history.");
            Console.WriteLine("PASS restart, missed start, preserved future recurrence and read history");

            foreach (var verdict in new[] { ActivityPhase.Completed, ActivityPhase.Failed, ActivityPhase.Warning })
            {
                calls.Fail = verdict == ActivityPhase.Failed;
                calls.Warn = verdict == ActivityPhase.Warning;
                var fail = verdict != ActivityPhase.Completed;
                var parent = await reopened.ScheduleAsync(Plan("Parent"), null, null, token);
                var series = (await reopened.ListAsync(false, token)).Single(e => e.Item.Id == parent).Item.SeriesId;
                var child = await reopened.ScheduleAsync(Plan("Child") with { AfterSeries = series }, null, null, token);
                await reopened.CheckDueAsync(token);
                await reopened.CheckDueAsync(token);
                var result = (await reopened.ListAsync(false, token)).Single(e => e.Item.Id == child);
                Check(calls.Calls.Count(x => x == parent) == 1 && calls.Calls.Count(x => x == child) == (fail ? 0 : 1), "Dependency dispatched out of order.");
                var parentReceipt = (await reopened.ListAsync(true, token)).Single(e => e.Item.Id == parent);
                Check(parentReceipt.Item.Phase == verdict && parentReceipt.Caution == calls.Warn && parentReceipt.Error == calls.Fail,
                    "The calendar severity did not match the stored outcome.");
                if (!fail) Check(result.Plan.TriggerId == parent, "Child receipt detached from its predecessor.");
            }
            var monthly = Plan("Month end") with { Start = new DateTime(2026, 1, 31), Repeat = ActivityRepeat.Monthly };
            Check(calendar.Next(monthly, 1, new DateTime(2026, 2, 28))?.Utc.Day == 31, "Month end drifted.");
            var spring = Plan("DST") with { Start = new DateTime(2026, 3, 29, 1, 30, 0), Zone = "Europe/Berlin", Repeat = ActivityRepeat.Hourly };
            Check(calendar.Next(spring, 0, calendar.ToUtc(spring.Start, spring.Zone))?.Position == 2, "Invalid local time dispatched.");
            Console.WriteLine("PASS success-only dependencies, month end and DST");

            var assessment = new ScheduledAnswerReview();
            Check(assessment.Assess(Plan("English"), new("I&#39;m sorry, but I can&#39;t assist with that.")).Warning != null &&
                assessment.Assess(Plan("German"), new("Es tut mir leid, aber ich kann dabei nicht helfen.")).Warning != null,
                "The model refusal was not flagged.");
            Check(assessment.Assess(Plan("Report"), new("Sample quote: I cannot assist.")).Warning == null,
                "A quotation in a report was flagged.");
            Check(assessment.Assess(Plan("Expected") with { RequiredResponse = "complete" }, new("Waiting")).Failed,
                "An unmet result check should be red.");
            Console.WriteLine("PASS refusal warnings, quoted text and required answers");

            var delivery = new ScheduledDeliveryCheck();
            var job = Guid.NewGuid();
            var review = new ActivityEntry(new() { Id = job }, new()
            {
                Kind = ScheduledActivityKind.PublisherReport, PeerId = "fixture", CapabilityKey = "publisher.document.create"
            }, null);
            OneWireWorkItem Document(string kind) => new()
            {
                DocumentConversationId = job, DocumentKind = kind, DocumentBytes = [1], Status = OneWireWorkStatus.Completed,
                CapabilityKey = review.Plan.CapabilityKey, Request = new() { TargetPeerId = "fixture", WorkOrderKey = $"calendar-{job:N}-{kind}" }
            };
            var story = Document("text");
            var pdf = Document("pdf");
            Check(delivery.Check(review, [story]) == null, "A single file completed a two-document job.");
            pdf.DocumentConversationId = Guid.NewGuid();
            Check(delivery.Check(review, [story, pdf]) == null, "Unrelated PDF completed the job.");
            pdf.DocumentConversationId = job;
            pdf.DocumentBytes = null;
            Check(delivery.Check(review, [story, pdf]) == null, "Empty PDF completed the job.");
            pdf.DocumentBytes = [1];
            Check(delivery.Check(review, [story, pdf]) is { Failed: false }, "Matching delivery receipts were ignored.");
            pdf.Status = OneWireWorkStatus.Declined;
            Check(delivery.Check(review, [story, pdf]) is { Failed: true }, "Declined PDF reported success.");
            Console.WriteLine("PASS paired Story/PDF delivery correlation and decline handling (synthetic receipts)");
        }
        finally { temp.Delete(true); }
    }
}
