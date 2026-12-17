using LocalGPT.BusinessObjects;
using LocalGPT.WireProtocol;

namespace LocalGPT.Services.Council;

/// <summary>Observe receipts without resubmitting an operation. A queued document is not a delivered file.</summary>
public sealed class ScheduledDeliveryCheck
{
    internal ScheduledOutcome? Check(ActivityEntry entry, IReadOnlyList<OneWireWorkItem> snapshot)
    {
        var prefix = $"calendar-{entry.Item.Id:N}";
        var documents = entry.Plan.Kind == ScheduledActivityKind.PublisherReport;
        string[] kinds = documents ? ["text", "pdf"] : [""];
        var pending = false;
        foreach (var kind in kinds)
        {
            var key = documents ? $"{prefix}-{kind}" : prefix;
            var matches = snapshot.Where(w => w.DocumentConversationId == entry.Item.Id &&
                w.Request.TargetPeerId == entry.Plan.PeerId && w.Request.WorkOrderKey == key &&
                w.CapabilityKey == entry.Plan.CapabilityKey).ToList();
            if (matches.Count > 1) return new("Ambiguous 1-Wire receipts. Review the peer's work history.", Failed: true);
            var item = matches.SingleOrDefault();
            if (item?.Status is OneWireWorkStatus.Failed or OneWireWorkStatus.Declined or OneWireWorkStatus.Cancelled)
                return new($"1-Wire · {item.Status}. Review the peer history before retrying.", Failed: true);
            if (item?.Status != OneWireWorkStatus.Completed ||
                documents && (item.DocumentKind != kind || item.DocumentBytes is not { Length: > 0 })) pending = true;
        }
        if (pending) return null;
        return new(documents ? "PublisherStudio returned the Story document and PDF." : $"Completed · {entry.Plan.CapabilityKey}");
    }
}
