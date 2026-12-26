using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.OneWire;

/// <summary>Selects deterministic construction for approved typed workbooks through the advertised PublisherStudio capability.</summary>
public sealed partial class AcornWorkbookPolicy
{
    internal const string Revision = "acorn/workbook-configured-v2";
    internal const string Verifier = "publisherstudio.xlsx-typed-v1";
    internal const string ProposalInstruction = """
        Prepare the final workbook cells for LocalGPT to validate and send for human review.
        Answer with exactly one JSON object with two properties, sheetName and rows.
        Rows is an array of arrays. The header occupies Excel row 1 and the first data row is Excel row 2. Preserve numeric cell types.
        For a SUM use one cell object like {"sum":"B2:B3"} with an uppercase same-sheet range containing only literal numbers.
        Do not include headers, blank cells or other formulas in the range. A string such as "=SUM(B2:B3)" is only text.
        Example of the format: {"sheetName":"Inventory","rows":[["Item","Count"],["A",2],["B",3],["Total",{"sum":"B2:B3"}]]}.
        Preserve the user's exact worksheet name, including spaces and capitalization. Use the user request's actual values. Return the JSON alone. The application handles the editor, tool calls and approvals.
        """;

    internal string Hash(JsonElement value)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.Hash failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool SupportsWorkbook(OneWireCapabilityDescriptor capability)
    {
        try
        {
            try
            {
                using var schema = JsonDocument.Parse(capability.ParameterSchemaJson);
                return schema.RootElement.ValueKind == JsonValueKind.Object &&
                    schema.RootElement.TryGetProperty("properties", out var properties) &&
                    properties.ValueKind == JsonValueKind.Object && properties.TryGetProperty("workbook", out _);
            }
            catch (Exception error) when (error is JsonException or InvalidOperationException)
            {
                return false;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.SupportsWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal AcornDecision Decide(Guid operationId, string peerId, JsonElement workbook)
    {
        try
        {
            if (!TryMeasureWorksheet(workbook, out var expected))
                throw new InvalidDataException("A verified workbook requires supported typed rows and numeric SUM ranges.");
            var contract = new AcornDeliveryContract(operationId, PublisherDocumentDeliveryStore.Capability, peerId, Verifier, Hash(workbook))
            {
                ExpectedWorksheetSha256 = expected
            };
            return new(operationId, Revision, "construct", "native-workbook",
                "Build the approved workbook in PublisherStudio. Reopen the returned XLSX and check its cells and totals in LocalGPT.",
                contract, 1);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.Decide failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Prepare typed cells for a user-selected workbook. Never interpret Council commentary as CSV.</summary>
    /// <param name="goal">Original request, including the selected output format.</param>
    /// <param name="result">The completed Council proposal, before presentation formatting.</param>
    /// <param name="workbook">Cells for the two existing approval screens. No document is dispatched here.</param>
    /// <returns>True when the worksheet can be constructed and checked by the receiver.</returns>
    internal bool TryPrepareChatWorkbook(string goal, MultiModelCouncilResult result, out JsonElement workbook)
    {
        try
        {
            workbook = default;
            if (!string.IsNullOrWhiteSpace(result.FailureCode) || result.UserPoll != null) return false;
            var valid = TryReadResultCandidate(result, out var proposed) && CanSubmitCells(proposed);
            // An explicit two-column list is also a source of verifiable rows. Preserve literal
            // values even when a small model echoed the example or replaced a formula with text.
            if (TryReadCountTable(goal, out var table))
            {
                if (!valid || !JsonElement.DeepEquals(table.GetProperty("rows"), proposed.GetProperty("rows")))
                    diagnosticLogger.LogInformation("Prepared the explicit two-column data for workbook review.");
                workbook = table;
                return true;
            }
            if (!valid) return false;
            workbook = proposed;
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            diagnosticLogger.LogError("Workbook review failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Read a complete instruction with two named columns, labelled amounts and a requested sum.</summary>
    /// <param name="input">User-authored input only. Reject partial matches, extra instructions and ambiguous amounts.</param>
    /// <param name="table">Typed worksheet with a native sum over the actual data range.</param>
    /// <returns>True only for a complete, validated table.</returns>
    private bool TryReadCountTable(string input, out JsonElement table)
    {
        try
        {
            table = default;
            if (input.Length > 16000) return false;
            const RegexOptions options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;
            const string label = @"[\p{L}][\p{L}\p{M} '\-]*";
            var spec = Regex.Match(input.Trim(),
                @"^(?:create|make|build|generate)\s+(?:an?\s+)?(?:[\p{L}\-]+\s+)*(?:workbook|spreadsheet|excel sheet)\s+with columns\s+" +
                "(?<first>" + label + @")\s+and\s+(?<second>" + label + @")\.\s*(?:enter|include|add)\s+(?<items>.+?)\.\s*" +
                @"(?:add|include|calculate)\s+(?:a\s+)?total\.?(?:\s+Deliver the result as a \.xlsx file\.)?$", options);
            if (!spec.Success) return false;
            var first = spec.Groups["first"].Value.Trim();
            var second = spec.Groups["second"].Value.Trim();
            if (first.Contains(" and ", StringComparison.OrdinalIgnoreCase) || second.Contains(" and ", StringComparison.OrdinalIgnoreCase))
                return false;
            var rows = new List<object[]> { new object[] { first, second } };
            foreach (var item in Regex.Split(spec.Groups["items"].Value, @"\s*[,;]\s*(?:and\s+)?|\s+and\s+", options))
            {
                var cell = Regex.Match(item.Trim(), "^(?<key>" + label + @")\s+(?<amount>-?[0-9]+(?:\.[0-9]+)?)$", options);
                if (!cell.Success || rows.Count > 254 ||
                    !decimal.TryParse(cell.Groups["amount"].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture, out var value)) return false;
                rows.Add([cell.Groups["key"].Value.Trim(), value]);
            }
            rows.Add(["Total", new { sum = FormattableString.Invariant($"B2:B{rows.Count}") }]);
            var candidate = JsonSerializer.SerializeToElement(new { sheetName = "Summary", rows });
            if (!CanSubmitCells(candidate)) return false;
            table = candidate;
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            diagnosticLogger.LogError("Explicit workbook table validation failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    internal bool TryReadResultCandidate(MultiModelCouncilResult result, out JsonElement workbook)
    {
        try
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.TryReadResultCandidate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool TryReadCandidate(string? answer, out JsonElement workbook)
    {
        try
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.TryReadCandidate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // The operator owns the optional tab name. Keep the model's cells intact and bind
    // the final name before the first approval, input hash or delivery is created.
    internal bool TryBindWorksheetName(JsonElement context, JsonElement proposed, out JsonElement workbook)
    {
        try
        {
            workbook = proposed;
            var replace = context.TryGetProperty("ExactWorksheetName", out var value);
            if (replace && (value.ValueKind != JsonValueKind.String ||
                context.EnumerateObject().Count(p => p.NameEquals("ExactWorksheetName")) != 1))
                return false;
            try
            {
                var name = (replace ? value : proposed.GetProperty("sheetName")).GetString()!;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 31 || name.StartsWith('\'') || name.EndsWith('\'') ||
                    name.IndexOfAny(['\\', '/', '?', ':', '*', '[', ']']) >= 0 || name.Any(char.IsControl))
                    return false;
                XmlConvert.VerifyXmlChars(name);
                if (replace)
                    workbook = JsonSerializer.SerializeToElement(new { sheetName = name, rows = proposed.GetProperty("rows") });
                return true;
            }
            catch (Exception error) when (error is XmlException or InvalidOperationException or JsonException)
            {
                return false;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.TryBindWorksheetName failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Keep the proposal-envelope learning verdict separate. Only request approval for inputs
    // the typed-v1 receiver can construct. PublisherStudio still builds and verifies the file.
    internal bool CanSubmitCells(JsonElement workbook)
    {
        try
        {
            return TryMeasureWorksheet(workbook, out _);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.CanSubmitCells failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool TryMeasureWorksheet(JsonElement workbook, out string? digest)
    {
        try
        {
            digest = null;
            if (workbook.ValueKind != JsonValueKind.Object || workbook.EnumerateObject().Count() != 2 ||
                !workbook.TryGetProperty("sheetName", out var name) || name.ValueKind != JsonValueKind.String ||
                !workbook.TryGetProperty("rows", out var table) || table.ValueKind != JsonValueKind.Array ||
                table.GetArrayLength() is < 1 or > 256)
                return false;
            var rows = table.EnumerateArray().ToArray();
            if (rows.Any(row => row.ValueKind != JsonValueKind.Array || row.GetArrayLength() is < 1 or > 64) ||
                rows.Sum(row => row.GetArrayLength()) > 8192)
                return false;
            // Index only the bounded rows. JsonElement array lookups scan nested objects.
            var cells = rows.Select(row => row.EnumerateArray().ToArray()).ToArray();
            var usable = false;
            try
            {
                using var sheet = new WorksheetDigest(name.GetString()!, rows.Length, cells.Max(row => row.Length));
                for (var y = 0; y < cells.Length; y++)
                for (var x = 0; x < cells[y].Length; x++)
                {
                    var cell = cells[y][x];
                    if (cell.ValueKind == JsonValueKind.Null) continue;
                    var address = Address(y + 1, x + 1);
                    switch (cell.ValueKind)
                    {
                        case JsonValueKind.String:
                            var text = cell.GetString()!;
                            if (text.Length > 32767)
                                return false;
                            XmlConvert.VerifyXmlChars(text);
                            usable |= !string.IsNullOrWhiteSpace(text);
                            sheet.Append(address, "inlineStr", text);
                            break;
                        case JsonValueKind.True:
                        case JsonValueKind.False:
                            usable = true;
                            sheet.Append(address, "b", cell.GetBoolean() ? "1" : "0");
                            break;
                        case JsonValueKind.Number:
                            if (!cell.TryGetDecimal(out var number) || !FitsExcel(number))
                                return false;
                            usable = true;
                            sheet.Append(address, "n", ExcelNumber(number));
                            break;
                        case JsonValueKind.Object:
                            if (cell.EnumerateObject().Count() != 1 || !cell.TryGetProperty("sum", out var sum) ||
                                sum.ValueKind != JsonValueKind.String || !TryTotal(sum.GetString()!, cells, out var total))
                                return false;
                            sheet.Append(address, "n", ExcelNumber(total), $"SUM({sum.GetString()})");
                            break;
                        default:
                            return false;
                    }
                }
                if (usable) digest = sheet.Finish();
                return usable;
            }
            catch (Exception error) when (error is XmlException or InvalidOperationException or OverflowException)
            {
                return false;
            }

            string ExcelNumber(decimal value) => ((double)value).ToString("G15", CultureInfo.InvariantCulture);

            bool FitsExcel(decimal value) =>
                decimal.TryParse(ExcelNumber(value), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out var saved) && saved == value;

            bool TryTotal(string range, JsonElement[][] rows, out decimal total)
            {
                total = 0m;
                var split = range.IndexOf(':');
                if (split < 0 || range.Length > 11 ||
                    !TryAddress(range.AsSpan(0, split), out var top, out var left) ||
                    !TryAddress(range.AsSpan(split + 1), out var bottom, out var right) ||
                    top > bottom || left > right || bottom > rows.Length)
                    return false;
                for (var y = top; y <= bottom; y++)
                {
                    var row = rows[y - 1];
                    if (right > row.Length)
                        return false;
                    for (var x = left; x <= right; x++)
                    {
                        var literal = row[x - 1];
                        if (literal.ValueKind != JsonValueKind.Number || !literal.TryGetDecimal(out var number))
                            return false;
                        total += number;
                    }
                }
                return FitsExcel(total);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.TryMeasureWorksheet failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool TryAddress(ReadOnlySpan<char> address, out int row, out int column)
    {
        try
        {
            row = column = 0;
            while (column <= 64 && !address.IsEmpty && char.IsAsciiLetterUpper(address[0]))
            {
                column = column * 26 + address[0] - 'A' + 1;
                address = address[1..];
            }
            return column is >= 1 and <= 64 && address.Length is >= 1 and <= 3 &&
                address[0] != '0' && !address.ContainsAnyExceptInRange('0', '9') &&
                int.TryParse(address, NumberStyles.None, CultureInfo.InvariantCulture, out row) && row is >= 1 and <= 256;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.TryAddress failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool TryGetWorkbook(JsonElement parameters, out JsonElement workbook)
    {
        try
        {
            workbook = default;
            return parameters.ValueKind == JsonValueKind.Object &&
                parameters.TryGetProperty("workbook", out workbook) && workbook.ValueKind == JsonValueKind.Object;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.TryGetWorkbook failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
