using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Collects explicit rejections from one source planner up to its first draft operation.</summary>
internal sealed class SourcePlanningAttempts(string team, string role)
{
    private NutsRouteRevision? route;
    private SourcePlanningFailure? last;
    private int rejected;
    private int attempts;
    private int retries;

    internal void Begin() => attempts++;

    internal void Reject(MultiModelCouncilStep step, bool invalidManifest)
    {
        var failure = step.PlanningTransportFailure;
        var observed = failure?.Route ?? step.ExecutionRoute;
        if (observed == null || (route != null && observed != route)) return;
        if (step.PlanningRetry is { } retry)
        {
            if (retry.InitialFailure?.Route != observed) return;
            retries++;
        }
        if (failure != null && !invalidManifest)
            last = failure.TimedOut ? SourcePlanningFailure.PlannerTimedOut : SourcePlanningFailure.PlannerFailed;
        else if (failure == null && invalidManifest && string.IsNullOrWhiteSpace(step.Error) &&
            step.ProjectContext?.OllamaResponses is [{ Status: >= 200 and < 300, InputConditionsSha256.Length: 64 }])
            last = SourcePlanningFailure.ManifestExhausted;
        else return;
        route = observed;
        rejected++;
    }

    // One missing or inconclusive response prevents a terminal score, including after a retry.
    internal SourcePlanningStop? Finish(int minimumAttempts) =>
        attempts >= minimumAttempts && attempts == rejected && last.HasValue
            ? new(team, role, attempts + retries, last.Value) : null;
}
