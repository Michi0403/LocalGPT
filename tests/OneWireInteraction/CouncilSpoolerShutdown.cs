using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Council;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

internal static class CouncilSpoolerShutdown
{
    public static async Task VerifyAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var provider = scope.ServiceProvider;
        var toolchainEnvironment = ActivatorUtilities.CreateInstance<ToolchainEnvironmentInitializationHostedService>(provider);
        await toolchainEnvironment.StopAsync(new CancellationToken(canceled: true));
        await provider.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var runner = new CheckpointRunner();
        CouncilSpoolerService Open() => new(provider.GetRequiredService<ILocalGptVocabularyService>(),
            provider.GetRequiredService<ILogger<CouncilSpoolerService>>(), runner,
            provider.GetRequiredService<ILocalGptRuntimePolicyDataService>());

        var unfinished = new MultiModelCouncilResult();
        var completed = new MultiModelCouncilResult();
        var failed = new MultiModelCouncilResult();
        using (var original = Open())
        {
            original.Begin(unfinished);
            original.Begin(completed);
            original.Begin(failed);
            await runner.DispatchAsync();
            completed.FinalAnswer = "Completed worksheet";
            failed.FinalAnswer = "Worksheet unavailable";
            original.Complete(completed);
            original.Complete(failed, failed: true);
            // Both terminal notifications are still waiting in the debounce queue at disposal.
        }

        using var reopened = Open();
        var success = reopened.GetSnapshot(completed.RunId);
        var failure = reopened.GetSnapshot(failed.RunId);
        if (success?.Status != "Completed" || success.FinalAnswer != completed.FinalAnswer ||
            failure?.Status != "Failed" || failure.FinalAnswer != failed.FinalAnswer ||
            reopened.GetSnapshot(unfinished.RunId)?.Status != "Interrupted")
            throw new InvalidOperationException("Graceful shutdown lost a Council disposition or its published answer.");
    }

    private sealed class CheckpointRunner : ISupervisedTaskRunner
    {
        private Func<CancellationToken, Task>? scheduled;
        private CancellationToken token;

        public int ActiveTaskCount => 0;

        public void Run(string owner, string operation, Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
        {
            scheduled = action;
            token = cancellationToken;
        }

        public Task DispatchAsync() => (scheduled ?? throw new InvalidOperationException("Expected a pending checkpoint."))(token);
    }
}
