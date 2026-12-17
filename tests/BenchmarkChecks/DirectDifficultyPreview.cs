using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;

// For old, unpinned Ollama snapshots only. No promotions are written to the application's model history.
internal sealed class DirectDifficultyPreview(string snapshot)
{
    private readonly Dictionary<(int Task, string Label), (DateTimeOffset Start, bool Pass)> first = [];

    internal void Observe(ProviderModelBenchmarkTaskEvidenceArchive receipt, bool correct)
    {
        const string prefix = "Ollama — ";
        var selection = receipt.TargetSelectionKey;
        var end = selection.LastIndexOf(" @ ", StringComparison.Ordinal);
        if (!selection.StartsWith(prefix, StringComparison.Ordinal) || end <= prefix.Length)
            throw new InvalidDataException("Invalid Ollama route.");
        var label = selection[prefix.Length..end].Trim().ToUpperInvariant();
        if (label.EndsWith(":LATEST", StringComparison.Ordinal)) label = label[..^7];
        var key = (receipt.TaskOrdinal, label);
        var started = receipt.Attempts?.FirstOrDefault()?.StartedUtc ?? default;
        var passed = correct && started != default && receipt.AttemptCount == 1 && string.IsNullOrWhiteSpace(receipt.Error) &&
            receipt.Attempts is [{ Ordinal: 1, Completed: true, Failure: null, AnswerCorrect: true, ElapsedMilliseconds: >= 0 }];
        if (!first.TryGetValue(key, out var previous) || started < previous.Start || (started == previous.Start && !passed))
            first[key] = (started, passed);
    }

    internal void Write(NutsBenchmarkAssessment assessment, NutsBenchmarkScenario scenario, TextWriter output)
    {
        var counts = first.Where(entry => entry.Value.Pass).GroupBy(entry => entry.Key.Task)
            .ToDictionary(g => scenario.Cases[g.Key - 1].Name, g => g.Count());
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var result = typeof(NutsBenchmarkAssessment).GetMethod("CreateDifficultyPlan", flags)!
            .Invoke(assessment, [scenario, counts, null, CancellationToken.None])!;
        var batches = (List<NutsBenchmarkScenario>)result.GetType().GetProperty("Batches")!.GetValue(result)!;
        output.WriteLine($"Provisional only, by observed model name. {batches.Sum(b => b.Cases.Count)}/{scenario.Cases.Count} harder cases. " +
            $"First passes range from {scenario.Cases.Min(c => counts.GetValueOrDefault(c.Name))} to {counts.Values.DefaultIfEmpty().Max()}.");
        var directory = Directory.CreateTempSubdirectory("nuts-practice-");
        if (directory.FullName.StartsWith(snapshot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Use a temporary folder outside the source snapshot.");
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
        for (var index = 0; index < batches.Count; index++)
        {
            var batch = batches[index];
            var preview = new NutsBenchmarkScenario
            {
                Name = $"Provisional practice by model name · batch {index + 1}",
                Attachments = batch.Attachments, Cases = batch.Cases
            };
            var file = Path.Combine(directory.FullName, $"practice-{index + 1}.json");
            using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(stream, preview, options);
            output.WriteLine($"Private practice file {file}");
        }
    }
}
