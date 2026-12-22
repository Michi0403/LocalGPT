using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Reserves workbook tasks for a model and host.</summary>
public sealed partial class NutsNeuralPolicyService
{
    private sealed record WorkbookReservation(Guid Operation, DateTimeOffset ReservedAtUtc,
        NutsWorkbookReservationRequest Request);

    internal async Task<JsonElement> ReserveWorkbookAsync(Guid operation, NutsWorkbookReservationRequest request,
        Func<string, CancellationToken, Task<NutsWorkbookFamily[]>> readFamilies, CancellationToken token)
    {
        try
        {
            if (request.Check is not { Scope: { } scope, Comparison: not null, GoalId: null } ||
                scope.Evaluator != CouncilLearningCandidateService.WorkbookBalanceEvaluator ||
                request.TrialId == Guid.Empty || request.FrozenAtUtc == default || request.FrozenAtUtc > DateTimeOffset.UtcNow ||
                !ranker.IsDigest(request.PlanSha256))
                throw new ArgumentException("Supply an exact prospective stock comparison.");
            if (request.UsePreparedFamiliesFile)
            {
                if (!learning.Enabled || operation == Guid.Empty || request.Check.Families is not { Count: 0 } ||
                    !ranker.IsDigest(request.Check.Comparison.FamiliesSha256))
                    throw new ArgumentException("An approved file reference requires an empty inline family set.");
                // Read the file before taking the writer lock. After a successful commit, replay uses only
                // the sealed local snapshot. ApplyApprovedAsync still compares the complete request digest.
                await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
                IReadOnlyList<NutsWorkbookFamily> families;
                if (await db.NutsNeuralRecords.AsNoTracking().AnyAsync(row => row.Key == "operation:" + operation, token)
                    .ConfigureAwait(false))
                {
                    var previous = WorkbookReservations(db, token).SingleOrDefault(x => x.Operation == operation);
                    if (previous?.Request.UsePreparedFamiliesFile != true)
                        throw new NutsDatasetValidationException("This approval does not identify a verified file reservation.");
                    families = previous.Request.Check.Families;
                }
                else families = await readFamilies(request.Check.Comparison.FamiliesSha256, token).ConfigureAwait(false);
                request = request with { Check = request.Check with { Families = families } };
            }
            return await ApplyApprovedAsync(operation, new("reserve-workbook", scope), request, token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ReserveWorkbookAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<object> RegisterWorkbookAsync(LocalGptMemoryDbContext db, string key,
        NutsWorkbookReservationRequest request, Guid operation, CancellationToken token)
    {
        try
        {
            // Recreate the reviewed bytes inside the same writer transaction as the reservation and approval.
            var report = await ScreenWorkbookAsync(db, request.Check, null, request, token).ConfigureAwait(false);
            if (report.ComparisonPlan is not { } plan)
                throw new NutsDatasetValidationException($"Workbook reservation failed screening ({report.Finding}).");
            if (!EqualDigest(plan.Sha256, request.PlanSha256))
                throw new NutsDatasetValidationException("The reviewed plan differs from the current inputs, build or candidate.");
            var id = request.TrialId;
            if (await db.NutsNeuralRecords.AsNoTracking().AnyAsync(row => row.Key == "workbook-reservation:" + id ||
                    row.Key == "trial:" + id, token).ConfigureAwait(false))
                throw new NutsDatasetValidationException("This comparison identifier is already in use.");

            var reservation = new WorkbookReservation(operation, DateTimeOffset.UtcNow, request);
            Append(db, "workbook-reservation:" + id, key, "workbook-reservation", reservation);
            return new
            {
                WorkbookReservationId = id, reservation.ReservedAtUtc, StrategyPlanSha256 = plan.Sha256,
                ContractSha256 = ranker.Hash(reservation), plan.PlannedRuns, report.AssessmentFamilies, report.RefusalControls,
                CanDispatch = false, CanActivate = false
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.RegisterWorkbookAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IEnumerable<NutsWorkbookFamily> ReservedWorkbookFamilies(LocalGptMemoryDbContext db,
        CancellationToken token = default)
    {
        try
        {
            return WorkbookReservations(db, token).SelectMany(x => x.Request.Check.Families);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ReservedWorkbookFamilies failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<WorkbookReservation> WorkbookReservations(LocalGptMemoryDbContext db, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            // Read both sides together. A partial restore can leave only the approval, only the plan or a proof.
            var journal = db.NutsNeuralRecords.AsNoTracking().Where(row => row.Kind == "workbook-reservation" ||
                row.Key.StartsWith("workbook-reservation:") || row.Key.StartsWith("guest-proof:workbook-reservation:") ||
                row.Kind == "approval" || row.Key.StartsWith("guest-proof:operation:")).ToDictionary(row => row.Key);
            var reservations = new List<WorkbookReservation>();
            const string unavailable = "Cannot verify a workbook reservation. Restore the original journal and profile keys.";
            var approvals = new Dictionary<string, JsonElement>();
            foreach (var row in journal.Values.Where(x => x.Kind == "approval"))
            {
                token.ThrowIfCancellationRequested();
                var result = Read<ApprovedOperation>(row).Result;
                if (result.ValueKind != JsonValueKind.Object || !result.TryGetProperty("WorkbookReservationId", out _)) continue;
                if (!Issued(db, row, journal)) throw new NutsDatasetValidationException(unavailable);
                approvals.Add(row.Key, result);
            }
            foreach (var row in journal.Values.Where(x => x.Kind == "workbook-reservation"))
            {
                token.ThrowIfCancellationRequested();
                if (!Issued(db, row, journal)) throw new NutsDatasetValidationException(unavailable);
                var reservation = Read<WorkbookReservation>(row);
                var operationKey = "operation:" + reservation.Operation;
                if (row.Key != "workbook-reservation:" + reservation.Request.TrialId ||
                    !approvals.Remove(operationKey, out var approval) || journal[operationKey].Scope != row.Scope ||
                    approval.GetProperty("WorkbookReservationId").GetGuid() != reservation.Request.TrialId ||
                    approval.GetProperty("ContractSha256").GetString() != ranker.Hash(reservation))
                    throw new NutsDatasetValidationException(unavailable);
                reservations.Add(reservation);
            }
            if (approvals.Count != 0 || journal.Keys.Count(x => x.StartsWith("guest-proof:workbook-reservation:",
                    StringComparison.Ordinal)) != reservations.Count)
                throw new NutsDatasetValidationException(unavailable);
            return reservations;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.WorkbookReservations failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
