using LocalGPT.Interfaces;
using LocalGPT.Runtime.Plugins;

namespace LocalGPT.Services;

/// <summary>Primes persisted runtime extension descriptors after host startup without loading executable code automatically.</summary>
/// <param name="plugins">Runtime plugin service dependency.</param>
/// <param name="executionHost">Owns plugin hosted-service instances.</param>
/// <param name="logger">Logger used for startup diagnostics.</param>
public sealed class RuntimePluginInitializationHostedService(IRuntimePluginService plugins,
    RuntimePluginExecutionHost executionHost, ILogger<RuntimePluginInitializationHostedService> logger) : IHostedService
{
    /// <summary>Refreshes persisted descriptors at startup.</summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await plugins.RefreshAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Runtime extension descriptor initialization failed; executable plugin code was not loaded.");
        }
    }

    /// <summary>Stops loaded plugin services when the LocalGPT host shuts down.</summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public Task StopAsync(CancellationToken cancellationToken)
    {
        try
        {
            return executionHost.StopAllAsync(cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("RuntimePluginInitializationHostedService.StopAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
