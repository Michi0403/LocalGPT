using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Tracks only a new single-file draft whose entire author budget is observed by this coordinator.</summary>
internal sealed class SourceDraftAttempts
{
    private readonly CodeGenerationDraftProgress start;
    private readonly NutsRouteRevision? route;
    private readonly int plannerCalls;
    private readonly List<RejectedSourceFile> rejected = [];
    private bool incomplete;

    internal SourceDraftAttempts(CodeGenerationDraftProgress progress, MultiModelCouncilStep planner)
    {
        start = progress;
        route = planner.ExecutionRoute;
        plannerCalls = planner.PlanningRetry == null ? 1 : 2;
        incomplete = progress is not { IsDraft: true, WorkspaceMode: "ReviewedSourceDraft", MissingPaths: [var path],
                CompletedFiles.Count: 0, AmendmentCount: 0, ManifestWorkOrders.Count: 1, ManifestSha256.Length: 64 } ||
            !progress.ManifestWorkOrders.ContainsKey(path) || route == null || !Delivered(planner, route);
    }

    private bool Delivered(MultiModelCouncilStep step, NutsRouteRevision route) =>
        step.ExecutionRoute == route && string.IsNullOrWhiteSpace(step.Error) &&
        step.ProjectContext?.OllamaResponses is [{ Status: >= 200 and < 300, InputConditionsSha256.Length: 64 }] &&
        (step.PlanningRetry == null || step.PlanningRetry.InitialFailure?.Route == route);

    internal void Observe(MultiModelCouncilStep step, CodeGenerationDraftAssignment assignment)
    {
        // Only the writer winning the persisted completion gets a non-null parser verdict.
        if (incomplete || route == null || assignment.FencedResponseValid != false || assignment.DraftId != start.ReviewId ||
            assignment.RelativePath != start.MissingPaths[0] || assignment.ModelName != route.RouteKey ||
            assignment.Attempt != rejected.Count + 1 || assignment.Id == Guid.Empty || !string.IsNullOrEmpty(assignment.Sha256) ||
            string.IsNullOrWhiteSpace(assignment.Diagnostic) || !Delivered(step, route))
        {
            incomplete = true;
            return;
        }
        rejected.Add(new(assignment, step.ProjectContext!.OllamaResponses[0].InputConditionsSha256!,
            step.PlanningRetry?.InitialFailure?.InputSha256));
    }

    internal SourcePlanningStop? Finish(string team, string role, CodeGenerationDraftProgress progress,
        long maximum, int allowance)
    {
        if (incomplete || route == null || maximum < 1 || rejected.Count != maximum || allowance != maximum || !progress.IsDraft ||
            progress.ReviewId != start.ReviewId || progress.ProjectId != start.ProjectId ||
            progress.ProjectRevisionId != start.ProjectRevisionId || progress.WorkspaceMode != start.WorkspaceMode ||
            progress.ManifestSha256 != start.ManifestSha256 || progress.AmendmentCount != 0 ||
            progress.CompletedFiles.Count != 0 || !progress.MissingPaths.SequenceEqual(start.MissingPaths)) return null;
        var path = start.MissingPaths[0];
        return new(team, role, plannerCalls, SourcePlanningFailure.AuthorExhausted)
        {
            Draft = new(route, start.ManifestSha256, path, start.ManifestWorkOrders[path], rejected.ToArray())
        };
    }
}
