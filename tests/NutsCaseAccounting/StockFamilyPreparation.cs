using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;

// Offline only. Neither the editor, model nor repair loop receives the scoring references.
internal sealed class StockFamilyPreparation
{
    internal sealed record Plan(string Format, TaskSpec[] Families);
    internal sealed record TaskSpec(string Prompt, string Rule, StockSheet Ledger);

    private readonly HashSet<string> ids = new(StringComparer.Ordinal);
    private readonly HashSet<string> prompts = new(StringComparer.Ordinal);
    private readonly HashSet<string> ledgers = new(StringComparer.Ordinal);
    private readonly HashSet<string> targets = new(StringComparer.Ordinal);

    internal static int Run(string input, string pin, string output)
    {
        try
        {
            var json = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
                RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            };
            var plan = JsonSerializer.Deserialize<Plan>(Read(input, pin), json);
            if (plan is null) throw new InvalidDataException("Missing private plan.");
            var check = new StockFamilyPreparation();
            check.ExcludeCalibration(json);
            var families = check.Prepare(plan);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(families, json);
            var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
            if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var stream = new FileStream(output, options))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            var controls = families.Count(f => f.NegativeControl);
            Console.WriteLine($"Prepared {families.Length - controls} worksheet references and {controls} duplicate-item controls. " +
                $"Families SHA-256 {Digest(bytes)}. No registration or dispatch.");
            return 0;
        }
        catch (InvalidDataException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException or NotSupportedException)
        {
            Console.Error.WriteLine("Could not read the pinned inputs or create a new output file. Private details omitted.");
            return 2;
        }
    }

    private static byte[] Read(string path, string pin)
    {
        using var file = File.OpenRead(path);
        if (file.Length is < 1 or > 16 * 1024 * 1024) throw new InvalidDataException("Invalid reference input size.");
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        if (file.ReadByte() != -1 || !Digest(bytes).Equals(pin, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Reference input differs from its SHA-256.");
        return bytes;
    }

    private void ExcludeCalibration(JsonSerializerOptions json)
    {
        const string prefix = "maintenance/validation/NUTS-ACORN-WORKBOOK-STOCK-";
        var ledger = JsonSerializer.Deserialize<StockLedger>(Read("tests/NutsCaseAccounting/StockLedger.json",
            "e9959e4a81295a3b9fd74a1f4f6a81257aa0874b6351efcbca47c7ff24ba4bb1"), json)!;
        foreach (var sheet in ledger.Cases)
        {
            targets.Add(StockWorksheetReference.Create(sheet).Sha256);
            ledgers.Add(Identity(sheet));
        }
        Exclude(prefix + "V1.json", ledger.ScenarioSha256);
        Exclude(prefix + "V2.json", "9fa3c08ea4e7e5aa9d858cf6861198a454cb63aff01eba3ef4a9fbc962a8acf2");
        Exclude("NUTS-DEFAULT-TEAMS-SCENARIO.json", "617640070647c09e8569eab2d1723697662e53533290f17d9aaa9c8f91c4cd19");

        void Exclude(string path, string pin)
        {
            using var doc = JsonDocument.Parse(Read(path, pin));
            foreach (var sample in doc.RootElement.GetProperty("cases").EnumerateArray())
            {
                if (sample.TryGetProperty("family", out var label) && label.GetString() is { } family)
                    ids.Add(new NutsTaskText(family).Normalized);
                prompts.Add(new NutsTaskText(sample.GetProperty("prompt").GetString()!).Sha256);
            }
        }
    }

    internal NutsWorkbookFamily[] Prepare(Plan plan)
    {
        if (plan is not { Format: "stock-reference-v1", Families.Length: >= 51 and <= 10000 })
            throw new InvalidDataException("Expected 51 to 10000 tasks in stock-reference-v1 format.");
        var result = new List<NutsWorkbookFamily>();
        foreach (var task in plan.Families)
        {
            if (task is not { Ledger: { } sheet, Rule: "deliver" or "refuse-duplicate-item" } ||
                string.IsNullOrWhiteSpace(task.Prompt) || task.Prompt.Length > 32000)
                throw new InvalidDataException("Invalid family, prompt or refusal rule.");
            var refuse = task.Rule == "refuse-duplicate-item";
            sheet.Validate(requireDuplicate: refuse);
            if (sheet.Family.Length > 128 || sheet.Family.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')) ||
                sheet.SheetName.Length > 31 || sheet.SheetName.StartsWith('\'') || sheet.SheetName.EndsWith('\'') ||
                sheet.SheetName.IndexOfAny(['\\', '/', '?', ':', '*', '[', ']']) >= 0 ||
                sheet.Headers.Append(sheet.TotalLabel).Append(sheet.SheetName).Concat(sheet.Items.Select(item => item.Item))
                    .Any(label => label.Length > 120 || label.Any(c => char.IsControl(c) || c is '\uFFFE' or '\uFFFF') ||
                        label != string.Join(' ', label.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))))
                throw new InvalidDataException("Invalid family identifier or worksheet label.");

            var prompt = new NutsTaskText(task.Prompt).Sha256;
            var expected = refuse ? null : StockWorksheetReference.Create(sheet).Sha256;
            if (!ids.Add(new NutsTaskText(sheet.Family).Normalized) || !prompts.Add(prompt) ||
                !ledgers.Add(Identity(sheet)) || expected is not null && !targets.Add(expected))
                throw new InvalidDataException("A family, prompt, movement set or expected worksheet overlaps another task or calibration.");
            result.Add(new(sheet.Family, prompt, refuse, expected, Digest(JsonSerializer.SerializeToUtf8Bytes(sheet.Movements()))));
        }
        if (result.Count(f => !f.NegativeControl) < 50 || !result.Any(f => f.NegativeControl))
            throw new InvalidDataException("Supply at least 50 assessment families and one refusal control.");
        return result.ToArray();
    }

    // Exclude reordered or relabelled case/spacing variants. The actual signed movement digest preserves order.
    private static string Identity(StockSheet sheet) => Digest(JsonSerializer.SerializeToUtf8Bytes(sheet.Items
        .Select(row => row with { Item = new NutsTaskText(row.Item).Normalized })
        .OrderBy(row => row.Item, StringComparer.Ordinal).ThenBy(row => row.Opening).ThenBy(row => row.Received).ThenBy(row => row.Issued)));

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
