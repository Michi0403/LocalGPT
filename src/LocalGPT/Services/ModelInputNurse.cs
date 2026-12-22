using LocalGPT.BusinessObjects;
using System.Globalization;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>Proposes bounded, lossless corrections for model-generated read arguments. The registry must revalidate every proposal.</summary>
/// <param name="logger">The calling operation's diagnostic sink. Never receives argument values.</param>
internal sealed class ModelInputNurse(ILogger logger)
{
    /// <summary>Accepts one object with exact schema names. Only presentation and paging scalar types may change.</summary>
    /// <param name="schema">The trusted local descriptor schema.</param>
    /// <param name="parameters">The original proposal, retained by the caller.</param>
    /// <returns>A corrected copy and non-sensitive evidence codes, or no proposal.</returns>
    internal (JsonElement Value, string[] Codes)? Propose(string? schema, JsonElement parameters)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(schema) || parameters.ValueKind != JsonValueKind.Object ||
                parameters.GetPropertyCount() is 0 or > 64 || parameters.GetRawText().Length > 32768) return null;
            using var contract = JsonDocument.Parse(schema, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = contract.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("properties", out var fields) ||
                fields.ValueKind != JsonValueKind.Object) return null;
            var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            var codes = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var member in parameters.EnumerateObject())
            {
                if (!values.TryAdd(member.Name, member.Value) ||
                    !fields.TryGetProperty(member.Name, out var field) || field.ValueKind != JsonValueKind.Object ||
                    member.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array) return null;
                if (member.Value.ValueKind != JsonValueKind.String ||
                    !field.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) continue;

                var text = member.Value.GetString();
                if (type.GetString() == "integer" && member.Name is
                    "page" or "pageSize" or "take" or "skip" or "limit" or "offset" or "offsetCharacters" or "maximumCharacters" &&
                    int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number) &&
                    number.ToString(CultureInfo.InvariantCulture) == text)
                {
                    values[member.Name] = JsonSerializer.SerializeToElement(number);
                    codes.Add("QuotedInteger");
                }
                else if (type.GetString() == "boolean" && member.Name is "bold" or "dim" or "invert" &&
                    text is "true" or "false")
                {
                    values[member.Name] = JsonSerializer.SerializeToElement(text == "true");
                    codes.Add("QuotedBoolean");
                }
            }
            return codes.Count == 0 ? null : (JsonSerializer.SerializeToElement(values), codes.ToArray());
        }
        catch (JsonException)
        {
            logger.LogWarning("Skipped model argument correction for an unreadable contract.");
            return null;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogError("Model argument correction failed ({FailureType}).", failure.GetType().Name);
            throw;
        }
    }

    /// <summary>Reads work orders without treating an echoed evidence manifest as instructions.</summary>
    /// <param name="proposal">Duplicate-free reply members from the file-work parser.</param>
    /// <param name="unwrapped">Whether the reply used an extra repairs envelope.</param>
    /// <returns>Work orders for validation by the existing draft gateway.</returns>
    internal Dictionary<string, string> WorkOrders(Dictionary<string, JsonElement> proposal, out bool unwrapped)
    {
        try
        {
            unwrapped = proposal.Count == 1 && proposal.TryGetValue("repairs", out var body) && body.ValueKind == JsonValueKind.Object;
            if (unwrapped)
                proposal = proposal["repairs"].Deserialize<Dictionary<string, JsonElement>>(
                    new JsonSerializerOptions { AllowDuplicateProperties = false }) ?? throw new ModelInputException();
            var orders = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (path, value) in proposal)
            {
                if (string.IsNullOrWhiteSpace(path) || path.Equals("CompletedFiles", StringComparison.OrdinalIgnoreCase) ||
                    path.Equals("BuildEvidence", StringComparison.OrdinalIgnoreCase) || value.ValueKind != JsonValueKind.String ||
                    value.GetString() is not { } work || string.IsNullOrWhiteSpace(work) ||
                    work.Trim() is { Length: 64 } digest && digest.All(Uri.IsHexDigit) || !orders.TryAdd(path, work))
                    throw new ModelInputException();
            }
            if (orders.Count == 0) throw new ModelInputException();
            return new Dictionary<string, string>(orders, StringComparer.Ordinal);
        }
        catch (JsonException)
        {
            logger.LogWarning("Rejected an ambiguous repair response before opening a draft.");
            throw;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogError("Reading repair proposals failed ({FailureType}).", failure.GetType().Name);
            throw;
        }
    }
}
