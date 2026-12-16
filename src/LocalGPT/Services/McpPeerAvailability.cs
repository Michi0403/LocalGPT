namespace LocalGPT.Services;

internal sealed class McpPeerUnavailableException : Exception;

/// <summary>Short process-wide cooldown keyed by the exact pairing. No background probes or replays.</summary>
internal sealed class McpPeerAvailability(TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Dictionary<string, long> failed = new(StringComparer.Ordinal);
    private readonly Lock gate = new();

    internal bool Paused(string revision)
    {
        lock (gate)
        {
            if (!failed.TryGetValue(revision, out var stamp)) return false;
            if (clock.GetElapsedTime(stamp) < TimeSpan.FromSeconds(30)) return true;
            failed.Remove(revision);
            return false;
        }
    }

    internal void Pause(string revision)
    {
        lock (gate)
        {
            if (failed.Count >= 64) failed.Remove(failed.MinBy(row => row.Value).Key);
            failed[revision] = clock.GetTimestamp();
        }
    }
}
