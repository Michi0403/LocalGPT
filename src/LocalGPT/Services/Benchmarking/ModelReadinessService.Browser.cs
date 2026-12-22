using LocalGPT.Learning;
using LocalGPT.PublicSite;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Describes the browser capability evidence available for a model.</summary>
public sealed partial class ModelReadinessService
{
    internal sealed record BrowserGuide(string Fingerprints, string Route, string Summary,
        string Comparison, int? Context, int? Output);

    internal IReadOnlyList<Specialist> Specialists()
    {
        try
        {
            _ = BrowserGuides();
            return specialists;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.Specialists failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<Specialist> specialists = [];
    internal string[] CalibrationTasks { get; private set; } = [];
    internal CouncilSnapshot? Results { get; private set; }

    internal string RoleTitle(string key)
    {
        try
        {
            return key.Split('/', 3).Last();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.RoleTitle failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal CouncilRow[] MatchingRows(CouncilSnapshot results, string? filter)
    {
        try
        {
            return results.Models.Where(r => string.IsNullOrWhiteSpace(filter) ||
            r.Model.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase) ||
            r.Platform.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.MatchingRows failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<string> RefreshGridAsync(CancellationToken token)
    {
        try
        {
            using var client = clients.CreateClient("LocalGPTCouncilResults");
            using var response = await client.GetAsync("https://localgptbymichi0403.legendarymichi.eu/results/latest", token);
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync(token);
            var next = CouncilSnapshot.Read(bytes);
            token.ThrowIfCancellationRequested();
            if (Results is not { } current || next.Through <= current.Through) return "No newer results available.";
            if (!next.Advances(current)) return "The published grid needs a newer catalog. Keeping the current results.";
            ReadSpecialists(next);
            return "Updated for this session.";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException
            or System.Text.Json.JsonException or OperationCanceledException)
        {
            logger.LogWarning("Council results unavailable ({Type}).", ex.GetType().Name);
            return "Could not verify the public results. Your current grid is still available.";
        }
    }

    private void ReadSpecialists(CouncilSnapshot results)
    {
        try
        {
            Results = results;
            if (results.Tasks is not { Length: > 0 } tasks || results.Settings is not { Length: > 0 } settings) return;
            CalibrationTasks = tasks.Select(t => t.Name).ToArray();
            specialists = results.Models.Where(r => r.Calibration != null && r.Recovery == null)
                .Select(r => new Specialist(r.Model, r.Platform, r.Calibration!.TaskOutcomes
                    .Select((marks, index) => (marks, index))
                    .Where(x => x.marks.Length == settings.Length && x.marks.All(c => c == '0'))
                    .Select(x => tasks[x.index].Name).ToArray(), settings.Length, r.Calibration!.TaskOutcomes)).ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.ReadSpecialists failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IReadOnlyList<BrowserGuide>? browserGuides;

    // The distributed snapshot contains public counts only. Matching a family never identifies
    // the browser's hardware, quantization or skill, so these suggestions require an explicit choice.
    internal IReadOnlyList<BrowserGuide> BrowserGuides()
    {
        if (browserGuides is not null) return browserGuides;
        try
        {
            using var stream = typeof(ModelReadinessService).Assembly.GetManifestResourceStream("LocalGPT.Nuts.CouncilResults.json");
            if (stream == null || stream.Length > CouncilSnapshot.Limit) return [];
            var bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            var results = CouncilSnapshot.Read(bytes);
            ReadSpecialists(results);
            var guides = new List<BrowserGuide>();
            foreach (var family in BrowserHelperModelCatalog.Models.Where(m => m.BrowserCandidate).GroupBy(m => m.Name))
            {
                const string suffix = " Instruct";
                var name = family.Key.EndsWith(suffix, StringComparison.Ordinal) ? family.Key[..^suffix.Length] : family.Key;
                var slug = name.Replace(' ', '-');
                var rows = results.Models.Where(r => r.Recovery == null &&
                    string.Equals(r.Model.Replace(':', '-'), slug, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (rows.Length == 0 || rows.Select(r => r.Model).Distinct().Count() != 1) continue;

                var hosts = new List<string>();
                var comparisons = new List<string>();
                var candidates = new List<CouncilSetting>();
                foreach (var row in rows)
                {
                    var scores = row.Scores.Where((s, i) => s != null &&
                        results.Roles[i].Key.StartsWith("council/", StringComparison.Ordinal)).OfType<int[]>().ToArray();
                    var graded = scores.Sum(s => s[0] - s[3]);
                    if (graded > 0) hosts.Add($"{row.Platform} {scores.Sum(s => s[2])}/{graded}");
                    if (row.Calibration is not { } calibration || results.Settings is not { Length: > 1 } settings) continue;
                    // Compare the same tasks at every requested setting. Never impute ungraded outcomes.
                    var tasks = calibration.TaskOutcomes.Where(t => !t.Contains('4')).ToArray();
                    if (tasks.Length == 0) continue;
                    var ranked = settings.Select((setting, i) => (setting, passes:tasks.Count(t => t[i] == '0')))
                        .OrderByDescending(x => x.passes).ThenBy(x => x.setting.Context).ThenBy(x => x.setting.Output).ToArray();
                    var best = ranked[0];
                    var never = tasks.Count(t => !t.Contains('0'));
                    comparisons.Add($"{row.Platform} · best first try {best.passes}/{tasks.Length} across {settings.Length} settings. " +
                        $"{never} tasks had no first-try pass at any setting.");
                    if (best.passes > 0) candidates.Add(best.setting);
                }
                if (hosts.Count == 0) continue;
                // Don't average incompatible winners into an untested combination.
                var winner = candidates.Distinct().Count() == 1 ? candidates[0] : null;
                guides.Add(new(string.Join(' ', family.Select(m => m.Sha256)), rows[0].Model,
                    $"NUTS first-try passes across graded runs · {string.Join(" · ", hosts)}", string.Join(" ", comparisons),
                    winner?.Context, winner?.Output));
            }
            return browserGuides = guides;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException)
        {
            logger.LogWarning("Browser benchmark snapshot unavailable ({Type}).", ex.GetType().Name);
            return browserGuides = [];
        }
    }
}
