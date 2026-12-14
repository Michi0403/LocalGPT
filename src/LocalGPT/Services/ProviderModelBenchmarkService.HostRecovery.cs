using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

public sealed partial class ProviderModelBenchmarkService
{
    // One instance per endpoint and original direct run. A lost connection can span
    // a profile boundary or the last case for an entire model.
    private sealed class DirectHost
    {
        internal bool NeedsCheck { get; set; }
        internal bool Deferred { get; set; }
        internal bool WaitExpired { get; set; }
    }

    private List<ProviderModelReference> AlternateHosts(IEnumerable<ProviderModelReference> models) =>
        models.GroupBy(m => (m.ProviderKind, m.Endpoint))
            .SelectMany(group => group.Select((model, index) => (model, index)))
            .OrderBy(item => item.index)
            .Select(item => item.model).ToList();

    private async Task<bool> CheckDirectHostAsync(DirectHost host, ProviderModelReference model,
        string? revision, int maxSeconds, Action<string> publish, CancellationToken token)
    {
        if (!host.NeedsCheck) return true;
        host.Deferred = true;
        if (string.IsNullOrWhiteSpace(revision)) return false;

        var policy = runtimePolicy.GetJson<CouncilExecutionRuntimeParameters>("CouncilExecutionRuntimeParametersJson");
        var seconds = host.WaitExpired ? 0 : Math.Clamp(maxSeconds / Math.Max(1, policy.AvailabilityWaitDivisor),
            policy.MinimumAvailabilityWaitSeconds, policy.MaximumAvailabilityWaitSeconds);
        publish($"- Checking the original Ollama model after interruption (availability wait up to {seconds}s).");
        try
        {
            // After one expired wait, later targets on this endpoint get a single
            // probe until it comes back. Other hosts can continue making progress.
            host.WaitExpired = true;
            if (!await providerModels.WaitForAvailabilityAsync(model, TimeSpan.FromSeconds(seconds), token).ConfigureAwait(false))
                return false;
            var subject = await RequireRouteAsync(model.SelectionKey, revision, token).ConfigureAwait(false);
            if (subject.StableId != model.StableId) return false;
        }
        catch (Exception ex) when (!token.IsCancellationRequested &&
            ex is InvalidOperationException or HttpRequestException or OperationCanceledException or IOException)
        {
            return false;
        }

        token.ThrowIfCancellationRequested();
        host.NeedsCheck = host.WaitExpired = host.Deferred = false;
        publish("- The original Ollama model and revision are available. Continuing with the next unstarted case.");
        return true;
    }
}
