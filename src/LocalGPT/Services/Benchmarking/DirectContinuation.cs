namespace LocalGPT.Services.Benchmarking;

// These ordinals address only the pinned parent plan. No model names, addresses, answers, or prompts.
// Recompute the complete set from the receipts before using any old snapshot. This is never dispatch authority.
/// <summary>Describes how a direct benchmark attempt continues.</summary>
internal sealed record DirectContinuation(int Schema, Guid ParentRun, string PlanSha256, string ScenarioSha256,
    string Disposition, int TasksPerProfile, DirectContinuation.Profile[] Profiles)
{
    internal sealed record Profile(int PlanOrdinal, int EndpointOrdinal, string Location, int[] Missing,
        int[] InFlight, int[] FinalOperationalFailures);
}
