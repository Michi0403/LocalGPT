using System.Threading.Channels;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Reconciles exact verified workbook Goals after receipt and approval records become durable.</summary>
/// <param name="scopes">Provides the scoped Goal service without retaining a user request.</param>
/// <param name="logger">Reports reconciliation errors without workbook contents.</param>
public sealed class WorkbookGoalReconciliationService(IServiceScopeFactory scopes,
    ILogger<WorkbookGoalReconciliationService> logger) : BackgroundService
{
    private readonly Channel<Guid> pending = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    internal void Request(Guid operationId)
    {
        try
        {
            if (operationId != Guid.Empty)
                pending.Writer.TryWrite(operationId);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("WorkbookGoalReconciliationService.Request failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            try
            {
                await foreach (var operationId in pending.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
                {
                    try
                    {
                        var scope = scopes.CreateAsyncScope();
                        await using var configuredScope = scope.ConfigureAwait(false);
                        if (scope.ServiceProvider.GetRequiredService<IGoalExecutionService>() is GoalExecutionService goals)
                            await goals.ReconcileVerifiedWorkbookGoalAsync(operationId, stoppingToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception exception)
                    {
                        logger.LogWarning(exception, "Could not reconcile verified workbook for Goal {GoalId}.", operationId);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            finally
            {
                pending.Writer.TryComplete();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("WorkbookGoalReconciliationService.ExecuteAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
