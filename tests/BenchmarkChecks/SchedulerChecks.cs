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
internal sealed partial class SchedulerChecks
{
    private sealed class Initialization : IDatabaseInitializationService
    {
        public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class Vocabulary : ILocalGptVocabularyService
    {
        public LocalGptVocabularySnapshot Get() => new()
        {
            HumanStatusDeclined = "Rejected by operator", DeferredDeclined = "Declined", DeferredFailed = "Failed",
            DeferredCompleted = "Completed", DeferredCompletedElsewhere = "Consumed", DeferredPendingApproval = "Pending"
        };
    }

    private sealed class Probe : IScheduledActivityRunner
    {
        public List<Guid> Calls { get; } = [];
        public bool Fail { get; set; }
        public bool Warn { get; set; }
        public List<Guid> Imports { get; } = [];
        public Guid HoldCouncil { get; set; }
        public TaskCompletionSource Paused { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<ScheduledOutcome> Decision { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Exported { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<ScheduledOutcome> RunAsync(Guid id, CouncilActivityPlan plan, CancellationToken token)
        {
            Calls.Add(id);
            if (id == HoldCouncil)
            {
                Paused.TrySetResult();
                return Decision.Task.WaitAsync(token);
            }
            if (plan.Kind == ScheduledActivityKind.BenchmarkReport) Exported.TrySetResult();
            if (plan.Kind == ScheduledActivityKind.KnowledgeSync)
                return Task.FromResult(new ScheduledOutcome("Preview", NeedsReview: true, ReviewHash: new string('A', 64)));
            if (plan.Kind == ScheduledActivityKind.Api)
                return Task.FromResult(new ScheduledOutcome("Pending", NeedsReview: true, Operations: [id]));
            return Task.FromResult(new ScheduledOutcome("Fixture receipt", Failed: Fail, Warning: Warn ? "Review required" : null));
        }

        public Task ValidateAsync(CouncilActivityPlan plan, CancellationToken token) => Task.CompletedTask;
        public Task<ScheduledOutcome> ImportReviewedAsync(Guid id, CouncilActivityPlan plan, string selectionHash, CancellationToken token)
        {
            Imports.Add(id);
            return Task.FromResult(new ScheduledOutcome("Imported", Revision: selectionHash));
        }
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

    private void CheckMeetingQueue()
    {
        var queue = new LocalGPT.Components.Layout.MeetingPreviewQueue();
        ActivityEntry Example(Guid id, ActivityPhase phase, bool pending = false) =>
            new(new() { Id = id, Phase = phase }, new() { Kind = ScheduledActivityKind.Council },
                new("fixture", Run: id, Warning: pending ? "Pending" : null));
        var old = Example(Guid.NewGuid(), ActivityPhase.Completed);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var started = Example(first, ActivityPhase.Running);
        var ready = Example(second, ActivityPhase.Completed);
        queue.Observe([old, started]);
        Check(queue.Count == 0, "Opening the inbox announced historical results.");
        queue.Observe([old, started, ready]);
        Check(queue.NextAnnouncement()?.CouncilSessionId == second, "The first completion lost its run.");
        var waiting = Example(first, ActivityPhase.Running, true);
        queue.Observe([old, waiting, ready]);
        Check(queue.Count == 2 && queue.NextAnnouncement() == null && !queue.Dismiss(first),
            "An approval update overtook a visible result.");
        Check(queue.Dismiss(second) && !queue.Dismiss(second) && queue.NextAnnouncement()?.Caution == true,
            "The pending approval was skipped or dismissed by a stale click.");
        var failed = Example(first, ActivityPhase.Failed);
        queue.Observe([old, failed, ready]);
        Check(queue.Count == 1 && queue.NextAnnouncement()?.Error == true && queue.NextAnnouncement() == null,
            "A status change failed to update the visible occurrence exactly once.");
        queue.Observe([old, ready]);
        Check(queue.Current == null && queue.NextAnnouncement() == null, "A removed occurrence left a stale preview.");
        Console.WriteLine("PASS meeting queue, reverse completion, approval changes, stale clicks and dismissal");
    }

    internal async Task RunAsync()
    {
        CheckMeetingQueue();
        var urls = new Services.NavigationUrlService(NullLogger<Services.NavigationUrlService>.Instance);
        var conversation = Guid.NewGuid();
        var run = Guid.NewGuid();
        var link = urls.GetSidebarUrl(new Uri($"http://localhost/chat?rejoinConversationId={conversation}&rejoinCouncilRunId={run}&toggledSidebar=False&autoStartCouncilStarter=true"), true);
        Check(link == $"/chat?rejoinConversationId={conversation}&rejoinCouncilRunId={run}&toggledSidebar=True",
            "The sidebar must preserve both recovery identities without replaying a starter.");
        Check(urls.GetSidebarUrl(new Uri("http://localhost/chat?rejoinConversationId=invalid"), false) == "/chat?toggledSidebar=False",
            "Invalid chat recovery identity.");
        Console.WriteLine("PASS sidebar retains exact scheduler chat and Council IDs without replaying actions.");
        var temp = Directory.CreateTempSubdirectory("LocalGPT-calendar-");
        try
        {
            var token = CancellationToken.None;
            var db = new Storage(Path.Combine(temp.FullName, "calendar.db"));
            await using (var context = db.CreateDbContext()) await context.Database.EnsureCreatedAsync(token);
            await CheckMediaHistoryAsync(db, temp.FullName, token);
            var calls = new Probe();
            await using var container = new ServiceCollection().AddSingleton<IScheduledActivityRunner>(calls)
                .AddSingleton<ILocalGptVocabularyService, Vocabulary>().BuildServiceProvider();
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
            var approval = await reopened.ScheduleAsync(Plan("Approval") with { Kind = ScheduledActivityKind.Api }, null, null, token);
            var prerequisite = (await reopened.ListAsync(false, token)).Single(e => e.Item.Id == approval);
            var dependent = await reopened.ScheduleAsync(Plan("Held") with { AfterSeries = prerequisite.Item.SeriesId }, null, null, token);
            await reopened.CheckDueAsync(token);
            var decision = new DeferredDxAiInvocation { ApprovalRequestId = Guid.NewGuid(), ConversationId = approval, OperationId = approval };
            decision.RecordDecline(new Vocabulary().Get(), DateTime.UtcNow);
            await using (var witness = db.CreateDbContext())
            {
                witness.DeferredDxAiInvocations.Add(decision);
                await witness.SaveChangesAsync(token);
            }
            await reopened.CheckDueAsync(token);
            await reopened.CheckDueAsync(token);
            var stopped = (await reopened.ListAsync(true, token)).Single(e => e.Item.Id == approval);
            Check(stopped.Error && stopped.Item.Phase == ActivityPhase.Failed && stopped.Result?.Summary.Contains("declined") == true &&
                !calls.Calls.Contains(dependent) && calls.Calls.Count(x => x == approval) == 1, "Decline did not close the request safely.");
            Console.WriteLine("PASS declined local approval is red and holds the dependent activity");

            var import = await reopened.ScheduleAsync(Plan("Review") with { Kind = ScheduledActivityKind.KnowledgeSync }, null, null, token);
            await reopened.CheckDueAsync(token);
            var preview = (await reopened.ListAsync(true, token)).Single(e => e.Item.Id == import);
            var digest = preview.Result!.ReviewHash!;
            foreach (var (version, hash) in new[] { (Guid.NewGuid(), digest), (preview.Item.Version, new string('B', 64)) })
            {
                var invalid = false;
                try { await reopened.ApproveImportAsync(import, version, hash, "Fixture note", token); }
                catch (InvalidOperationException) { invalid = true; }
                Check(invalid && calls.Imports.Count == 0, "A stale approval imported content.");
            }
            db.Current = Fault.LostReceipt;
            try { await reopened.ApproveImportAsync(import, preview.Item.Version, digest, "Fixture note", token); }
            catch (IOException) { }
            finally { db.Current = Fault.None; }
            await reopened.CheckDueAsync(token);
            await reopened.CheckDueAsync(token);
            var interrupted = (await reopened.ListAsync(true, token)).Single(e => e.Item.Id == import);
            Check(calls.Imports.SequenceEqual([import]) && interrupted.Item.Phase == ActivityPhase.Interrupted &&
                interrupted.Result?.ReviewHash == digest && interrupted.Result.ApprovalNote == "Fixture note",
                "An interrupted import repeated or lost its approval scope.");
            Console.WriteLine("PASS stale approval rejection, durable note and no replay after receipt loss");

            var upcoming = history.Single(e => e.Item.SeriesId == missed.Item.SeriesId && e.Item.Phase == ActivityPhase.Planned);
            var revised = upcoming.Plan with { Start = DateTime.UtcNow.AddDays(1), Interval = 2 };
            await reopened.ScheduleAsync(revised, upcoming.Item.Id, upcoming.Item.Version, token);
            var stored = (await reopened.ListAsync(false, token)).Single(e => e.Item.Id == upcoming.Item.Id);
            var next = calendar.Next(stored.Plan, stored.Item.Position, stored.Item.DueUtc);
            Check(next?.Utc == stored.Item.DueUtc.AddHours(2) && next.Value.Position == upcoming.Item.Position + 1,
                "Editing the next recurrence skipped a slot or renumbered the series.");
            var downloads = new ScheduledReports(null!, null!, db, null!);
            Check(downloads.IsCouncilDownload("/__artifacts/council/my%20report.zip") &&
                !downloads.IsCouncilDownload("/__artifacts/council/%2e%2e%2freport.zip") &&
                !downloads.IsCouncilDownload("/__artifacts/council/%255csecret") &&
                !downloads.IsCouncilDownload("https://elsewhere.test/report.zip"), "Invalid download scope.");
            Console.WriteLine("PASS editing a running series and local Council download scope");
            var monthly = Plan("Month end") with { Start = new DateTime(2026, 1, 31), Repeat = ActivityRepeat.Monthly };
            Check(calendar.Next(monthly, 1, new DateTime(2026, 2, 28))?.Utc.Day == 31, "Month end drifted.");
            var spring = Plan("DST") with { Start = new DateTime(2026, 3, 29, 1, 30, 0), Zone = "Europe/Berlin", Repeat = ActivityRepeat.Hourly };
            Check(calendar.Next(spring, 0, calendar.ToUtc(spring.Start, spring.Zone))?.Position == 2, "Invalid local time dispatched.");
            Console.WriteLine("PASS success-only dependencies, month end and DST");

            calls.Warn = false;
            calls.HoldCouncil = await reopened.ScheduleAsync(Plan("Paused Council"), null, null, token);
            var held = (await reopened.ListAsync(false, token)).Single(e => e.Item.Id == calls.HoldCouncil);
            var signoff = new DeferredDxAiInvocation { ApprovalRequestId = Guid.NewGuid(), CouncilRunId = calls.HoldCouncil,
                OperationId = Guid.NewGuid(), Status = new Vocabulary().Get().DeferredPendingApproval };
            await using (var witness = db.CreateDbContext())
            {
                witness.DeferredDxAiInvocations.Add(signoff);
                await witness.SaveChangesAsync(token);
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var checking = reopened.CheckDueAsync(timeout.Token);
            await calls.Paused.Task.WaitAsync(timeout.Token);
            var waiting = (await reopened.ListAsync(true, token)).Single(e => e.Item.Id == calls.HoldCouncil);
            Check(waiting.Caution && waiting.Item.Phase == ActivityPhase.Running, "An active approval wait was hidden.");
            var blockedReport = await reopened.ScheduleAsync(Plan("Blocked report") with
                { Kind = ScheduledActivityKind.BenchmarkReport, AfterSeries = held.Item.SeriesId }, null, null, token);
            var export = await reopened.ScheduleAsync(Plan("Independent report") with { Kind = ScheduledActivityKind.BenchmarkReport }, null, null, token);
            await calls.Exported.Task.WaitAsync(timeout.Token);
            await using (var witness = db.CreateDbContext())
            {
                var decisionRow = await witness.DeferredDxAiInvocations.SingleAsync(x => x.Id == signoff.Id, token);
                decisionRow.RecordDecline(new Vocabulary().Get(), DateTime.UtcNow);
                await witness.SaveChangesAsync(token);
            }
            calls.Decision.SetResult(new("Fixture answer"));
            await checking;
            var checkedEntries = await reopened.ListAsync(true, token);
            Check(checkedEntries.Single(x => x.Item.Id == calls.HoldCouncil).Error &&
                checkedEntries.Single(x => x.Item.Id == export).Item.Phase == ActivityPhase.Completed &&
                !calls.Calls.Contains(blockedReport) && calls.Calls.Count(id => id == export) == 1,
                "A pending Council held an independent export or released dependent work after a decline.");
            Console.WriteLine("PASS pending Council stays yellow, independent export runs and a decline holds the dependent report");

            // Older builds stored the answer before the outcome of the associated approval was surfaced.
            var other = await reopened.ScheduleAsync(Plan("Earlier Council in the same conversation"), null, null, token);
            await reopened.CheckDueAsync(token);
            var completed = await reopened.ScheduleAsync(Plan("Original receipt"), null, null, token);
            await reopened.CheckDueAsync(token);
            var missing = await reopened.ScheduleAsync(Plan("Missing text") with { RequiredResponse = "Acceptance marker" }, null, null, token);
            await reopened.CheckDueAsync(token);
            calls.Warn = true;
            var cautioned = await reopened.ScheduleAsync(Plan("Original warning"), null, null, token);
            await reopened.CheckDueAsync(token);
            calls.Warn = false;
            var reviewed = await reopened.ScheduleAsync(Plan("Late Council decision"), null, null, token);
            await reopened.CheckDueAsync(token);
            var attempts = calls.Calls.Count;
            await using (var witness = db.CreateDbContext())
            {
                var originalReview = await witness.ScheduledCouncilActivities.SingleAsync(x => x.Id == reviewed, token);
                originalReview.Phase = ActivityPhase.Review;
                originalReview.ResultJson = System.Text.Json.JsonSerializer.Serialize(new ScheduledOutcome("Original review", other, reviewed, NeedsReview: true));
                var terms = new Vocabulary().Get();
                witness.DeferredDxAiInvocations.AddRange(
                    new() { CouncilRunId = reviewed, ConversationId = other, ApprovalRequestId = Guid.NewGuid(), Status = terms.DeferredFailed },
                    new() { CouncilRunId = completed, ConversationId = other, ApprovalRequestId = Guid.NewGuid(), Status = terms.DeferredDeclined },
                    new() { CouncilRunId = cautioned, ConversationId = other, ApprovalRequestId = Guid.NewGuid(), Status = terms.DeferredFailed });
                await witness.SaveChangesAsync(token);
            }
            using (var reader = Open())
            {
                var receipts = (await reader.ListAsync(false, token)).ToDictionary(x => x.Item.Id);
                Check(receipts[completed].Error && receipts[completed].Result is { Failed: true, Summary: "Fixture receipt" } declined &&
                    declined.Warning?.Contains("declined") == true, "The historical decline was not visible beside the original answer.");
                Check(receipts[cautioned].Error && receipts[cautioned].Result?.Warning?.Contains("operation failed") == true,
                    "An earlier caution masked the failed operation.");
                Check(receipts[missing].Error && receipts[missing].Result?.Summary.Contains("Required text missing") == true,
                    "A missing required answer was not marked as failed.");
                Check(receipts[reviewed].Error && receipts[reviewed].Result is { Failed: true, NeedsReview: false, Summary: "Original review" } late
                    && late.Conversation == other, "A failed Council operation was still shown as waiting for review.");
                await reader.MarkReadAsync(reviewed, token);
                Check(!(await reader.ListAsync(true, token)).Any(x => x.Item.Id == reviewed), "A failed review could not be marked read.");
                Check(receipts[other].Item.Phase == ActivityPhase.Completed, "A decision leaked to another run sharing the chat.");
            }
            await using (var witness = db.CreateDbContext())
            {
                var original = await witness.ScheduledCouncilActivities.AsNoTracking().SingleAsync(x => x.Id == completed, token);
                Check(original.Phase == ActivityPhase.Completed && !original.ResultJson.Contains("declined") &&
                    await witness.ScheduledCouncilActivities.AnyAsync(x => x.Id == cautioned && x.Phase == ActivityPhase.Warning, token) &&
                    calls.Calls.Count == attempts, "Reading decision history rewrote a receipt or dispatched work.");
            }
            Console.WriteLine("PASS prior Council declines, failed approvals and missing required answers are red without rewriting or replay");

            var assessment = new ScheduledAnswerReview();
            Check(assessment.Assess(Plan("English"), new("I&#39;m sorry, but I can&#39;t assist with that.")).Warning != null &&
                assessment.Assess(Plan("German"), new("Es tut mir leid, aber ich kann dabei nicht helfen.")).Warning != null,
                "The model refusal was not flagged.");
            Check(assessment.Assess(Plan("Report"), new("Sample quote: I cannot assist.")).Warning == null,
                "A quotation in a report was flagged.");
            Check(assessment.Assess(Plan("Expected") with { RequiredResponse = "complete" }, new("Waiting")).Failed,
                "An unmet result check should be red.");
            var filePlan = Plan("Source project") with { Kind = ScheduledActivityKind.Council, GenerateArtifacts = true };
            Check(assessment.Assess(filePlan, new("The project is done.")).Warning != null &&
                assessment.Assess(filePlan, new("Here is the draft.", Files: [new("site.zip", "/__artifacts/council/site.zip")])).Warning == null,
                "A chat claim was mistaken for a delivered file.");
            Console.WriteLine("PASS refusal warnings, quoted text, required answers and missing requested files");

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

            var inspect = review with { Plan = review.Plan with { Kind = ScheduledActivityKind.Organic, CapabilityKey = "publisher.browser.view.inspect" } };
            var browser = Document("view");
            var tabId = Guid.NewGuid();
            var requestId = Guid.NewGuid();
            browser.Request.WorkOrderKey = $"calendar-{job:N}";
            browser.CapabilityKey = inspect.Plan.CapabilityKey;
            browser.ResultJson = System.Text.Json.JsonSerializer.Serialize(new { id = requestId, tabId, status = "Pending" });
            var accepted = delivery.Check(inspect, [browser]);
            Check(accepted is { Warning: not null, BrowserCheck: not null }, "Queued inspection was passed as a successful test.");
            var endpoint = new ScheduledEndpoint("fixture", "Studio", "publisher.input.result", "Result", "revision", "", "{}");
            var checkPlan = delivery.PrepareCheck(inspect with { Result = accepted }, [endpoint])!;
            var resultCheck = new ActivityEntry(new() { Id = job, Phase = ActivityPhase.Completed }, checkPlan, null);
            browser.CapabilityKey = checkPlan.CapabilityKey;
            browser.ResultJson = System.Text.Json.JsonSerializer.Serialize(new
                { id = requestId, tabId = Guid.NewGuid(), result = "wrong view", status = "Completed", readyForNextHeartbeat = true });
            Check(delivery.Check(resultCheck, [browser]) is { Failed: true } && delivery.GetBrowserPreview(resultCheck, [browser]) == null,
                "Accepted an unrelated browser tab.");
            browser.ResultJson = System.Text.Json.JsonSerializer.Serialize(new
                { id = requestId, tabId, result = "visible heading", status = "Completed", readyForNextHeartbeat = true });
            Check(delivery.Check(resultCheck, [browser]) is { Failed: false, Warning: null } &&
                delivery.GetBrowserPreview(resultCheck, [browser]) == "visible heading", "Lost the matching view result.");
            Console.WriteLine("PASS queued browser command, mismatched tab and completed view (synthetic receipts)");
        }
        finally { temp.Delete(true); }
    }
}
