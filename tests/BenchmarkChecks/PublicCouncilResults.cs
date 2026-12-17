using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Text.Json;
using LocalGPT.BusinessObjects;

// No installed configuration, user text, endpoints, profile names or attempt payloads leave this projection.
internal sealed class PublicCouncilResults
{
    private readonly Dictionary<(string Host, string Name), Dictionary<string, int[]>> counts = [];
    private readonly Dictionary<string, int> expected = new(StringComparer.Ordinal);
    private string calibration = "";
    private DateTimeOffset through;

    internal void Export(string evidenceRoot, string outputFile)
    {
        const string validation = "maintenance/validation/";
        // Only model/host pairs already in the public report are eligible, even if a private plan contains more.
        foreach (var line in File.ReadLines(validation + "VALIDATION-20261212-NUTS-DIRECT-RESULTS.md"))
        {
            if (!line.StartsWith("| Mac | `", StringComparison.Ordinal) && !line.StartsWith("| RTX | `", StringComparison.Ordinal)) continue;
            var pieces = line.Split('`');
            if (pieces.Length < 3 || pieces[1].Length is 0 or > 100 ||
                !pieces[1].All(c => char.IsAsciiLetterOrDigit(c) || c is ':' or '.' or '-' or '_' or '/'))
                throw new InvalidDataException("Unexpected public model name.");
            counts.TryAdd((line.StartsWith("| Mac", StringComparison.Ordinal) ? "Mac" : "RTX", pieces[1]), []);
        }
        if (counts.Count != 160) throw new InvalidDataException("Review the public model list.");
        Replay("council", "56c10cd24ca345d49f26a79bad3b602f", "NUTS-DEFAULT-TEAMS-SCENARIO.json",
            "ae99a1652449a8bd1681cb373da95c4d1af075a4d841673bae880f79ee78d7bc", 5);
        Replay("workbook", "8fd6323bfdeb48b8961ed1cd8747578f", validation + "NUTS-ACORN-WORKBOOK-STOCK-V1.json",
            "d88b6fb538239012436e8d031d4fb2124cc34fb5d7f6c6be050d89b90abd5c97", 1);

        var roles = expected.Select(kv => new { key = kv.Key, planned = kv.Value }).ToArray();
        if (roles.Length != 35 || roles.Sum(c => c.planned) != 357) throw new InvalidDataException("Role set changed.");
        var models = counts.OrderBy(r => r.Key.Name, StringComparer.Ordinal).ThenBy(r => r.Key.Host, StringComparer.Ordinal)
            .Select(r => new { model = r.Key.Name, platform = r.Key.Host, scores = roles.Select(c => r.Value.GetValueOrDefault(c.key)).ToArray() })
            .ToArray();
        if (models.Any(m => m.scores[^1]?[0] != 2)) throw new InvalidDataException("Incomplete stock control.");
        using var file = new FileStream(outputFile, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(file, new { schema = 1, through, roles, models }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Console.WriteLine($"Projected {models.Length} public routes and {roles.Length} roles through {through:O}.");

        void Replay(string name, string folder, string scenarioFile, string pin, int settings)
        {
            calibration = name;
            var scenario = JsonSerializer.Deserialize<NutsBenchmarkScenario>(File.ReadAllBytes(scenarioFile), JsonSerializerOptions.Web)!;
            foreach (var task in scenario.Cases)
            {
                var key = Key(task);
                expected[key] = expected.GetValueOrDefault(key) + settings;
            }
            new DirectEvidenceReplay(TextWriter.Null).Verify(Path.Combine(evidenceRoot, folder), scenarioFile, pin, publication: this);
        }
    }

    private string Key(NutsBenchmarkCase task) => calibration + "/" + task.TeamKey + "/" + task.Role;

    internal void Record(ProviderBenchmarkPlannedProfile profile, NutsBenchmarkCase task, int endpoint,
        ProviderModelBenchmarkTaskEvidenceArchive receipt)
    {
        var selection = profile.TargetSelectionKey;
        var start = selection.IndexOf(" — ", StringComparison.Ordinal);
        var end = selection.LastIndexOf(" @ ", StringComparison.Ordinal);
        if (endpoint is not (0 or 1) || start < 0 || end <= start + 3 ||
            !counts.TryGetValue((endpoint == 0 ? "Mac" : "RTX", selection[(start + 3)..end]), out var row))
            throw new InvalidDataException("Route lacks a reviewed public model identity.");
        var key = Key(task);
        if (!row.TryGetValue(key, out var score)) row.Add(key, score = new int[4]);
        // Finals, final passes, first-attempt passes among final passes, and ungraded operational outcomes.
        if (++score[0] > expected[key]) throw new InvalidDataException("Too many results for this role.");
        if (receipt.NutsAnswerCorrect == true)
        {
            score[1]++;
            if (receipt.Attempts![0].AnswerCorrect == true) score[2]++;
        }
        else if (receipt.NutsAnswerCorrect is null) score[3]++;
        if (receipt.CapturedAtUtc > through) through = receipt.CapturedAtUtc;
    }
}
