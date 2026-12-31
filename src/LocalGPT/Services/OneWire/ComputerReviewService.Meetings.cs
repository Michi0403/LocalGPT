using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.OneWire;

public sealed partial class ComputerReviewService
{
    private readonly Dictionary<Guid, MaintenanceSession> meetings = [];

    /// <summary>Keep approved plans in the running process only. Never evict active work to make room.</summary>
    /// <param name="id">Meeting selected for this phase.</param>
    /// <param name="plan">New plan to register, or null to look up an existing meeting.</param>
    /// <returns>The same meeting across separately approved Council actions.</returns>
    internal MaintenanceSession Meeting(Guid id, MaintenanceSession? plan = null)
    {
        try
        {
            lock (meetings)
            {
                var now = DateTimeOffset.UtcNow;
                foreach (var expired in meetings.Values.Where(m => m.Expires <= now && Volatile.Read(ref m.Busy) == 0).ToArray())
                    meetings.Remove(expired.Id);
                if (plan != null && (meetings.Count >= 16 || plan.Id != id || !meetings.TryAdd(id, plan)))
                    throw new InvalidOperationException("The meeting list is full.");
                if (!meetings.TryGetValue(id, out var selected) || selected.Expires <= now)
                    throw new InvalidOperationException("The meeting is no longer available.");
                return selected;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Meeting unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
