using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Reads an exported workbench document for display. No device, generator or telemetry service is involved.</summary>
internal sealed class FirmwareProjectionService(ILogger<FirmwareProjectionService> diagnosticLogger, IEmbeddedHardwareCatalogService boards, IEmbeddedWiringService wiring,
    IConfiguration configuration)
{
    internal sealed record Pin(string Key, string Label, int X, int Y);
    internal sealed record Wire(string Id, string From, string To, string Endpoint, string Protocol, string Bus, Pin? Pin,
        string? Sensor, string? Function, string? Metric, IReadOnlyList<EmbeddedPlanFinding> Findings);
    internal sealed record Sheet(string Board, string Key, string Review, Pin[] Pins, Wire[] Wires,
        string? Transport, IReadOnlyList<EmbeddedPlanFinding> Findings);

    internal long MaximumBytes => configuration.GetValue<long?>("Embedded:ProjectionBytes") ?? 1_048_576;
    private readonly JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, PropertyNameCaseInsensitive = false
    };
    private readonly StringComparer Keys = StringComparer.OrdinalIgnoreCase;

    internal async Task<Sheet> ReadAsync(Stream stream, CancellationToken token)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(stream,
                new JsonDocumentOptions { AllowDuplicateProperties = false }, token);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
            bool plan = root.TryGetProperty("wiringDraft", out var data);
            if (!plan) data = root;
            if (data.ValueKind != JsonValueKind.Object || !HasText(data, "boardProfileKey") ||
                !data.TryGetProperty("nodes", out var nodes) || nodes.ValueKind != JsonValueKind.Array ||
                !data.TryGetProperty("connections", out var connections) || connections.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException();
            var draft = data.Deserialize<EmbeddedWiringDraft>(options) ?? throw new InvalidDataException();
            if (plan && (!HasText(root, "boardProfileKey") || !Keys.Equals(root.GetProperty("boardProfileKey").GetString(), draft.BoardProfileKey)))
                throw new InvalidDataException();

            // Missing identifiers would otherwise inherit workbench defaults or silently join an unrelated node.
            foreach (var item in nodes.EnumerateArray())
                if (!HasText(item, "id") || !HasText(item, "kind")) throw new InvalidDataException();
            var byId = new Dictionary<string, EmbeddedWiringNode>(Keys);
            foreach (var node in draft.Nodes)
            {
                token.ThrowIfCancellationRequested();
                if (node == null || string.IsNullOrWhiteSpace(node.Id) || node.Id.Trim() != node.Id || !byId.TryAdd(node.Id, node))
                    throw new InvalidDataException();
            }
            var ids = new HashSet<string>(Keys);
            foreach (var item in connections.EnumerateArray())
                if (!HasText(item, "id") || !ids.Add(item.GetProperty("id").GetString()!.Trim()) || !HasText(item, "protocolKey"))
                    throw new InvalidDataException();

            // A short file can reference the same long endpoint thousands of times.
            // Bound the text expanded by validation and rendering to the host's document budget.
            long expanded = 0;
            foreach (var connection in draft.Connections)
            {
                foreach (var id in new[] { connection.SourceNodeId, connection.TargetNodeId })
                {
                    if (id == null || !byId.TryGetValue(id, out var endpoint)) continue;
                    expanded += endpoint.Id.Length + (endpoint.Label?.Length ?? 0) + (endpoint.PinKey?.Length ?? 0);
                    if (expanded > MaximumBytes) throw new InvalidDataException();
                }
            }

            var profile = await boards.GetBoardProfileAsync(draft.BoardProfileKey, token) ?? throw new InvalidDataException();
            var result = await wiring.ValidateAsync(new() { Draft = draft }, token);
            var pins = PinLayout(profile.Pins);
            var assignments = new List<EmbeddedPinAssignment>();
            if (plan && root.TryGetProperty("pinAssignments", out var rows) && rows.ValueKind == JsonValueKind.Array)
                foreach (var row in rows.EnumerateArray())
                    if (HasText(row, "pinKey") && HasText(row, "protocolKey") && HasText(row, "function") &&
                        row.TryGetProperty("gpio", out var gpio) && gpio.ValueKind == JsonValueKind.Number)
                        assignments.Add(row.Deserialize<EmbeddedPinAssignment>(options) ?? throw new InvalidDataException());
            var handlers = assignments.ToLookup(a => a.PinKey, Keys);
            var perWire = result.Findings.Where(f => f.ConnectionId != null).ToLookup(f => f.ConnectionId!, Keys);
            var perPin = result.Findings.Where(f => f.ConnectionId == null && !string.IsNullOrWhiteSpace(f.PinKey))
                .ToLookup(f => f.PinKey, Keys);
            var traces = new List<Wire>();
            foreach (var wire in draft.Connections)
            {
                token.ThrowIfCancellationRequested();
                var from = byId.GetValueOrDefault(wire.SourceNodeId ?? "");
                var to = byId.GetValueOrDefault(wire.TargetNodeId ?? "");
                var boardPin = from == null || to == null || IsPin(from) == IsPin(to) ? null : IsPin(from) ? from : to;
                var peer = boardPin == from ? to : from;
                var findings = perWire[wire.Id].ToList();
                var key = boardPin?.PinKey?.Trim() ?? "";
                findings.AddRange(perPin[key]);
                var pin = pins.FirstOrDefault(p => Keys.Equals(p.Key, key));
                if (boardPin != null && !string.IsNullOrWhiteSpace(boardPin.PartKey) && !Keys.Equals(boardPin.PartKey, profile.Key))
                {
                    pin = null;
                    findings.Add(new("Danger", "PROFILE_CONFLICT", "The pin node names a different board."));
                }
                var sensor = boardPin != null && peer != null && Keys.Equals(peer.Kind, "Sensor") ? peer : null;
                EmbeddedPinAssignment? handler = null;
                if (pin != null && sensor != null)
                {
                    var gpio = profile.Pins.First(p => Keys.Equals(p.PinKey, pin.Key)).Gpio;
                    var matches = handlers[key].Where(a => a.Gpio == gpio && Keys.Equals(a.ProtocolKey, wire.ProtocolKey) &&
                        Keys.Equals(a.BusKey ?? "", wire.BusKey ?? "") && Keys.Equals(a.SensorKey, sensor.Id)).Take(2).ToList();
                    if (matches.Count == 1) handler = matches[0];
                }
                traces.Add(new(wire.Id, Label(from), Label(to), Label(boardPin == null ? from : peer), wire.ProtocolKey, wire.BusKey ?? "", pin,
                    sensor == null ? null : Label(sensor), handler?.Function, handler?.Metric, findings));
            }

            string? transport = null;
            if (plan && root.TryGetProperty("protocolBindings", out var bindings) && bindings.ValueKind == JsonValueKind.Array)
            {
                foreach (var binding in bindings.EnumerateArray())
                    if (HasText(binding, "role") && binding.GetProperty("role").GetString() == "TelemetryTransport" &&
                        HasText(binding, "capabilityKey") && binding.GetProperty("capabilityKey").GetString() == "embedded.sensor.telemetry.publish" &&
                        HasText(binding, "protocolKey") && HasText(binding, "targetController") && HasText(binding, "targetMethod"))
                    {
                        if (transport != null)
                        {
                            transport = null;
                            break;
                        }
                        transport = $"{binding.GetProperty("protocolKey").GetString()} → {binding.GetProperty("targetController").GetString()}.{binding.GetProperty("targetMethod").GetString()}";
                    }
            }
            return new(profile.DisplayName, profile.Key, result.Status, pins, traces.ToArray(), transport, result.Findings);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("FirmwareProjectionService.ReadAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool HasText(JsonElement value, string name)
    {
        try
        {
            return value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty(name, out var item) && item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("FirmwareProjectionService.HasText failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private bool IsPin(EmbeddedWiringNode? node)
    {
        try
        {
            return Keys.Equals(node?.Kind, "BoardPin");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("FirmwareProjectionService.IsPin failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private string Label(EmbeddedWiringNode? node)
    {
        try
        {
            return node == null ? "Missing endpoint" :
        string.IsNullOrWhiteSpace(node.Label) ? node.Id : node.Label;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("FirmwareProjectionService.Label failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Pin[] PinLayout(List<EmbeddedBoardPinProfile> pins)
    {
        try
        {
            if (pins.Count == 0) return [];
            var left = pins.Min(p => p.CanvasX);
            var top = pins.Min(p => p.CanvasY);
            var width = Math.Max(1, pins.Max(p => p.CanvasX) - left);
            var height = Math.Max(1, pins.Max(p => p.CanvasY) - top);
            return pins.Select(p => new Pin(p.PinKey, p.Label, 215 + (int)Math.Round((p.CanvasX - left) * 112 / width),
                20 + (int)Math.Round((p.CanvasY - top) * 148 / height))).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("FirmwareProjectionService.PinLayout failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
