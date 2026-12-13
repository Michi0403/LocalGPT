using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class NutsNeuralPolicyService
{
    // This transition comes from the live coordinator. Missing files, error text and replayed logs are never issuers.
    internal void ObserveCouncilTerminal(MultiModelCouncilRequest request, MultiModelCouncilResult result,
        LocalGptVocabularySnapshot vocabulary, CancellationToken token)
    {
        if (token.IsCancellationRequested || !request.IncludeMemory || !request.SaveToMemory || !learning.Enabled ||
            request.GoalRecoveryCompactContext || request.RunId != result.RunId || result.PlanningStop is not { Attempts: > 0 } stop ||
            !result.RouteNeutralRoles.Contains(stop.Role) || !result.CoordinatedSourceWork || result.DevelopmentArtifactVerified ||
            result.ChangeReview != null || result.Steps.Any(x => x.CommittedFileAssignmentId.HasValue) ||
            result.CompletedAtUtc is not { Kind: DateTimeKind.Utc } end || end > DateTime.UtcNow ||
            result.ProjectId != request.ProjectId || result.ProjectRevisionId != request.ProjectRevisionId ||
            !string.Equals(result.CouncilTeamKey, stop.Team, StringComparison.OrdinalIgnoreCase)) return;

        var run = result.RunId;
        var scope = ScopeKey(stop.Team, stop.Role, request.ProjectId, request.ProjectRevisionId);
        using var db = database.CreateDbContext();
        using var transaction = db.Database.BeginTransaction();
        var decision = Latest(db, scope, "decision");
        if (decision == null || !Issued(db, decision) || Read<NutsPolicyDecision>(decision) is not { Action: "freeze" } active)
            return;
        var trialRow = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Scope == scope && x.Kind == "trial" &&
            x.Key == "trial:" + active.TrialId);
        if (trialRow == null || Read<NutsPolicyTrial>(trialRow) is not
            { Specification.Comparison: GuestStrategiesV2, StrategyPlanSha256: { } pin } trial ||
            trial.Manifest.Id != active.TrialId || !ApprovedContract(db, scope, active.TrialId, ranker.Hash(trial))) return;

        var selection = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == $"selection:{run}:{scope}");
        var input = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Key == "planning-input:" + run);
        if (selection?.Kind != "selection" || selection.Scope != scope || !Issued(db, selection) ||
            input?.Kind != "planning-input" || input.Scope != scope || !Issued(db, input) ||
            selection.Sequence <= decision.Sequence || input.Sequence <= selection.Sequence) return;
        var choice = Read<NutsPolicySelection>(selection);
        var plan = Read<NutsPlanningInput>(input);
        if (choice.RunId != run || choice.TrialId != active.TrialId || choice.TrainingPlanId.HasValue ||
            plan.CouncilRunId != run || plan.TrialId != active.TrialId || end <= choice.StartedUtc.UtcDateTime ||
            !EqualDigest(choice.PromptSha256, learning.ComputePromptSha256(result.Prompt)) ||
            !EqualDigest(choice.ConditionsSha256, trial.Specification.ConditionsSha256)) return;

        var key = "council-terminal:" + run;
        if (db.NutsNeuralRecords.Any(x => x.Key == key || x.Key == "guest-proof:" + key || x.Key == "claim:" + run ||
                x.Key == "draft-project:" + run || x.Key == "terminal-source:" + run) ||
            ConflictingSourceRuns(db, [run], token).Count != 0 ||
            db.HumanCollaborationRequests.Any(x => x.CouncilRunId == run && (x.Status == "" ||
                (x.Status != vocabulary.HumanStatusAnswered && x.Status != vocabulary.HumanStatusConsumed &&
                 x.Status != vocabulary.HumanStatusApproved))) ||
            db.DeferredDxAiInvocations.Any(x => x.CouncilRunId == run && (x.Status == "" ||
                (x.Status != vocabulary.DeferredCompleted && x.Status != vocabulary.DeferredCompletedElsewhere)))) return;

        Append(db, key, scope, "council-terminal", new NutsCouncilTerminal(Guid.NewGuid(), run, active.TrialId,
            pin, JournalDigest(selection), JournalDigest(input), new DateTimeOffset(end), stop.Failure, stop.Attempts));
        db.SaveChanges();
        token.ThrowIfCancellationRequested();
        transaction.Commit();
    }

    private HashSet<Guid> ConflictingSourceRuns(LocalGptMemoryDbContext db, IEnumerable<Guid> runs, CancellationToken token)
    {
        var conflicts = new HashSet<Guid>();
        foreach (var ids in runs.Chunk(500))
        {
            token.ThrowIfCancellationRequested();
            conflicts.UnionWith(db.CouncilLearningEvidence.AsNoTracking()
                .Where(x => ids.Contains(x.RunId) && x.EvidenceKind == "CommittedSource").Select(x => x.RunId));
            conflicts.UnionWith(db.CodeGenerationChangeReviews.AsNoTracking()
                .Where(x => x.CouncilRunId.HasValue && ids.Contains(x.CouncilRunId.Value)).Select(x => x.CouncilRunId!.Value));
        }
        return conflicts;
    }
}
