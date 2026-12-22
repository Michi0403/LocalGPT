namespace LocalGPT.Services;

internal sealed class McpPeerUnavailableException : Exception;

/// <summary>Short process-wide cooldown keyed by the exact pairing. No background probes or replays.</summary>
internal sealed class McpPeerAvailability(ILogger<McpPeerAvailability> diagnosticLogger, TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Dictionary<string, long> failed = new(StringComparer.Ordinal);
    private readonly Lock gate = new();

    internal bool Paused(string revision)
    {
        try
        {
            lock (gate)
            {
                if (!failed.TryGetValue(revision, out var stamp)) return false;
                if (clock.GetElapsedTime(stamp) < TimeSpan.FromSeconds(30)) return true;
                failed.Remove(revision);
                return false;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("McpPeerAvailability.Paused failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Pause(string revision)
    {
        try
        {
            lock (gate)
            {
                if (failed.Count >= 64) failed.Remove(failed.MinBy(row => row.Value).Key);
                failed[revision] = clock.GetTimestamp();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("McpPeerAvailability.Pause failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
