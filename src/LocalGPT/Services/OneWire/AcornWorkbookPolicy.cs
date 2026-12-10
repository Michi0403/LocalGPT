using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.OneWire;

/// <summary>Selects deterministic construction for approved typed workbooks through the advertised PublisherStudio capability.</summary>
public sealed class AcornWorkbookPolicy
{
    internal const string Revision = "acorn/workbook-configured-v1";
    internal const string Verifier = "publisherstudio.xlsx-typed-v1";

    internal string Hash(JsonElement value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));

    internal bool SupportsWorkbook(OneWireCapabilityDescriptor capability)
    {
        try
        {
            using var schema = JsonDocument.Parse(capability.ParameterSchemaJson);
            return schema.RootElement.ValueKind == JsonValueKind.Object &&
                schema.RootElement.TryGetProperty("properties", out var properties) &&
                properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty("workbook", out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal AcornDecision Decide(Guid operationId, string peerId, JsonElement workbook) =>
        new(operationId, Revision, "construct", "native-workbook",
            "The reviewed input contains typed cells. Use the connected receiver's native workbook builder and require a verified XLSX.",
            new AcornDeliveryContract(operationId, PublisherDocumentDeliveryStore.Capability, peerId, Verifier, Hash(workbook)), 1);

    internal bool TryGetWorkbook(JsonElement parameters, out JsonElement workbook)
    {
        workbook = default;
        return parameters.ValueKind == JsonValueKind.Object &&
            parameters.TryGetProperty("workbook", out workbook) && workbook.ValueKind == JsonValueKind.Object;
    }
}
