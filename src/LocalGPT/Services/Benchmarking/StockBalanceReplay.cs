using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.Services.OneWire;

namespace LocalGPT.Services.Benchmarking;

// A counterfactual on a completed calibration only. The policy sees operator facts and the proposal.
// The independent ledger checks the result afterward. Neither the scorer nor this review can approve a handoff.
/// <summary>Replays stock movements to check the resulting balances.</summary>
internal sealed class StockBalanceReplay(ILogger diagnosticLogger, StockLedger ledger, AcornWorkbookPolicy policy)
{
    private readonly StockWorksheetReference[] references = ledger.Cases.Select(sheet => sheet.CreateReference()).ToArray();
    internal sealed record Outcome(bool Refused, bool Matched, int Cells);
    private sealed record Observation(int Host, int Case, string Finding, Outcome After)
    {
        internal bool Original => Finding == "matched";
    }

    private readonly List<Observation> results = [];

    internal int Recovered => results.Count(row => !row.Original && row.After.Matched);

    internal Outcome Record(int host, int index, JsonElement proposal)
    {
        try
        {
            var sheet = ledger.Cases[index];
            var reference = references[index];
            var finding = Check(proposal);
            var outcome = new Outcome(true, false, 0);
            if (policy.TryReviewBalances(reference.Movements, proposal, out var reviewed, out var changes))
            {
                VerifyChanges(proposal, reviewed, changes);
                if (!policy.TryReviewBalances(reference.Movements, reviewed, out var repeated, out var retry) || retry.Length != 0 ||
                    !JsonElement.DeepEquals(reviewed, repeated))
                    throw new InvalidDataException("A repeated balance check changed the reviewed worksheet.");
                outcome = new(false, Check(reviewed) == "matched", changes.Length);
            }
            if (finding == "matched" && (!outcome.Matched || outcome.Cells != 0))
                throw new InvalidDataException("The balance check regressed a correct proposal.");
            results.Add(new(host, index + 1, finding, outcome));
            return outcome;

            string Check(JsonElement workbook)
            {
                var diagnosis = sheet.Diagnose(workbook);
                var typedMatch = policy.TryMeasureWorksheet(workbook, out var digest) && digest == reference.Sha256;
                if (typedMatch != (diagnosis == "matched"))
                    throw new InvalidDataException("Independent worksheet reference and stock diagnostic disagree.");
                return diagnosis;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockBalanceReplay.Record failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void VerifyChanges(JsonElement proposed, JsonElement reviewed, string[] changes)
    {
        try
        {
            var expected = JsonNode.Parse(proposed.GetRawText())!;
            var before = proposed.GetProperty("rows");
            var after = reviewed.GetProperty("rows");
            if (before.GetArrayLength() != after.GetArrayLength())
                throw new InvalidDataException("The balance check changed the row count.");
            var observed = new List<string>();
            for (var i = 1; i < before.GetArrayLength(); i++)
            {
                if (JsonElement.DeepEquals(before[i][1], after[i][1])) continue;
                observed.Add(FormattableString.Invariant($"B{i + 1}"));
                expected["rows"]![i]![1] = JsonNode.Parse(after[i][1].GetRawText());
            }
            if (!observed.SequenceEqual(changes) || !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(expected), reviewed))
                throw new InvalidDataException("The balance check changed unreported or out-of-scope cells.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockBalanceReplay.VerifyChanges failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal void Write(TextWriter writer)
    {
        try
        {
            writer.WriteLine("Simulated balance review on copies only. No delivery, training or grade changes.");
            var referenceId = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(references.Select(x => x.Sha256))));
            writer.WriteLine($"  Typed worksheet references {referenceId}: {results.Count} originals, " +
                $"{results.Count(r => !r.After.Refused)} after review. All agreed with the independent stock diagnostic.");
            foreach (var group in results.GroupBy(r => (r.Host, r.Case)).OrderBy(g => g.Key))
                Report($"Endpoint {group.Key.Host}, case {group.Key.Case}", group.ToArray());
            foreach (var group in results.Where(r => !r.Original).GroupBy(r => r.Finding).OrderBy(g => g.Key, StringComparer.Ordinal))
                writer.WriteLine($"  Original fault {group.Key}: {group.Count(x => x.After.Matched)} corrected, " +
                    $"{group.Count(x => x.After.Refused)} refused, {group.Count(x => !x.After.Refused && !x.After.Matched)} unresolved.");
            Report("All eligible proposals", results.ToArray());

            void Report(string label, Observation[] rows)
            {
                writer.WriteLine($"  {label}: {rows.Length} proposals, {rows.Count(x => x.Original)} originally matched, " +
                    $"{rows.Count(x => !x.Original && x.After.Matched)} newly matched, {rows.Count(x => x.After.Refused)} refused, " +
                    $"{rows.Count(x => !x.After.Refused && !x.After.Matched)} still incorrect, " +
                    $"{rows.Count(x => x.After.Matched)} matched after review, {rows.Sum(x => x.After.Cells)} cells changed.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StockBalanceReplay.Write failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
