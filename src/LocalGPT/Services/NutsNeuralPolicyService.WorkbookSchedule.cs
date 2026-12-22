using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Services.NutsComparison;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Assigns workbook attempts to available schedule slots.</summary>
public sealed partial class NutsNeuralPolicyService
{
    private sealed record WorkbookSlot(int Position, string Family, int Repetition, string Strategy, string PolicySha256);

    private async Task<object> InspectWorkbookScheduleAsync(LocalGptMemoryDbContext db, NutsPolicyScope scope,
        Guid trialId, int page, CancellationToken token)
    {
        try
        {
            // Check the original approval, candidate and later observations in one read snapshot.
            await db.Database.OpenConnectionAsync(token).ConfigureAwait(false);
            await using var snapshot = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: true);
            await using var read = await db.Database.UseTransactionAsync(snapshot, token).ConfigureAwait(false);
            var history = WorkbookReservations(db, token);
            var reservation = history.SingleOrDefault(x => x.Request.TrialId == trialId && x.Request.Check.Scope == scope)
                ?? throw new InvalidOperationException("The selected workbook reservation does not exist in this scope.");
            var request = reservation.Request;
            var comparison = request.Check.Comparison!;
            // Exclude only the verified reservation itself. New proposals still check the entire history.
            var others = history.Where(x => x.Operation != reservation.Operation).SelectMany(x => x.Request.Check.Families);
            var screening = await ScreenWorkbookAsync(db, request.Check, null, request, token, others).ConfigureAwait(false);
            var finding = screening.Finding;
            var slots = new List<WorkbookSlot>();
            var planned = request.Check.Families.Count * comparison.Repetitions * 3;
            string? conditions = null;
            if (screening.ComparisonPlan is { } current)
            {
                finding = "PlanChanged";
                if (EqualDigest(current.Sha256, request.PlanSha256) && current.PlannedRuns == planned)
                {
                    var plan = JsonSerializer.Deserialize<StrategyPlan>(current.PlanBytes, new StrategyComparison(diagnosticLogger, transfer).Json)
                        ?? throw new InvalidDataException("Missing reviewed workbook plan.");
                    finding = "ScheduleVerified";
                    conditions = plan.ConditionsSha256;
                    // Derive only this page from the same score-independent permutation used by guest trials.
                    for (var index = page * 50; index < planned && slots.Count < 50; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        var block = index / 3;
                        var family = plan.Families[block / plan.Repetitions].Id;
                        var repetition = block % plan.Repetitions + 1;
                        var strategy = StrategySlot(trialId, family, repetition, index % 3);
                        slots.Add(new(index + 1, family, repetition, strategy, plan.Policy(Enum.Parse<Strategy>(strategy))));
                    }
                }
            }
            return new
            {
                request.TrialId, request.FrozenAtUtc, reservation.ReservedAtUtc, StrategyPlanSha256 = request.PlanSha256,
                Finding = finding, ConditionsSha256 = conditions, comparison.MaxActions, comparison.MaxMilliseconds,
                comparison.MinimumGain, comparison.Repetitions, FamilyCount = request.Check.Families.Count,
                PlannedRuns = planned, Page = page, Pages = (planned + 49) / 50, Slots = slots,
                CanDispatch = false, CanActivate = false
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.InspectWorkbookScheduleAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
