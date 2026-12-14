using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

// Counts only. Opening a profile must not start a hosted service, reconcile evidence or read journal payloads.
internal sealed record LearningInventory(long Consent, long Sources, long GuestPlans, long GuestVerdicts,
    long Proposals, long TypedCells, long Balances, long ReceiverEffects, long Policies, long Trials)
{
    internal static async Task<LearningInventory> ReadAsync(LocalGptMemoryDbContext db, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        await db.Database.OpenConnectionAsync(token);
        await using var snapshot = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: true);
        await using var read = await db.Database.UseTransactionAsync(snapshot, token);
        var evidence = db.CouncilLearningEvidence.AsNoTracking();
        var journal = db.NutsNeuralRecords.AsNoTracking();
        var scored = evidence.Where(x => x.Passed.HasValue && x.ModelRevision != "" && x.RouteKey != "");
        Task<long> WorkbookCount(string evaluator) => scored.LongCountAsync(x =>
            x.EvidenceKind == "StructuredResponse" && x.Evaluator == evaluator && x.EvaluatorRevision == "1", token);
        return new(
            await evidence.LongCountAsync(x => x.EvidenceKind == "RunConsent" && x.Evaluator == "council.ordinary-run" &&
                x.EvaluatorRevision == "1" && !x.Passed.HasValue, token),
            await evidence.LongCountAsync(x => x.EvidenceKind == "CommittedSource" && x.Evaluator == "council.source.commit", token),
            await journal.LongCountAsync(x => x.Kind == "guest-training-plan", token),
            await scored.LongCountAsync(x => x.EvidenceKind == "GuestVerdict" && x.Evaluator == "council.guest.stdout" &&
                x.EvaluatorRevision == SessionSandboxRunSnapshot.StdoutEvaluatorRevision, token),
            await WorkbookCount("acorn.workbook.proposal-envelope"), await WorkbookCount("acorn.workbook.typed-cells"),
            await WorkbookCount("acorn.workbook.balance-v1"),
            await evidence.LongCountAsync(x => x.EvidenceKind == "BusinessEffect" && x.Evaluator == "publisher.workbook.readback-v2" &&
                x.EvaluatorRevision == "1" && !x.Passed.HasValue, token),
            await journal.LongCountAsync(x => x.Kind == "policy", token),
            await journal.LongCountAsync(x => x.Kind == "trial", token));
    }
}
