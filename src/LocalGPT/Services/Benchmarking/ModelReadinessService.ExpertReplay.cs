using System;
using System.Collections.Generic;
using System.Linq;

namespace LocalGPT.Services.Benchmarking;

/// <summary>Uses expert replay results to assess model readiness.</summary>
public sealed partial class ModelReadinessService
{
    internal sealed record Specialist(string Model, string Platform, string[] Passed, int Settings, string[] Outcomes);

    internal sealed record ExpertScore(string? FixedModel, int FirstTasks, int CheckedTasks,
        int FirstPasses, int SecondChecks, int Saved, int Uncertain);

    internal sealed record ExpertRoute(string Task, string First, string? Second, int Checks, int Saved);
    internal sealed record ExpertBackup(string First, string? ForExampleTwo, string? ForExampleOne);
    internal sealed record ExpertComparison(int Tasks, int Settings, ExpertScore[] Scores, ExpertRoute[] Routes,
        ExpertBackup[] Backups);

    // Replay independent answers only. This code cannot submit a repair, grant approval or invoke a provider.
    internal ExpertComparison? CompareExperts(string[] tasks, Specialist[] selected)
    {
        try
        {
            if (selected.Length < 2 || selected.Select(m => m.Model).Distinct(StringComparer.Ordinal).Count() != selected.Length)
                return null;
            var settings = selected[0].Settings;
            if (settings <= 0 || selected.Any(m => m.Platform != selected[0].Platform || m.Settings != settings ||
                m.Outcomes.Length != tasks.Length || m.Outcomes.Any(row => row.Length != settings))) return null;

            var indices = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < tasks.Length; i++)
                if (!indices.TryAdd(tasks[i], i)) return null;
            var pairs = indices.Where(t => t.Key.EndsWith(" 1", StringComparison.Ordinal) &&
                    indices.ContainsKey(t.Key[..^1] + "2"))
                .Select(t => (One: t.Value, Two: indices[t.Key[..^1] + "2"])).ToArray();
            if (pairs.Length == 0) return null;

            var members = selected.OrderBy(m => m.Model, StringComparer.Ordinal).ToArray();
            var scores = members.Select(m => new ExpertScore(m.Model, 0, 0, 0, 0, 0, 0))
                .Append(new ExpertScore(null, 0, 0, 0, 0, 0, 0)).ToArray();
            var routes = new List<ExpertRoute>();
            var choices = new Dictionary<string, ExpertBackup>(StringComparer.Ordinal);
            bool Mismatch(char mark) => mark is '2' or '3';
            foreach (bool reverse in new[] { false, true })
            {
                // Fit only on the opposite numbered examples. The five settings of a task stay together.
                int[] train = pairs.Select(p => reverse ? p.Two : p.One).ToArray();
                var totals = members.ToDictionary(m => m, m => train.Sum(i => m.Outcomes[i].Count(c => c == '0')));
                int Rescues(Specialist first, Specialist next) => train.Sum(i => first.Outcomes[i]
                    .Where((c, s) => Mismatch(c) && next.Outcomes[i][s] == '0').Count());
                var backups = members.ToDictionary(m => m, m => members.Where(n => n != m)
                    .Select(n => (Expert: n, Wins: Rescues(m, n))).Where(x => x.Wins > 0)
                    .OrderByDescending(x => x.Wins).ThenByDescending(x => totals[x.Expert])
                    .Select(x => x.Expert).FirstOrDefault());
                foreach (var member in members)
                {
                    var name = member.Model;
                    var backup = backups[member]?.Model;
                    choices[name] = reverse ? choices[name] with { ForExampleOne = backup } : new(name, backup, null);
                }

                foreach (var pair in pairs)
                {
                    var (seen, test) = reverse ? (pair.Two, pair.One) : (pair.One, pair.Two);
                    var routed = members.OrderByDescending(m => m.Outcomes[seen].Count(c => c == '0'))
                        .ThenByDescending(m => totals[m]).First();
                    for (int i = 0; i < scores.Length; i++)
                    {
                        var first = i == members.Length ? routed : members[i];
                        var backup = backups[first];
                        int passed = 0, checks = 0, saved = 0, uncertain = 0;
                        for (int s = 0; s < settings; s++)
                        {
                            char mark = first.Outcomes[test][s];
                            if (mark == '0') passed++;
                            else if (!Mismatch(mark)) uncertain++;
                            else if (backup != null)
                            {
                                checks++;
                                if (backup.Outcomes[test][s] == '0') saved++;
                            }
                        }
                        var prior = scores[i];
                        scores[i] = prior with
                        {
                            FirstTasks = prior.FirstTasks + (passed == settings ? 1 : 0),
                            CheckedTasks = prior.CheckedTasks + (passed + saved == settings ? 1 : 0),
                            FirstPasses = prior.FirstPasses + passed,
                            SecondChecks = prior.SecondChecks + checks,
                            Saved = prior.Saved + saved,
                            Uncertain = prior.Uncertain + uncertain
                        };
                        if (i == members.Length)
                            routes.Add(new(tasks[test], first.Model, backup?.Model, checks, saved));
                    }
                }
            }
            return new(routes.Count, settings, scores, routes.ToArray(), members.Select(m => choices[m.Model]).ToArray());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelReadinessService.CompareExperts failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
