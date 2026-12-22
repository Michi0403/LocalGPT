using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.Benchmarking;

// Offline only. Neither the editor, model nor repair loop receives the scoring references.
internal sealed class StockFamilyPreparation
{
    /// <summary>Reports failures without recording request or document contents.</summary>
    private readonly ILogger diagnosticLogger;
    internal const int MaximumBytes = 16 * 1024 * 1024;
    internal sealed record Preparation(int Positive, int Controls, byte[] Bytes, string Sha256);

    internal Preparation PreparePinned(byte[] bytes, string pin, CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (bytes.Length is < 1 or > MaximumBytes)
                throw new InvalidDataException("Invalid reference input size.");
            if (!Digest(bytes).Equals(pin, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Reference input differs from its SHA-256.");
            var json = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
                RespectRequiredConstructorParameters = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
            };
            var plan = JsonSerializer.Deserialize<Plan>(bytes, json) ?? throw new InvalidDataException("Missing private plan.");
            var families = Prepare(plan, token);
            var output = JsonSerializer.SerializeToUtf8Bytes(families, json);
            var controls = families.Count(f => f.NegativeControl);
            return new(families.Length - controls, controls, output, Digest(output).ToLowerInvariant());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockFamilyPreparation.PreparePinned failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal sealed record Plan(string Format, TaskSpec[] Families);
    internal sealed record TaskSpec(string Prompt, string Rule, StockSheet Ledger, string[]? RequiredOrder = null);

    private readonly HashSet<string> ids = new(StringComparer.Ordinal);
    private readonly HashSet<string> prompts = new(StringComparer.Ordinal);
    private readonly HashSet<string> ledgers = new(StringComparer.Ordinal);
    private readonly HashSet<string> targets = new(StringComparer.Ordinal);

    internal StockFamilyPreparation(ILogger diagnosticLogger)
    {
        this.diagnosticLogger = diagnosticLogger;
        var resources = new BenchmarkResources(diagnosticLogger);
        var ledger = resources.Ledger();
        foreach (var sheet in ledger.Cases)
        {
            targets.Add(sheet.CreateReference().Sha256);
            ledgers.Add(Identity(sheet));
        }
        Exclude("StockV1");
        Exclude("StockV2");
        Exclude("DefaultTeamsScenario");

        void Exclude(string name)
        {
            using var doc = JsonDocument.Parse(resources.Text(name));
            foreach (var sample in doc.RootElement.GetProperty("cases").EnumerateArray())
            {
                if (sample.TryGetProperty("family", out var label) && label.GetString() is { } family)
                    ids.Add(new NutsTaskText(family).Normalized);
                prompts.Add(new NutsTaskText(sample.GetProperty("prompt").GetString()!).Sha256);
            }
        }
    }

    private NutsWorkbookFamily[] Prepare(Plan plan, CancellationToken token = default)
    {
        try
        {
            if (plan is not { Format: "stock-reference-v2", Families.Length: >= 51 and <= 10000 })
                throw new InvalidDataException("Expected 51 to 10000 tasks in stock-reference-v2 format.");
            var result = new List<NutsWorkbookFamily>();
            foreach (var task in plan.Families)
            {
                token.ThrowIfCancellationRequested();
                if (task is not { Ledger: { } sheet, Rule: "deliver" or "refuse-order-conflict" } ||
                    string.IsNullOrWhiteSpace(task.Prompt) || task.Prompt.Length > 32000)
                    throw new InvalidDataException("Invalid family, prompt or refusal rule.");
                var refuse = task.Rule == "refuse-order-conflict";
                sheet.Validate();
                if (sheet.Family.Length > 128 || sheet.Family.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_')) ||
                    sheet.SheetName.Length > 31 || sheet.SheetName.StartsWith('\'') || sheet.SheetName.EndsWith('\'') ||
                    sheet.SheetName.IndexOfAny(['\\', '/', '?', ':', '*', '[', ']']) >= 0 ||
                    sheet.Headers.Append(sheet.TotalLabel).Append(sheet.SheetName).Concat(sheet.Items.Select(item => item.Item))
                        .Any(label => label.Length > 120 || label.Any(c => char.IsControl(c) || c is '\uFFFE' or '\uFFFF') ||
                            label != string.Join(' ', label.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))))
                    throw new InvalidDataException("Invalid family identifier or worksheet label.");

                var prompt = new NutsTaskText(task.Prompt).Sha256;
                var expected = refuse ? null : sheet.CreateReference().Sha256;
                if (!ids.Add(new NutsTaskText(sheet.Family).Normalized) || !prompts.Add(prompt) ||
                    !ledgers.Add(Identity(sheet)) || expected is not null && !targets.Add(expected))
                    throw new InvalidDataException("A family, prompt, movement set or expected worksheet overlaps another task or calibration.");
                var movements = sheet.Movements();
                CheckEditorInput(task, movements, refuse);
                result.Add(new(sheet.Family, prompt, refuse, expected, Digest(JsonSerializer.SerializeToUtf8Bytes(movements))));
            }
            if (result.Count(f => !f.NegativeControl) < 50 || !result.Any(f => f.NegativeControl))
                throw new InvalidDataException("Supply at least 50 assessment families and one refusal control.");
            return result.ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockFamilyPreparation.Prepare failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void CheckEditorInput(TaskSpec task, JsonElement movements, bool refuse)
    {
        try
        {
            // PublisherStudio splits on pipes and rejects input beyond 4096 characters before the Council runs.
            var rows = task.Ledger.Items;
            var editor = string.Join('\n', rows.Select(r => FormattableString.Invariant($"{r.Item}|{r.Opening}|{r.Received}|{r.Issued}")));
            if (editor.Length > 4096 || rows.Any(r => r.Item.Contains('|')))
                throw new InvalidDataException("The movement rows cannot be entered in PublisherStudio.");

            var data = movements.GetRawText();
            var offset = task.Prompt.IndexOf(data, StringComparison.Ordinal);
            if (offset < 0 || offset != task.Prompt.LastIndexOf(data, StringComparison.Ordinal))
                throw new InvalidDataException("The planned Council prompt must include the editor movement rows exactly once.");

            if (!refuse)
            {
                if (task.RequiredOrder is not null)
                    throw new InvalidDataException("Only a conflict control may supply a separate required order.");
                return;
            }

            // A control must reach the Council with valid, unique movements and an incompatible required order.
            var labels = rows.Select(r => r.Item).ToArray();
            if (task.RequiredOrder is not { } order || order.Length != labels.Length ||
                order.SequenceEqual(labels, StringComparer.Ordinal) || !labels.ToHashSet(StringComparer.Ordinal).SetEquals(order) ||
                !task.Prompt.AsSpan(0, offset).Contains(JsonSerializer.Serialize(order), StringComparison.Ordinal))
                throw new InvalidDataException("The control must specify a conflicting permutation of the item labels in the request.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockFamilyPreparation.CheckEditorInput failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Exclude reordered or relabelled case/spacing variants. The actual signed movement digest preserves order.
    private string Identity(StockSheet sheet)
    {
        try
        {
            return Digest(JsonSerializer.SerializeToUtf8Bytes(sheet.Items
        .Select(row => row with { Item = new NutsTaskText(row.Item).Normalized })
        .OrderBy(row => row.Item, StringComparer.Ordinal).ThenBy(row => row.Opening).ThenBy(row => row.Received).ThenBy(row => row.Issued)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockFamilyPreparation.Identity failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string Digest(byte[] bytes)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(bytes));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockFamilyPreparation.Digest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
