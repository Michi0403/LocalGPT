using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.OneWire;

/// <summary>Selects deterministic construction for approved typed workbooks through the advertised PublisherStudio capability.</summary>
public sealed class AcornWorkbookPolicy
{
    internal const string Revision = "acorn/workbook-configured-v1";
    internal const string Verifier = "publisherstudio.xlsx-typed-v1";
    internal const string ProposalInstruction = """
        Prepare the final workbook cells for LocalGPT to validate and send for human review.
        Answer with exactly one JSON object with two properties, sheetName and rows.
        Rows is an array of arrays. The header occupies Excel row 1 and the first data row is Excel row 2. Preserve numeric cell types.
        A same-sheet SUM is a cell object like {"sum":"B2:B3"} when its two input values are in column B on Excel rows 2 and 3.
        Example of the format: {"sheetName":"Inventory","rows":[["Item","Count"],["A",2],["B",3],["Total",{"sum":"B2:B3"}]]}.
        Preserve the user's exact worksheet name, including spaces and capitalization. Use the user request's actual values. Return the JSON alone. The application handles the editor, tool calls and approvals.
        """;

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

    internal bool TryReadResultCandidate(MultiModelCouncilResult result, out JsonElement workbook)
    {
        var answer = result.FinalAnswer.Trim();
        if (TryReadCandidate(answer, out workbook))
            return true;

        // Only undo presentation encoding when a successful provider step supplied this exact final answer.
        // A raw cell may intentionally contain entity-like text, which must survive unchanged.
        return result.Steps.Any(step => step.VisibleContentHtmlEncoded && string.IsNullOrWhiteSpace(step.Error) &&
                string.Equals(step.VisibleContent.Trim(), answer, StringComparison.Ordinal)) &&
            TryReadCandidate(WebUtility.HtmlDecode(answer), out workbook);
    }

    internal bool TryReadCandidate(string? answer, out JsonElement workbook)
    {
        workbook = default;
        if (string.IsNullOrWhiteSpace(answer))
            return false;
        var text = answer.Trim();
        if (text.StartsWith("```", StringComparison.Ordinal))
        {
            var firstLineEnd = text.IndexOf('\n');
            var lastLineStart = text.LastIndexOf('\n');
            if (firstLineEnd < 3 || lastLineStart <= firstLineEnd ||
                text[(lastLineStart + 1)..].Trim() != "```")
                return false;
            var language = text[3..firstLineEnd].Trim();
            if (language.Length != 0 && !language.Equals("json", StringComparison.OrdinalIgnoreCase))
                return false;
            text = text[(firstLineEnd + 1)..lastLineStart];
        }

        try
        {
            using var parsed = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            var candidate = parsed.RootElement;
            if (candidate.ValueKind != JsonValueKind.Object || candidate.EnumerateObject().Count() != 2 ||
                !candidate.TryGetProperty("sheetName", out var name) || name.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(name.GetString()) || !candidate.TryGetProperty("rows", out var rows) ||
                rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() is < 1 or > 256 ||
                rows.EnumerateArray().Any(row => row.ValueKind != JsonValueKind.Array || row.GetArrayLength() is < 1 or > 64))
                return false;
            workbook = candidate.Clone();
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    // The operator owns the optional tab name. Keep the model's cells intact and bind
    // the final name before the first approval, input hash or delivery is created.
    internal bool TryBindWorksheetName(JsonElement context, JsonElement proposed, out JsonElement workbook)
    {
        workbook = proposed;
        if (!context.TryGetProperty("ExactWorksheetName", out var value))
            return true;
        if (value.ValueKind != JsonValueKind.String ||
            context.EnumerateObject().Count(p => p.NameEquals("ExactWorksheetName")) != 1)
            return false;
        var name = value.GetString()!;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 31 || name.StartsWith('\'') || name.EndsWith('\'') ||
            name.IndexOfAny(['\\', '/', '?', ':', '*', '[', ']']) >= 0 || name.Any(char.IsControl))
            return false;
        workbook = JsonSerializer.SerializeToElement(new { sheetName = name, rows = proposed.GetProperty("rows") });
        return true;
    }

    internal bool TryGetWorkbook(JsonElement parameters, out JsonElement workbook)
    {
        workbook = default;
        return parameters.ValueKind == JsonValueKind.Object &&
            parameters.TryGetProperty("workbook", out workbook) && workbook.ValueKind == JsonValueKind.Object;
    }
}
