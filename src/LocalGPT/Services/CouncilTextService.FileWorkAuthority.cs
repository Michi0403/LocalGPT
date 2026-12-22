using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Services;

public sealed partial class CouncilTextService
{
    /// <summary>Omits the coordinator's collection clock from governed prompts while preserving its original receipt and all observations.</summary>
    internal string FileWorkAuthorityForModel(string json, bool governed, bool sharedContract = false)
    {
        try
        {
            if (!governed || !json.Contains("\"CapturedAtUtc\"", StringComparison.Ordinal)) return json;
            try
            {
                if (JsonNode.Parse(json) is not JsonObject root) return json;
                var authority = sharedContract ? root["TechnicalAuthority"] as JsonObject : root;
                if (authority?["Kind"] is not JsonValue kind || !kind.TryGetValue<string>(out var name) ||
                    name != "CoordinatorTechnicalEvidence" || !authority.Remove("CapturedAtUtc")) return json;
                return root.ToJsonString();
            }
            catch (JsonException)
            {
                // Existing architect-supplied contracts can contain plain text, including JSON fragments.
                return json;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            serviceLogger.LogError("CouncilTextService.FileWorkAuthorityForModel failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
