using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class NutsNeuralPolicyService
{
    /// <summary>Records the server-assigned draft target at the live coordinator's successful begin transition.</summary>
    internal void ObserveDraftProject(MultiModelCouncilRequest request, MultiModelCouncilResult result,
        string teamKey, CodeGenerationDraftProgress progress)
    {
        if (!learning.Enabled || !request.IncludeMemory || !request.SaveToMemory || request.GoalRecoveryCompactContext ||
            result.RouteNeutralRoles.Count == 0 || !progress.IsDraft || progress.ReviewId != result.RunId ||
            request.ProjectId != result.ProjectId || request.ProjectRevisionId != result.ProjectRevisionId ||
            progress.ProjectId is not Guid project || progress.ProjectRevisionId is not Guid revision ||
            (project == request.ProjectId && revision == request.ProjectRevisionId)) return;

        using var db = database.CreateDbContext();
        using var transaction = db.Database.BeginTransaction();
        var bindingKey = "draft-project:" + result.RunId;
        if (db.NutsNeuralRecords.Any(x => x.Key == bindingKey)) return;
        var draft = db.CodeGenerationChangeReviews.AsNoTracking().Where(x => x.Id == result.RunId && x.CouncilRunId == result.RunId &&
            x.ProjectId == project && x.ProjectRevisionId == revision).Select(x => new { x.CreatedAtUtc }).SingleOrDefault();
        if (draft == null) return;

        var scopes = result.RouteNeutralRoles.Select(role => ScopeKey(teamKey, role, request.ProjectId, request.ProjectRevisionId));
        var keys = scopes.Select(scope => $"selection:{result.RunId}:{scope}").ToArray();
        var selections = db.NutsNeuralRecords.AsNoTracking().Where(x => keys.Contains(x.Key)).ToList()
            .Select(x => (x.Scope, Choice: Read<NutsPolicySelection>(x))).Where(x => x.Choice.TrialId.HasValue).ToArray();
        if (selections.Length != 1) return;
        var (scope, choice) = selections[0];
        var current = Latest(db, scope, "decision");
        if (choice.RunId != result.RunId || choice.StartedUtc.UtcDateTime > draft.CreatedAtUtc || current == null ||
            Read<NutsPolicyDecision>(current) is not { Action: "freeze" } decision || decision.TrialId != choice.TrialId) return;

        Append(db, bindingKey, scope, "draft-project", new NutsDraftProjectBinding(choice.RunId, decision.TrialId,
            request.ProjectId, request.ProjectRevisionId, project, revision));
        db.SaveChanges();
        transaction.Commit();
    }
}
