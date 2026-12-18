using LocalGPT.BusinessObjects;

namespace LocalGPT.Components.Layout;

/// <summary>One ordered set of unread previews per panel. The visible entry also owns the companion cue.</summary>
internal sealed class MeetingPreviewQueue
{
    private readonly Queue<Guid> pending = new();
    private Dictionary<Guid, ActivityEntry>? available;
    private (Guid Id, ActivityPhase Phase, bool Attention, Guid? Chat, Guid? Session)? announced;

    public int Count => pending.Count;
    public ActivityEntry? Current => pending.TryPeek(out var id) ? available?.GetValueOrDefault(id) : null;

    public void Observe(IReadOnlyList<ActivityEntry> entries)
    {
        var previous = available;
        available = entries.Where(e => e.Item.ReadUtc == null &&
            (e.Item.Phase == ActivityPhase.Completed || e.Error || e.Caution)).ToDictionary(e => e.Item.Id);
        // Existing unread entries belong in the inbox. Only subsequent transitions create popups.
        if (previous == null) return;
        for (var i = pending.Count; i > 0; --i)
        {
            var id = pending.Dequeue();
            if (available.ContainsKey(id)) pending.Enqueue(id);
        }
        var queued = pending.ToHashSet();
        foreach (var entry in entries)
        {
            var id = entry.Item.Id;
            if (!available.ContainsKey(id) || queued.Contains(id)) continue;
            if (!previous.TryGetValue(id, out var before) || before.Item.Phase != entry.Item.Phase ||
                before.Caution != entry.Caution)
                pending.Enqueue(id);
        }
    }

    public bool Dismiss(Guid id)
    {
        if (!pending.TryPeek(out var current) || current != id) return false;
        pending.Dequeue();
        announced = null;
        return true;
    }

    public ActivityEntry? NextAnnouncement()
    {
        if (Current is not { } entry)
        {
            announced = null;
            return null;
        }
        var key = (entry.Item.Id, entry.Item.Phase, entry.Error || entry.Caution,
            entry.Result?.Conversation, entry.CouncilSessionId);
        if (announced == key) return null;
        announced = key;
        return entry;
    }
}
