using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.Benchmarking;

// Post-run calibration diagnostic only. The independently transcribed movements contain no final answers.
// This code cannot submit a proposal, revise a response, or supply a model with a scoring key.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record StockLedger(string ScenarioSha256, StockSheet[] Cases);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record StockMovement(string Item, [property: JsonRequired] int Opening,
    [property: JsonRequired] int Received, [property: JsonRequired] int Issued);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed partial record StockSheet(string Family, string SheetName, string[] Headers, string TotalLabel, StockMovement[] Items)
{
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Family) || string.IsNullOrWhiteSpace(SheetName) || string.IsNullOrWhiteSpace(TotalLabel)
            || Headers is not { Length: 2 } || Headers.Any(string.IsNullOrWhiteSpace) || Items is not { Length: >= 1 and <= 254 }
            || Items.Any(x => x is null || string.IsNullOrWhiteSpace(x.Item) || x.Opening < 0 || x.Received < 0 || x.Issued < 0)
            || Items.DistinctBy(x => x.Item, StringComparer.Ordinal).Count() != Items.Length)
            throw new InvalidDataException("Invalid stock ledger.");
    }

    internal JsonElement Movements() => JsonSerializer.SerializeToElement(Items.Select(item =>
        new object[] { item.Item, item.Opening, item.Received, item.Issued }));

    // Only called on proposals that already passed the production typed workbook checks.
    internal string Diagnose(JsonElement workbook)
    {
        var faults = new List<string>();
        var rows = workbook.GetProperty("rows").EnumerateArray().ToArray();
        if (workbook.GetProperty("sheetName").GetString() != SheetName) faults.Add("worksheet name");
        if (rows.Length != Items.Length + 2 || rows.Any(row => row.GetArrayLength() != 2))
            faults.Add("layout");
        else
        {
            bool Text(JsonElement cell, string text) => cell.ValueKind == JsonValueKind.String && cell.ValueEquals(text);
            if (!Text(rows[0][0], Headers[0]) || !Text(rows[0][1], Headers[1]) || !Text(rows[^1][0], TotalLabel)
                || Items.Where((item, index) => !Text(rows[index + 1][0], item.Item)).Any())
                faults.Add("labels or order");
            else
            {
                for (var index = 0; index < Items.Length; index++)
                {
                    var item = Items[index];
                    var cell = rows[index + 1][1];
                    if (cell.ValueKind != JsonValueKind.Number || !cell.TryGetDecimal(out var count))
                        faults.Add($"row {index + 2} type");
                    else if (count != (decimal)item.Opening + item.Received - item.Issued)
                    {
                        var difference = count == 0 ? "zero" :
                            count == item.Received ? "received amount only" :
                            count == item.Opening ? "unchanged" :
                            count == (decimal)item.Opening - item.Received + item.Issued ? "reversed delta" : "other quantity";
                        faults.Add($"row {index + 2} {difference}");
                    }
                }
            }
            var sum = rows[^1][1];
            if (sum.ValueKind != JsonValueKind.Object || !sum.TryGetProperty("sum", out var range)
                || !Text(range, FormattableString.Invariant($"B2:B{Items.Length + 1}")))
                faults.Add("total formula");
        }
        return faults.Count == 0 ? "matched" : string.Join(" + ", faults);
    }
}

internal sealed class StockLedgerReplay
{
    /// <summary>Reports failures without recording request or document contents.</summary>
    private readonly ILogger diagnosticLogger;
    private readonly StockSheet[] sheets;
    private readonly Dictionary<(int Case, string Finding), int> counts = [];

    internal StockLedgerReplay(ILogger diagnosticLogger, StockLedger ledger, NutsBenchmarkScenario scenario)
    {
        this.diagnosticLogger = diagnosticLogger;
        if (scenario.HeldOut || ledger.Cases is not { Length: > 0 } || ledger.Cases.Length != scenario.Cases.Count)
            throw new InvalidDataException("Stock ledger diagnostics require a matching calibration scenario.");
        sheets = ledger.Cases;
        for (var i = 0; i < sheets.Length; i++)
        {
            if (sheets[i] is null || sheets[i].Family != scenario.Cases[i].Family)
                throw new InvalidDataException("Stock ledger case order disagrees with the scenario.");
            sheets[i].Validate();
        }
    }

    internal void Record(int index, JsonElement workbook, bool exact)
    {
        try
        {
            var finding = sheets[index].Diagnose(workbook);
            if ((finding == "matched") != exact)
                throw new InvalidDataException("The independent movement check and the saved score disagree.");
            counts[(index, finding)] = counts.GetValueOrDefault((index, finding)) + 1;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockLedgerReplay.Record failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Write(TextWriter writer)
    {
        try
        {
            writer.WriteLine($"Offline stock ledger: {counts.Values.Sum()} reviewable proposals. No repair or dispatch.");
            foreach (var (key, count) in counts.OrderBy(pair => pair.Key.Case).ThenBy(pair => pair.Key.Finding, StringComparer.Ordinal))
                writer.WriteLine($"  Case {key.Case + 1}: {key.Finding} {count}");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockLedgerReplay.Write failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
