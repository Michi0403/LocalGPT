using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.WireProtocol;

namespace LocalGPT.Services.Council;

/// <summary>Observe receipts without resubmitting an operation. A queued document is not a delivered file.</summary>
public sealed class ScheduledDeliveryCheck(ILogger<ScheduledDeliveryCheck> diagnosticLogger)
{
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web) {
        AllowDuplicateProperties = false, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };
    private sealed record BrowserReceipt(Guid Id, Guid? TabId, JsonElement Status, bool ReadyForNextHeartbeat,
        string? Result, string? Error);
    private sealed record Request(Guid RequestId, Guid? TabId);

    public CouncilActivityPlan? PrepareCheck(ActivityEntry source, IReadOnlyList<ScheduledEndpoint> endpoints)
    {
        try
        {
            if (source.Result?.BrowserCheck is not { } check) return null;
            var endpoint = endpoints.FirstOrDefault(x => x.PeerId == source.Plan.PeerId && x.Capability == "publisher.input.result");
            if (endpoint == null) return null;
            return new()
            {
                Title = "Check PublisherStudio browser result", Kind = ScheduledActivityKind.Organic,
                Start = DateTime.Now.AddMinutes(1), PeerId = endpoint.PeerId, CapabilityKey = endpoint.Capability,
                SchemaHash = endpoint.SchemaHash, Arguments = JsonSerializer.Serialize(new Request(check.RequestId, check.TabId), json)
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ScheduledDeliveryCheck.PrepareCheck failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private ScheduledOutcome BrowserResult(CouncilActivityPlan plan, string raw)
    {
        try
        {
            // A successful 1-Wire invocation may only acknowledge a queued browser command.
            try
            {
                var response = JsonSerializer.Deserialize<BrowserReceipt>(raw, json);
                var expected = JsonSerializer.Deserialize<Request>(plan.Arguments, json);
                var lookup = plan.CapabilityKey == "publisher.input.result";
                if (response == null || expected == null || response.Id == Guid.Empty ||
                    lookup && expected.RequestId != response.Id || expected.TabId != null && expected.TabId != response.TabId)
                    return new("The browser reply did not match the request or tab.", Failed: true);
                var status = response.Status.ToString();
                if (status is "Failed" or "Cancelled" or "3" or "4" || !string.IsNullOrEmpty(response.Error))
                    return new("PublisherStudio could not complete the browser command. Check the target tab.", Failed: true);
                if (!lookup || !response.ReadyForNextHeartbeat)
                    return new("The browser command has no verified result yet. Check its result without submitting the command again.",
                        Warning: "Browser result pending.", BrowserCheck: new(response.Id, response.TabId));
                if (status is not ("Completed" or "2") || response.TabId is null || string.IsNullOrWhiteSpace(response.Result))
                    return new("No completed browser result was returned for the target tab.", Failed: true);
                return new("PublisherStudio returned the browser result. Review it before accepting the layout.");
            }
            catch (JsonException)
            {
                return new("Could not verify the PublisherStudio browser receipt.", Failed: true);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ScheduledDeliveryCheck.BrowserResult failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public string? GetBrowserPreview(ActivityEntry entry, IReadOnlyList<OneWireWorkItem> snapshot)
    {
        try
        {
            if (entry.Item.Phase != ActivityPhase.Completed || entry.Plan.Kind != ScheduledActivityKind.Organic ||
                entry.Plan.CapabilityKey != "publisher.input.result") return null;
            var matches = snapshot.Where(w => Matches(w, entry, $"calendar-{entry.Item.Id:N}")).ToArray();
            if (matches.Length != 1 || matches[0].Status != OneWireWorkStatus.Completed ||
                BrowserResult(entry.Plan, matches[0].ResultJson) is not { Failed: false, Warning: null }) return null;
            return JsonSerializer.Deserialize<BrowserReceipt>(matches[0].ResultJson, json)?.Result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ScheduledDeliveryCheck.GetBrowserPreview failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool Matches(OneWireWorkItem w, ActivityEntry entry, string key)
    {
        try
        {
            return w.DocumentConversationId == entry.Item.Id && w.Request.TargetPeerId == entry.Plan.PeerId &&
        w.Request.WorkOrderKey == key && w.CapabilityKey == entry.Plan.CapabilityKey;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ScheduledDeliveryCheck.Matches failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal ScheduledOutcome? Check(ActivityEntry entry, IReadOnlyList<OneWireWorkItem> snapshot)
    {
        try
        {
            var prefix = $"calendar-{entry.Item.Id:N}";
            var documents = entry.Plan.Kind == ScheduledActivityKind.PublisherReport;
            string[] kinds = documents ? ["text", "pdf"] : [""];
            var pending = false;
            foreach (var kind in kinds)
            {
                var key = documents ? $"{prefix}-{kind}" : prefix;
                var matches = snapshot.Where(w => Matches(w, entry, key)).ToList();
                if (matches.Count > 1) return new("Ambiguous 1-Wire receipts. Review the peer's work history.", Failed: true);
                var item = matches.SingleOrDefault();
                if (item?.Status is OneWireWorkStatus.Failed or OneWireWorkStatus.Declined or OneWireWorkStatus.Cancelled)
                    return new($"1-Wire · {item.Status}. Review the peer history before retrying.", Failed: true);
                if (item?.Status == OneWireWorkStatus.Completed && !documents &&
                    entry.Plan.CapabilityKey is "publisher.browser.view.inspect" or "publisher.input.execute" or "publisher.input.result")
                    return BrowserResult(entry.Plan, item.ResultJson);
                if (item?.Status != OneWireWorkStatus.Completed ||
                    documents && (item.DocumentKind != kind || item.DocumentBytes is not { Length: > 0 })) pending = true;
            }
            if (pending) return null;
            return new(documents ? "PublisherStudio returned the Story document and PDF." : $"Completed · {entry.Plan.CapabilityKey}");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("ScheduledDeliveryCheck.Check failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
