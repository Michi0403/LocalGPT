using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    private sealed class InspectionLedger(GoalExecutionCheckpoint snapshot) : IGoalExecutionLedgerService
    {
        public Task<IDisposable> AcquireAsync(Guid goalId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IDisposable>(new MemoryStream());

        public Task<GoalExecutionCheckpoint?> LoadAsync(Guid goalId, CancellationToken cancellationToken = default) =>
            Task.FromResult<GoalExecutionCheckpoint?>(snapshot);

        public Task SaveAsync(GoalExecutionCheckpoint checkpoint, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Inspection attempted to modify the checkpoint.");
    }

    private async Task CheckStoredWorkbookEvidenceAsync(IServiceProvider services,
        IDbContextFactory<LocalGptMemoryDbContext> factory, Guid goal, Guid deferred, CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var ledger = provider.GetRequiredService<IGoalExecutionLedgerService>();
        var original = JsonSerializer.SerializeToUtf8Bytes(await ledger.LoadAsync(goal, token));
        var inspector = provider.GetRequiredService<IGoalExecutionService>();
        var expected = await inspector.GetWorkbookEvidenceAsync(goal, token);
        Require(expected is { OriginalBalancesMatched: false, CorrectedCellCount: 3 }, "revised workbook missing");
        Require(await inspector.GetWorkbookEvidenceAsync(Guid.NewGuid(), token) is null, "unknown goal matched");
        try
        {
            await inspector.GetWorkbookEvidenceAsync(goal, new CancellationToken(true));
            throw new InvalidOperationException("Cancelled inspection completed.");
        }
        catch (OperationCanceledException) { }

        async Task InspectCopy(string scenario, Action<GoalExecutionCheckpoint, GoalExecutionStepReceipt, GoalExecutionEvidence>? alter)
        {
            var copy = JsonSerializer.Deserialize<GoalExecutionCheckpoint>(original)!;
            var step = copy.Receipts.Single();
            alter?.Invoke(copy, step, step.Evidence.Single(e => e.WorkbookExecution is not null));
            var reader = ActivatorUtilities.CreateInstance<GoalExecutionService>(provider, new InspectionLedger(copy));
            var evidence = await reader.GetWorkbookEvidenceAsync(goal, token);
            Require(evidence == (alter is null ? expected : null), $"incorrect inspection for {scenario}");
        }

        await InspectCopy("unchanged copy", null);
        await InspectCopy("pending", (c, _, _) => c.State = GoalExecutionState.NeedsVerification);
        await InspectCopy("missing consent", (c, _, _) => c.PeerMemoryPreferencesCaptured = false);
        await InspectCopy("declined consent", (c, _, _) => c.SaveToMemory = false);
        await InspectCopy("another peer", (c, _, _) => c.RequestingPeerId = "other");
        await InspectCopy("another project", (_, s, _) => s.ProjectId = Guid.NewGuid());
        await InspectCopy("another author", (_, s, _) => s.CouncilRunId = Guid.NewGuid());
        await InspectCopy("changed answer", (_, s, _) => s.Answer += " ");
        await InspectCopy("duplicate outcome", (_, s, e) => s.Evidence.Add(e));
        await InspectCopy("superseded step", (c, s, _) => c.Receipts.Add(new() { StepKey = s.StepKey, CouncilRunId = Guid.NewGuid() }));
        await InspectCopy("changed dispatch", (_, _, e) =>
            e.DeliveryDispatch = e.DeliveryDispatch! with { WorkItemId = Guid.NewGuid() });
        await InspectCopy("changed destination", (_, _, e) =>
            e.WorkbookExecution = e.WorkbookExecution! with { ObjectId = Guid.NewGuid() });
        await InspectCopy("changed bytes", (_, _, e) =>
            e.WorkbookExecution = e.WorkbookExecution! with { FileSha256 = new string('A', 64) });
        await InspectCopy("changed limit", (_, _, e) =>
            e.WorkbookExecution = e.WorkbookExecution! with { Decision = e.WorkbookExecution.Decision with { AttemptLimit = 2 } });
        await InspectCopy("unattributed attempt", (_, _, e) =>
            e.WorkbookExecution = e.WorkbookExecution! with { Attempt = e.WorkbookExecution.Attempt with { CouncilRunId = null } });
        await InspectCopy("changed correction", (_, s, _) =>
            s.Evidence.Single(e => e.Kind == "WorkbookBalanceRevision").BalanceCheck!.ChangedCells[0] = "X99");

        // The paired harness uses a disposable, isolated profile. Restore each fixture row before the next check.
        await using var db = await factory.CreateDbContextAsync(token);
        var invocation = await db.DeferredDxAiInvocations.SingleAsync(i => i.Id == deferred, token);
        var rows = await db.CouncilLearningEvidence.Where(e => e.RunId == expected!.CouncilRunId).ToListAsync(token);
        var effect = rows.Single(e => e.EvidenceKind == "BusinessEffect");
        var balance = rows.Single(e => e.Evaluator == "acorn.workbook.balance-v1");
        var consent = rows.Single(e => e.EvidenceKind == "RunConsent");

        async Task CheckRow<T>(string scenario, T row, Action<T> alter) where T : class
        {
            var previous = db.Entry(row).CurrentValues.Clone();
            try
            {
                alter(row);
                await db.SaveChangesAsync(token);
                Require(await inspector.GetWorkbookEvidenceAsync(goal, token) is null, $"inspection accepted {scenario}");
            }
            finally
            {
                db.Entry(row).CurrentValues.SetValues(previous);
                await db.SaveChangesAsync(CancellationToken.None);
            }
            Require(await inspector.GetWorkbookEvidenceAsync(goal, token) == expected, $"recovery failed after {scenario}");
        }

        await CheckRow("wrong operation", invocation, i => i.OperationId = Guid.NewGuid());
        await CheckRow("missing approval", invocation, i => i.ApprovalRequestId = Guid.Empty);
        await CheckRow("changed payload", invocation, i =>
        {
            var parameters = JsonNode.Parse(i.ParametersJson)!;
            parameters["payload"]!["title"] = "Different title";
            i.ParametersJson = parameters.ToJsonString();
        });
        await CheckRow("lost consent", consent, row => row.EvidenceKind = "Unknown");
        await CheckRow("wrong delivery", effect, row => row.SourceSha256 = new string('B', 64));
        await CheckRow("graded delivery", effect, row => row.Passed = true);
        await CheckRow("personal delivery", effect, row => row.RouteKey = balance.RouteKey);
        await CheckRow("changed original grade", balance, row => row.Passed = true);
        await CheckRow("another candidate", balance, row => row.CandidateId = new string('C', 64));
        await CheckRow("changed movements", balance, row => row.RelatedSourceSha256 = new string('D', 64));

        var after = JsonSerializer.SerializeToUtf8Bytes(await ledger.LoadAsync(goal, token));
        Require(original.SequenceEqual(after),
            "evidence inspection changed the stored checkpoint");
        Console.WriteLine("Passed read-only workbook inspection, cancellation and rejection of unrelated or altered evidence.");
    }
}
