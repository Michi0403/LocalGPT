using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class NutsNeuralPolicyService
{
    internal sealed record CandidateIntervention(string Revision, string Status, Guid? TrialId);

    internal async Task<IReadOnlyList<CandidateIntervention>> GetCandidateInterventionsAsync(
        CouncilLearningCandidate candidate, CancellationToken token)
    {
        if (!learning.Enabled || candidate.Evidence.Count == 0) return [];
        var source = candidate.Evidence[0];
        var scope = new NutsPolicyScope(source.TeamKey, source.Role, source.ProjectId, source.ProjectRevisionId,
            source.Evaluator, source.EvaluatorRevision);
        var key = ScopeKey(scope.TeamKey, scope.Role, scope.ProjectId, scope.ProjectRevisionId);
        var ids = candidate.Evidence.Select(receipt => receipt.Id).ToHashSet(StringComparer.Ordinal);
        await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
        var history = await db.NutsNeuralRecords.AsNoTracking().Where(row => row.Scope == key &&
                (row.Kind == "policy" || row.Kind == "trial" || row.Kind == "decision"))
            .OrderByDescending(row => row.Sequence).ToListAsync(token).ConfigureAwait(false);
        var trials = history.Where(row => row.Kind == "trial").Select(Read<NutsPolicyTrial>).ToList();
        var decisions = history.Where(row => row.Kind == "decision").Select(Read<NutsPolicyDecision>).ToList();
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
                "freeze" => "Held-out trial approved",
                _ => "Training approved, activation pending"
            };
            result.Add(new(revision, status, trial?.Manifest.Id));
        }
        return result;
    }
}
