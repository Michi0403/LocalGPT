using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

// Derive the target solely from the independent ledger. Do not feed the answer or scoring digest to the policy.
internal sealed record StockWorksheetReference(string Sha256, JsonElement Movements)
{
    internal static StockWorksheetReference Create(StockSheet sheet)
    {
        sheet.Validate();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var rows = sheet.Items.Length + 2;
        hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { name = sheet.SheetName, rows, columns = 2 }));
        void Cell(string address, string type, string value, string? formula = null) =>
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { address, type, value, formula }));

        Cell("A1", "inlineStr", sheet.Headers[0]);
        Cell("B1", "inlineStr", sheet.Headers[1]);
        // Even 254 closing balances formed from three nonnegative Int32 inputs fit exactly in 15 decimal digits.
        long total = 0;
        for (var index = 0; index < sheet.Items.Length; index++)
        {
            var item = sheet.Items[index];
            var balance = (long)item.Opening + item.Received - item.Issued;
            total += balance;
            var row = (index + 2).ToString(CultureInfo.InvariantCulture);
            Cell("A" + row, "inlineStr", item.Item);
            Cell("B" + row, "n", balance.ToString(CultureInfo.InvariantCulture));
        }
        var end = rows.ToString(CultureInfo.InvariantCulture);
        Cell("A" + end, "inlineStr", sheet.TotalLabel);
        Cell("B" + end, "n", total.ToString(CultureInfo.InvariantCulture), FormattableString.Invariant($"SUM(B2:B{rows - 1})"));
        var movements = JsonSerializer.SerializeToElement(sheet.Items.Select(item =>
            new object[] { item.Item, item.Opening, item.Received, item.Issued }));
        return new(Convert.ToHexString(hash.GetHashAndReset()), movements);
    }
}
