using System.Diagnostics;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;

// The host creates new contexts for every service call. Observe just this fixture's EF provider,
// database and Council. Never install triggers or modify the application's service registrations.
internal sealed class HandoffSaveFailure : IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly string database;
    private readonly Guid run;
    private readonly string phase;
    private readonly IDisposable subscription;
    private int hits;
    internal DeferredDxAiInvocation? InterruptedWorkbook { get; private set; }
    private volatile bool disposed;

    public HandoffSaveFailure(LocalGptMemoryDbContext db, Guid run, string phase)
    {
        database = db.Database.GetDbConnection().DataSource;
        this.run = run;
        this.phase = phase;
        var listener = (DiagnosticListener)db.GetService<DiagnosticSource>();
        subscription = listener.Subscribe(this, name => name == CoreEventId.ContextInitialized.Name);
    }

    public void OnNext(KeyValuePair<string, object?> entry)
    {
        if (entry.Value is ContextInitializedEventData { Context: LocalGptMemoryDbContext context })
            context.SavingChanges += InspectChanges;
    }

    private void InspectChanges(object? sender, SavingChangesEventArgs args)
    {
        var context = (LocalGptMemoryDbContext)sender!;
        if (disposed || context.Database.GetDbConnection().DataSource != database) return;
        var matches = phase switch
        {
            "--workbook-order-interrupt" => CaptureWorkbook(context),
            "--handoff-review" => context.ChangeTracker.Entries<HumanCollaborationRequest>().Any(e =>
                e.State == EntityState.Added && e.Entity.CouncilRunId == run &&
                e.Entity.OperationKey == "dxai.function.codegen.review.execute"),
            "--handoff-card" => context.ChangeTracker.Entries<DeferredDxAiInvocation>().Any(e =>
                e.State == EntityState.Added && e.Entity.CouncilRunId == run && e.Entity.FunctionName == "codegen.review.execute"),
            "--handoff-abort-action" => context.ChangeTracker.Entries<DeferredDxAiInvocation>().Any(e =>
                e.State == EntityState.Modified && e.Entity.CouncilRunId == run && e.Property(x => x.Status).IsModified),
            "--handoff-abort-feedback" => context.ChangeTracker.Entries<HumanCollaborationRequest>().Any(e =>
                e.State == EntityState.Added && e.Entity.CouncilRunId == run && e.Entity.OperationKey == "human.decline.feedback"),
            _ => false
        };
        if (!matches) return;
        // Fail before saving the decision, then in a separate process after all changes have
        // reached SQLite but before commit. Only the latter should require a transaction rollback.
        if (phase == "--handoff-abort-feedback")
        {
            if (context.Database.CurrentTransaction is null)
                throw new InvalidOperationException("The decision must own a transaction.");
            context.SavedChanges += (_, _) => Interrupt();
        }
        else Interrupt();
    }

    private bool CaptureWorkbook(LocalGptMemoryDbContext context)
    {
        var row = context.ChangeTracker.Entries<DeferredDxAiInvocation>().SingleOrDefault(e =>
            e.State == EntityState.Added && e.Entity.CouncilRunId == run && e.Entity.FunctionName == "organic.plugin.invoke");
        if (row is null) return false;
        // A later audit write uses its own context. Keep the original interrupted row.
        InterruptedWorkbook = row.Entity;
        return true;
    }

    private void Interrupt()
    {
        if (disposed) return;
        Interlocked.Increment(ref hits);
        throw new DbUpdateException("Injected failure while saving a test review.");
    }

    public void Verify(int expected)
    {
        if (hits != expected) throw new InvalidDataException($"Expected {expected} interrupted saves, observed {hits}.");
    }

    public void OnCompleted() { }
    public void OnError(Exception error) => throw new InvalidOperationException("EF observation failed.", error);
    public void Dispose()
    {
        disposed = true;
        subscription.Dispose();
    }
}
