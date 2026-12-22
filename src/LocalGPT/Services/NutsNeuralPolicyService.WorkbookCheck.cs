using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Services.NutsComparison;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Checks a returned workbook against the requested benchmark.</summary>
public sealed partial class NutsNeuralPolicyService
{
    internal async Task<NutsWorkbookReport> CheckWorkbookAsync(NutsWorkbookCheck request,
        Func<Guid, CancellationToken, Task<WorkbookObservation?>> observe, CancellationToken token)
    {
        try
        {
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            return await ScreenWorkbookAsync(db, request, observe, null, token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.CheckWorkbookAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<NutsWorkbookReport> ScreenWorkbookAsync(LocalGptMemoryDbContext db, NutsWorkbookCheck request,
        Func<Guid, CancellationToken, Task<WorkbookObservation?>>? observe, NutsWorkbookReservationRequest? reviewed,
        CancellationToken token, IEnumerable<NutsWorkbookFamily>? otherReservations = null)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (request?.Scope is not { EvaluatorRevision: "1" } scope || !IsWorkbookProposal(scope) ||
                string.IsNullOrWhiteSpace(scope.TeamKey) || string.IsNullOrWhiteSpace(scope.Role) ||
                !ranker.IsDigest(request.Policy) || request.GoalId == Guid.Empty ||
                request.Families is not { Count: >= 1 and <= StrategyComparison.MaximumFamilies } families || request.GoalId.HasValue && families.Count != 1)
                throw new ArgumentException("Invalid workbook candidate or family count.");

            var labels = new HashSet<string>(StringComparer.Ordinal);
            var prompts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var movements = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var controls = 0;
            foreach (var family in families)
            {
                token.ThrowIfCancellationRequested();
                if (family is null || string.IsNullOrWhiteSpace(family.Id) || family.Id.Length > 256 || family.Id != family.Id.Trim() ||
                    !labels.Add(new NutsTaskText(family.Id).Normalized) || !ranker.IsDigest(family.PromptSha256) ||
                    !prompts.Add(family.PromptSha256) || (family.NegativeControl
                        ? family.ExpectedWorksheetSha256 is not null : !ranker.IsDigest(family.ExpectedWorksheetSha256)) ||
                    (family.MovementsSha256 is { } facts
                        ? !ranker.IsDigest(facts) || !movements.Add(facts)
                        : scope.Evaluator == CouncilLearningCandidateService.WorkbookBalanceEvaluator))
                    throw new ArgumentException("Invalid or repeated workbook family contract.");
                if (family.NegativeControl) controls++;
            }
            var tasks = families.Count - controls;
            NutsWorkbookReport Finding(string reason) => new(reason, tasks, controls);
            if (request.Comparison is { } spec)
            {
                if (request.GoalId.HasValue || scope.Evaluator != CouncilLearningCandidateService.WorkbookBalanceEvaluator ||
                    !ranker.IsDigest(spec.ReferenceSourceSha256) || !ranker.IsDigest(spec.FamiliesSha256) ||
                    !ranker.IsDigest(spec.ConditionsSha256) || !ranker.IsDigest(spec.OrdinarySha256) ||
                    !ranker.IsDigest(spec.FixedSha256) || !double.IsFinite(spec.MinimumGain) ||
                    families.Where(f => !f.NegativeControl).Select(f => f.ExpectedWorksheetSha256)
                        .Distinct(StringComparer.OrdinalIgnoreCase).Count() != tasks)
                    throw new ArgumentException("Expected a prospective stock comparison and reference digests.");
                // Match the exact camel-case array emitted by --prepare-stock-families, including its order.
                var prepared = JsonSerializer.SerializeToUtf8Bytes(families, JsonSerializerOptions.Web);
                if (!EqualDigest(spec.FamiliesSha256, Convert.ToHexString(SHA256.HashData(prepared))))
                    return Finding("ReferenceMismatch");
            }
            if (!learning.Enabled) return Finding("LearningDisabled");

            var key = ScopeKey(scope.TeamKey, scope.Role, scope.ProjectId, scope.ProjectRevisionId);
            if (!await db.NutsNeuralRecords.AsNoTracking().AnyAsync(row => row.Key == "policy:" + request.Policy &&
                    row.Scope == key && row.Kind == "policy", token).ConfigureAwait(false))
                return Finding("CandidateUnavailable");
            NutsTrainedPolicy policy;
            try { policy = LoadPolicy(db, request.Policy); }
            catch (InvalidDataException) { return Finding("StaleProvenance"); }
            catch (System.Text.Json.JsonException) { return Finding("StaleProvenance"); }
            if (policy.Scope != scope) return Finding("ScopeMismatch");
            if (policy.SchemaVersion != 1 || policy.DatasetSha256 != ranker.Hash(policy.Examples) || !CurrentProvenance(db, policy))
                return Finding("StaleProvenance");

            WorkbookObservation? observation = null;
            if (request.GoalId is { } goal)
            {
                if (observe is null) throw new ArgumentException("Cannot reserve an existing result.");
                observation = await observe(goal, token).ConfigureAwait(false);
                if (observation?.State == GoalExecutionState.Failed) return Finding("GoalFailed");
                if (observation is not { State: GoalExecutionState.Completed, Delivery: { } proof, Author: { } author } ||
                    proof.GoalId != goal || proof.TeamEffectId != author.EffectId)
                    return Finding("Unverified");
                if (scope.TeamKey != author.TeamKey || scope.Role != author.Role || scope.ProjectId != author.ProjectId ||
                    scope.ProjectRevisionId != author.ProjectRevisionId || !policy.Routes.Contains(author.Route))
                    return Finding("AuthorMismatch");
                if (!EqualDigest(families[0].PromptSha256, author.PromptSha256) ||
                    !string.Equals(families[0].MovementsSha256, author.MovementsSha256, StringComparison.OrdinalIgnoreCase))
                    return Finding("InputMismatch");
            }

            // Exclude only the inspected run from ordinary observations. Training and reserved tasks always count.
            if (await WorkbookOverlapAsync(db, labels, prompts, movements, observation, key, otherReservations, token)
                .ConfigureAwait(false) is { } overlap)
                return Finding(overlap);

            if (observation?.Delivery is not { } delivery)
            {
                if (tasks < StrategyComparison.MinimumAssessmentFamilies || controls == 0) return Finding("InsufficientFamilies");
                return Finding("ReadyForReview") with
                {
                    ComparisonPlan = request.Comparison is null ? null : PrepareWorkbookComparison(request.Comparison,
                        policy, request.Policy, families, reviewed, token)
                };
            }

            // A supplied expectation can be checked after the event. It cannot prove prior registration or policy use.
            var target = families[0];
            bool? match = target.NegativeControl ? null : EqualDigest(target.ExpectedWorksheetSha256, delivery.WorksheetSha256);
            return new(target.NegativeControl ? "DeliveredDespiteRefusal" : match == true ? "WorksheetMatch" : "WorksheetMismatch",
                tasks, controls, match, delivery.OriginalBalancesMatched, delivery.CorrectedCellCount);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ScreenWorkbookAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsWorkbookPlan PrepareWorkbookComparison(NutsWorkbookComparison spec, NutsTrainedPolicy policy,
        string revision, IReadOnlyList<NutsWorkbookFamily> families, NutsWorkbookReservationRequest? reviewed, CancellationToken token)
    {
        try
        {
            const string protocol = "stock-reference-v2";
            var conditions = ranker.Hash(new
            {
                Protocol = protocol, Application = typeof(NutsNeuralPolicyService).Module.ModuleVersionId,
                policy.Scope, policy.Routes, spec.ConditionsSha256, spec.ReferenceSourceSha256, spec.FamiliesSha256
            });
            var checks = new StrategyFamily[families.Count];
            for (var i = 0; i < families.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var family = families[i];
                var verifier = ranker.Hash(new
                {
                    Protocol = protocol, Rule = family.NegativeControl ? "refuse-order-conflict" : "deliver",
                    family.MovementsSha256, family.ExpectedWorksheetSha256
                });
                checks[i] = new(family.Id, family.PromptSha256, verifier, family.NegativeControl);
            }
            var plan = new StrategyPlan(1, reviewed?.TrialId ?? Guid.NewGuid(), reviewed?.FrozenAtUtc ?? DateTimeOffset.UtcNow, conditions, spec.OrdinarySha256,
                spec.FixedSha256, revision, spec.MaxActions, spec.MaxMilliseconds, spec.MinimumGain, spec.Repetitions, checks);
            var evaluator = new StrategyComparison(diagnosticLogger, transfer);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(plan, evaluator.Json);
            var pin = Convert.ToHexStringLower(SHA256.HashData(bytes));
            try
            {
                var report = evaluator.Evaluate(bytes, pin, []);
                token.ThrowIfCancellationRequested();
                return new(pin, report.Planned, bytes);
            }
            catch (InvalidDataException ex)
            {
                throw new ArgumentException("Invalid workbook comparison policies, repetitions, budget or threshold.", ex);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.PrepareWorkbookComparison failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string?> WorkbookOverlapAsync(LocalGptMemoryDbContext db, HashSet<string> labels,
        HashSet<string> prompts, HashSet<string> movements, WorkbookObservation? observation, string authorScope,
        IEnumerable<NutsWorkbookFamily>? otherReservations, CancellationToken token)
    {
        try
        {
            var observedRun = observation?.Delivery?.CouncilRunId;
            bool Known(string label, string prompt) => labels.Contains(new NutsTaskText(label).Normalized) || prompts.Contains(prompt);
            try
            {
                foreach (var family in otherReservations ?? ReservedWorkbookFamilies(db, token))
                {
                    if (Known(family.Id, family.PromptSha256)) return "ReservedFamily";
                    if (family.MovementsSha256 is { } facts && movements.Contains(facts)) return "MovementOverlap";
                }
            }
            catch (NutsDatasetValidationException) { return "HistoryUnavailable"; }
            var journal = db.NutsNeuralRecords.AsNoTracking().Where(row => row.Kind == "policy" || row.Kind == "trial" ||
                row.Kind == "guest-training-plan" || row.Kind == "selection").OrderBy(row => row.Sequence);
            await foreach (var row in journal.AsAsyncEnumerable().WithCancellation(token).ConfigureAwait(false))
            {
                switch (row.Kind)
                {
                    case "policy":
                        var prior = Read<NutsTrainedPolicy>(row);
                        if (row.Key != "policy:" + ranker.Hash(prior)) return "HistoryUnavailable";
                        foreach (var example in prior.Examples)
                        {
                            if (example.RunId == observedRun || Known(example.Family, example.PromptSha256))
                                return "TrainingOverlap";
                            if (example.WorkbookMovementsSha256 is { } facts && movements.Contains(facts))
                                return "MovementOverlap";
                        }
                        break;
                    case "trial" when Read<NutsPolicyTrial>(row).Manifest.Families.Any(x => Known(x.Id, x.PromptSha256)):
                    case "guest-training-plan" when Read<NutsGuestTrainingPlan>(row).Specification.Families.Any(x => Known(x.Id, x.PromptSha256)):
                        return "ReservedFamily";
                    case "selection":
                        var choice = Read<NutsPolicySelection>(row);
                        if (row.Key != $"selection:{choice.RunId}:{row.Scope}") return "HistoryUnavailable";
                        if (choice.RunId != observedRun)
                        {
                            if (prompts.Contains(choice.PromptSha256)) return "PreviousObservation";
                            break;
                        }

                        // A role assignment for this delivery is part of the task itself. Check the original
                        // author's exact route and revision independently of assignments for other roles.
                        if (choice.GuestExperimentId.HasValue) return "ReservedFamily";
                        if (!prompts.Contains(choice.PromptSha256)) return "InputMismatch";
                        if (row.Scope == authorScope && (!ConsistentRoleChoice(choice) ||
                            choice.Selected[0] != observation?.Author?.Route))
                            return "AuthorMismatch";
                        break;
                }
            }

            var history = db.CouncilLearningEvidence.AsNoTracking().Where(x => !observedRun.HasValue || x.RunId != observedRun);
            var promptPins = prompts.Select(x => x.ToUpperInvariant()).ToArray();
            if (await history.AnyAsync(x => promptPins.Contains(x.PromptSha256.ToUpper()), token).ConfigureAwait(false))
                return "PreviousObservation";
            var movementPins = movements.Select(x => x.ToUpperInvariant()).ToArray();
            if (movementPins.Length != 0 && await history.AnyAsync(x =>
                x.Evaluator == CouncilLearningCandidateService.WorkbookBalanceEvaluator &&
                movementPins.Contains(x.RelatedSourceSha256.ToUpper()), token).ConfigureAwait(false))
                return "MovementOverlap";
            return null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.WorkbookOverlapAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
