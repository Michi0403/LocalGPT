using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Passes typed, non-content facts to the local reviewer for one goal step only.</summary>
public sealed class CouncilReadReviewService(ILogger<CouncilReadReviewService> diagnosticLogger)
{
    private readonly AsyncLocal<Step?> current = new();

    internal sealed record SetupFacts(string DocumentationRoute, bool ConnectivityRequested, int? ObservedModelCount);

    private sealed class Step(Guid runId, AsyncLocal<Step?> slot, Step? previous) : IDisposable
    {
        internal readonly Guid RunId = runId;
        internal readonly Dictionary<Guid, SetupFacts> Reads = [];
        internal bool Closed;

        public void Dispose()
        {
            lock (Reads)
            {
                Closed = true;
                Reads.Clear();
            }
            if (ReferenceEquals(slot.Value, this)) slot.Value = previous;
        }
    }

    internal IDisposable Begin(Guid runId)
    {
        try
        {
            return current.Value = new Step(runId, current, current.Value);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilReadReviewService.Begin failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Called only by the built-in handler. Never retain prompts, raw arguments, model lists or arbitrary tool JSON.
    internal void ObserveSetup(Guid? runId, Guid? operation, bool refresh, FirstRunOnboardingStatus status)
    {
        try
        {
            if (current.Value is not { } step || step.RunId != runId || step.RunId == Guid.Empty ||
                operation is not Guid id || id == Guid.Empty) return;
            lock (step.Reads)
            {
                if (step.Closed || step.Reads.Count >= 24) return;
                step.Reads[id] = new(status.DocumentationRoute, refresh, refresh ? status.ObservedModelCount : null);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilReadReviewService.ObserveSetup failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal SetupFacts? ForReviewer(bool local, Guid runId, GoalExecutionEvidence receipt)
    {
        try
        {
            if (!local || current.Value is not { } step || step.RunId != runId || receipt.CouncilRunId != runId ||
                !receipt.Succeeded || receipt.Kind != "DispatchedRead" || receipt.Source != "localgpt.onboarding.status" ||
                receipt.ReadOperationId is not Guid id) return null;
            lock (step.Reads) return step.Reads.GetValueOrDefault(id);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("CouncilReadReviewService.ForReviewer failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
