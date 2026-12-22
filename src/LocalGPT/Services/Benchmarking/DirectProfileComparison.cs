using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.Benchmarking;

// Use the same route-task cohort at every budget. This is a retrospective calibration check, never a routing rule.
/// <summary>Compares outcomes from different model configurations.</summary>
internal sealed class DirectProfileComparison(ILogger diagnosticLogger)
{
    private sealed record Observation(string RouteId, string Outcome, int Calls, long Milliseconds);
    private readonly Dictionary<(ProviderBenchmarkPlannedProfile, int), Observation> observations = [];

    public void Record(ProviderBenchmarkPlannedProfile profile, ProviderModelBenchmarkTaskEvidenceArchive task, string outcome)
    {
        try
        {
            var attempts = task.Attempts!;
            observations.Add((profile, task.TaskOrdinal), new(task.TargetStableId, outcome, attempts.Count,
                attempts.Any(a => a.ElapsedMilliseconds < 0) ? -1 : attempts.Sum(a => a.ElapsedMilliseconds)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("DirectProfileComparison.Record failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    public void Write(TextWriter output, ProviderBenchmarkPlannedProfile[] profiles, int taskCount)
    {
        try
        {
            var routes = profiles.GroupBy(p => p.TargetSelectionKey).Select(g => g.ToArray()).ToArray();
            var settings = routes[0];
            if (settings.Length < 2 || settings.Any(p => p.OllamaNumGpu != settings[0].OllamaNumGpu) ||
                settings.Zip(settings.Skip(1)).Any(pair => pair.First.ContextTokens > pair.Second.ContextTokens ||
                    pair.First.OutputTokens >= pair.Second.OutputTokens) ||
                routes.Any(route => !route.Select(Shape).SequenceEqual(settings.Select(Shape))))
                return;

            var totals = settings.Select(_ => new BudgetTotals()).ToArray();
            int complete = 0, matched = 0;
            foreach (var route in routes)
            {
                var ordinals = Enumerable.Range(1, taskCount);
                if (route.Any(p => ordinals.Any(i => !observations.ContainsKey((p, i))))) continue;
                var identities = route.SelectMany(p => ordinals.Select(i => observations[(p, i)].RouteId)).Distinct().ToArray();
                if (identities is not [var id] || string.IsNullOrWhiteSpace(id)) continue;
                complete++;
                foreach (var i in ordinals)
                {
                    var row = route.Select(p => observations[(p, i)]).ToArray();
                    if (row.Any(x => x.Outcome is not ("Correct" or "InvalidFormat" or "WrongContent") ||
                        x.Calls < 1 || x.Milliseconds < 0)) continue;
                    matched++;
                    for (var index = 0; index < row.Length; index++)
                        totals[index].Add(complete, row[index], index == 0 ? null : row[index - 1]);
                }
            }
            if (complete == 0) return;
            output.WriteLine($"  Matched calibration over {complete}/{routes.Length} complete routes with consistent IDs, " +
                $"{matched}/{complete * taskCount} route-task pairs graded at every setting.");
            if (matched == 0) return;
            for (var index = 0; index < settings.Length; index++)
            {
                var p = settings[index];
                var result = totals[index];
                var change = index == 0 ? "" : $", {result.Gained} gained ({result.FromFormat} from invalid format), {result.Lost} lost";
                output.WriteLine($"    {p.ContextTokens}/{p.OutputTokens} tokens, {result.Correct} correct, " +
                    $"{result.Invalid} invalid format{change}, {result.Calls} calls, {result.Milliseconds} summed ms.");
                if (index > 0) output.WriteLine("      " + result.RouteChanges());
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("DirectProfileComparison.Write failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private ProviderBenchmarkPlannedProfile Shape(ProviderBenchmarkPlannedProfile profile)
    {
        try
        {
            return profile with { TargetSelectionKey = string.Empty };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("DirectProfileComparison.Shape failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed class BudgetTotals
    {
        public int Correct, Invalid, Gained, FromFormat, Lost, Calls;
        public long Milliseconds;
        private readonly Dictionary<int, int> routeChanges = [];

        public void Add(int route, Observation current, Observation? previous)
        {
            Calls += current.Calls;
            Milliseconds += current.Milliseconds;
            if (previous is not null)
                routeChanges[route] = routeChanges.GetValueOrDefault(route) +
                    (current.Outcome == "Correct" ? 1 : 0) - (previous.Outcome == "Correct" ? 1 : 0);
            if (current.Outcome == "Correct")
            {
                Correct++;
                if (previous is { Outcome: not "Correct" }) Gained++;
                if (previous?.Outcome == "InvalidFormat") FromFormat++;
            }
            else
            {
                if (current.Outcome == "InvalidFormat") Invalid++;
                if (previous?.Outcome == "Correct") Lost++;
            }
        }

        public string RouteChanges()
        {
            var changes = routeChanges.Values;
            var up = changes.Count(n => n > 0);
            var summary = $"Correct totals rose on {up} {(up == 1 ? "route" : "routes")}, " +
                $"held steady on {changes.Count(n => n == 0)} and fell on {changes.Count(n => n < 0)}.";
            var highest = changes.Max();
            return highest <= 0 ? summary : summary + $" Largest gain {highest}, net change across remaining routes {changes.Sum() - highest}.";
        }
    }
}
