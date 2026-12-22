using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>Compares proposed interventions for a NUTS task.</summary>
public sealed partial class NutsNeuralPolicyService
{
    internal sealed record CandidateIntervention(string Revision, string Status, Guid? TrialId, string DatasetSha256,
        int TrainingExamples, int ValidationExamples, int Routes, double ValidationLogLoss, long? PlannedRuns,
        NutsTransferResult? LastAssessment);

    internal async Task<IReadOnlyList<CandidateIntervention>> GetCandidateInterventionsAsync(
        CouncilLearningCandidate candidate, CancellationToken token)
    {
        try
        {
            if (!learning.Enabled || candidate.Evidence.Count == 0) return [];
            var source = candidate.Evidence[0];
            var scope = new NutsPolicyScope(source.TeamKey, source.Role, source.ProjectId, source.ProjectRevisionId,
                source.Evaluator, source.EvaluatorRevision);
            var key = ScopeKey(scope.TeamKey, scope.Role, scope.ProjectId, scope.ProjectRevisionId);
            var ids = candidate.Evidence.Select(receipt => receipt.Id).ToHashSet(StringComparer.Ordinal);
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var history = await db.NutsNeuralRecords.AsNoTracking().Where(row => row.Scope == key &&
                    (row.Kind == "policy" || row.Kind == "trial" || row.Kind == "decision" || row.Kind == "approval"))
                .OrderByDescending(row => row.Sequence).ToListAsync(token).ConfigureAwait(false);
            var trials = history.Where(row => row.Kind == "trial").Select(Read<NutsPolicyTrial>).ToList();
            var decisions = history.Where(row => row.Kind == "decision").Select(Read<NutsPolicyDecision>).ToList();
            var assessments = new Dictionary<Guid, NutsTransferResult>();
            foreach (var receipt in history.Where(row => row.Kind == "approval").Select(Read<ApprovedOperation>))
            {
                if (receipt.Result.TryGetProperty("TrialId", out var id) && id.TryGetGuid(out var trialId) &&
                    !assessments.ContainsKey(trialId) && receipt.Result.TryGetProperty("Evaluation", out var report) &&
                    report.Deserialize<NutsTransferResult>() is { } assessment)
                    assessments.Add(trialId, assessment);
            }
            var result = new List<CandidateIntervention>();
            foreach (var row in history.Where(row => row.Kind == "policy"))
            {
                var policy = Read<NutsTrainedPolicy>(row);
                if (policy.Scope != scope || !policy.Examples.Any(example => ids.Contains(example.EvidenceId))) continue;
                var revision = ranker.Hash(policy);
                if (row.Key != "policy:" + revision) throw new InvalidDataException("A linked policy revision is inconsistent.");
                var trial = trials.FirstOrDefault(item => item.Manifest.CandidateRevision == revision);
                var decision = decisions.FirstOrDefault(item => item.TrialId == trial?.Manifest.Id);
                var status = decision?.Action switch
                {
                    "activate" when decision.Policy == revision => "Activation approved",
                    "rollback" => "Trial or activation rolled back",
                    "freeze" when IsGuestStrategy(trial?.Specification.Comparison) => "Three-strategy evaluation only. Inspect the trial for measurements.",
                    "freeze" => "Held-out trial approved",
                    _ when IsWorkbookProposal(scope) => "Trained on workbook proposals only. Activation unavailable.",
                    _ => "Training approved, activation pending"
                };
                var validation = policy.Examples.Count(example => example.Validation);
                result.Add(new(revision, status, trial?.Manifest.Id, policy.DatasetSha256, policy.Examples.Count - validation,
                    validation, policy.Routes.Count, policy.ValidationLogLoss,
                    trial?.PlannedRuns,
                    trial == null ? null : assessments.GetValueOrDefault(trial.Manifest.Id)));
            }
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.GetCandidateInterventionsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
