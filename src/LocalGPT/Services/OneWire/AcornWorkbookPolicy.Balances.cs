using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LocalGPT.Services.OneWire;

/// <summary>Reviews reconstructed stock balances against workbook data.</summary>
public sealed partial class AcornWorkbookPolicy(ILogger diagnosticLogger)
{
    // Only the signed editor context supplies movements. An authored worksheet cannot supply its own checks.
    internal bool TryReviewBalances(JsonElement movements, JsonElement proposed, out JsonElement reviewed,
        out string[] changedCells)
    {
        try
        {
            reviewed = default;
            changedCells = [];
            if (movements.ValueKind != JsonValueKind.Array || movements.GetArrayLength() is < 1 or > 254 ||
                !CanSubmitCells(proposed))
                return false;

            var rows = proposed.GetProperty("rows").EnumerateArray().ToArray();
            if (rows.Length != movements.GetArrayLength() + 2 || rows.Any(row => row.GetArrayLength() < 2) ||
                Label(rows[0][0]).Length == 0 || Label(rows[0][1]).Length == 0 || Label(rows[^1][0]).Length == 0)
                return false;

            var balances = new List<long>();
            var labels = new HashSet<string>(StringComparer.Ordinal);
            foreach (var movement in movements.EnumerateArray())
            {
                if (movement.ValueKind != JsonValueKind.Array || movement.GetArrayLength() != 4)
                    return false;
                var label = Label(movement[0]);
                var row = rows[balances.Count + 1];
                if (label.Length is < 1 or > 120 || !labels.Add(label) || Label(row[0]) != label ||
                    row[1].ValueKind != JsonValueKind.Number || !Quantity(movement[1], out var opening) ||
                    !Quantity(movement[2], out var added) || !Quantity(movement[3], out var removed))
                    return false;
                balances.Add((long)opening + added - removed);
            }

            // Make at most one copy and change only the numeric column and its total. Never infer a missing item.
            var range = FormattableString.Invariant($"B2:B{balances.Count + 1}");
            var total = rows[^1][1];
            if (total.ValueKind is not (JsonValueKind.Number or JsonValueKind.Object)) return false;
            var changes = new List<string>();
            JsonNode? revised = null;
            for (var index = 0; index < balances.Count; index++)
            {
                if (rows[index + 1][1].GetDecimal() == balances[index]) continue;
                Change(index + 1, JsonValue.Create(balances[index])!);
            }
            if (total.ValueKind != JsonValueKind.Object || !total.GetProperty("sum").ValueEquals(range))
                Change(rows.Length - 1, new JsonObject { ["sum"] = range });

            reviewed = revised is null ? proposed : JsonSerializer.SerializeToElement(revised);
            changedCells = changes.ToArray();
            var checkedRows = reviewed.GetProperty("rows").EnumerateArray().ToArray();
            return CanSubmitCells(reviewed) && checkedRows[^1][1].GetProperty("sum").ValueEquals(range) &&
                balances.Select((balance, index) => checkedRows[index + 1][1].GetDecimal() == balance).All(matches => matches);

            void Change(int row, JsonNode replacement)
            {
                revised ??= JsonNode.Parse(proposed.GetRawText())!;
                revised["rows"]![row]![1] = replacement;
                changes.Add("B" + (row + 1).ToString(CultureInfo.InvariantCulture));
            }

            string Label(JsonElement cell) => cell.ValueKind == JsonValueKind.String
                ? string.Join(' ', cell.GetString()!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                : string.Empty;

            bool Quantity(JsonElement cell, out int value)
            {
                value = 0;
                return cell.ValueKind == JsonValueKind.Number && cell.TryGetInt32(out value) && value >= 0;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("AcornWorkbookPolicy.TryReviewBalances failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
