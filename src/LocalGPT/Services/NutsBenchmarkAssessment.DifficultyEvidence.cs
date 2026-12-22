using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Uses first-attempt observations to evaluate the next difficulty.</summary>
public sealed partial class NutsBenchmarkAssessment
{
    private sealed record Observation(string Case, string Revision, DateTimeOffset Started, bool Passed);
    private sealed record FirstAttempts(Guid Run, string Mode, List<Observation> Items);
    private const string DifficultyIndex = "nuts-first-attempts-v1.json";

    private string? Revision(string? value)
    {
        try
        {
            if (value?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) == true) value = value[7..];
            return value is { Length: 64 } && value.All(char.IsAsciiHexDigit) ? value.ToUpperInvariant() : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.Revision failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<NutsDifficultyPlan> DirectDifficultyAsync(NutsBenchmarkScenario scenario, ProviderModelBenchmarkReport report,
        string root, bool persist, CancellationToken token)
    {
        try
        {
            var metadata = new ProviderModelBenchmarkReport();
            scenario = Freeze(scenario, metadata);
            if (report.RunId == Guid.Empty || report.ExecutionKind != "DirectProvider" || report.DirectParent != null ||
                report.Disposition != ProviderBenchmarkRunDisposition.Completed || report.NutsScenarioIdentity != metadata.NutsScenarioIdentity)
                return Task.FromResult(new NutsDifficultyPlan([], [], "Select a completed direct assessment and its exact original scenario."));
            if (scenario.HeldOut || !string.IsNullOrEmpty(report.NutsHeldOutScenarioSha256))
                return Task.FromResult(new NutsDifficultyPlan([], [], "Held-out assessment cases stay sealed."));

            var runs = new FirstAttempts(report.RunId, "DirectProvider", []);
            var keys = scenario.Cases.ToDictionary(item => item.Name.Trim(), item => ExerciseKey(item, scenario), StringComparer.Ordinal);
            foreach (var target in report.Targets)
            {
                token.ThrowIfCancellationRequested();
                var route = target.Model.SelectionKey;
                var pinned = report.DirectRouteRevisions?.GetValueOrDefault(route);
                if (report.DirectRouteRevisions != null && pinned == null) continue;
                var digest = Revision(pinned ?? (string.IsNullOrEmpty(target.Model.RevisionDigest)
                    ? target.VerifiedRevisionDigest : target.Model.RevisionDigest));
                if (digest == null || (!string.IsNullOrEmpty(target.Model.RevisionDigest) && Revision(target.Model.RevisionDigest) != digest)
                    || (!string.IsNullOrEmpty(target.VerifiedRevisionDigest) && Revision(target.VerifiedRevisionDigest) != digest))
                    continue;
                foreach (var profile in target.Profiles)
                {
                    foreach (var group in profile.Tasks.GroupBy(task => task.TaskName, StringComparer.Ordinal))
                    {
                        if (!keys.TryGetValue(group.Key, out var key)) continue;
                        var task = group.First();
                        var started = task.Attempts?.FirstOrDefault()?.StartedUtc ?? default;
                        var passed = started != default && group.Count() == 1 &&
                            task is { AttemptCount: 1, Succeeded: true, ResponseCompleted: true, Failure: null,
                                NutsResponseFormatValid: true, NutsAnswerCorrect: true, AnswerCorrect: true,
                                Attempts: [{ Ordinal: 1, Completed: true, Failure: null, AnswerCorrect: true, ElapsedMilliseconds: >= 0 }] }
                            && string.IsNullOrWhiteSpace(task.Error);
                        runs.Items.Add(new(key, digest, started, passed));
                    }
                }
            }
            return BuildDifficultyAsync(scenario, runs, root, persist, token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.DirectDifficultyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task<NutsDifficultyPlan> NativeDifficultyAsync(NutsBenchmarkScenario scenario, NativeNutsAssessmentService.Result result,
        IReadOnlyDictionary<string, string>? revisions, IReadOnlyList<string> subjects, string root, bool persist, CancellationToken token)
    {
        try
        {
            if (scenario.HeldOut) return Task.FromResult(new NutsDifficultyPlan([], [], "Held-out assessment cases stay sealed."));
            var runs = new FirstAttempts(result.AssessmentId, "NativeCouncil", []);
            foreach (var item in scenario.Cases)
            {
                token.ThrowIfCancellationRequested();
                var receipt = result.Cases.Find(entry => entry.Case == item.Name);
                if (receipt == null || !item.TeamKey.Trim().Equals(receipt.EffectiveTeam, StringComparison.OrdinalIgnoreCase)) continue;
                var key = ExerciseKey(item, scenario);
                foreach (var subject in subjects)
                {
                    if (Revision(revisions?.GetValueOrDefault(subject)) is not { } digest) continue;
                    var turn = receipt.ProviderTurns.FirstOrDefault(t => t.Route.Equals(subject, StringComparison.OrdinalIgnoreCase)
                        && t.Role.Equals(item.Role.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (turn == null) continue;
                    var outcomes = receipt.Outcomes.Where(o => o.Subject == subject).ToList();
                    var passed = !turn.Failed && turn.StartedAtUtc != default && turn.CompletedAtUtc >= turn.StartedAtUtc &&
                        outcomes is [{ Status: "Correct", AnswerSha256: { Length: 64 }, FirstAttempt: true } outcome] &&
                        // Older receipts carry only FirstAttempt. Contradictory turn evidence overrides that flag.
                        outcome.InputFeedback is not { Length: > 0 } && outcome.ProviderAttempts is null or 1 && outcome.PlanningRetried != true &&
                        outcome.Step == turn.Order && Revision(outcome.MeasuredRevision) == digest;
                    runs.Items.Add(new(key, digest, new DateTimeOffset(DateTime.SpecifyKind(turn.StartedAtUtc, DateTimeKind.Utc)), passed));
                }
            }
            return BuildDifficultyAsync(scenario, runs, root, persist, token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.NativeDifficultyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // One small local projection per run. It is advisory only, never a grade or training receipt.
    // The earliest observation wins across profiles, aliases, hosts and later runs. Uncertain ties fail closed.
    private void MergeAttempt(Dictionary<(string Case, string Revision), Observation> earliest, Observation item)
    {
        try
        {
            var key = (item.Case, item.Revision);
            if (!earliest.TryGetValue(key, out var old) || item.Started < old.Started ||
                (item.Started == old.Started && !item.Passed)) earliest[key] = item;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.MergeAttempt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<NutsDifficultyPlan> BuildDifficultyAsync(NutsBenchmarkScenario scenario, FirstAttempts current,
        string root, bool persist, CancellationToken token)
    {
        var keys = scenario.Cases.ToDictionary(item => ExerciseKey(item, scenario), item => item.Name, StringComparer.Ordinal);
        var earliest = new Dictionary<(string Case, string Revision), Observation>();
        foreach (var item in current.Items) MergeAttempt(earliest, item);
        var local = current with { Items = earliest.Values.ToList() };
        string? notice = null;
        try
        {
            if (persist && local.Items.Count > 0)
                await SaveAttemptsAsync(Path.Combine(root, current.Run.ToString("N")), local, token).ConfigureAwait(false);
            if (Directory.Exists(root))
            {
                foreach (var directory in Directory.EnumerateDirectories(root, "*", new EnumerationOptions
                    { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = false }))
                {
                    token.ThrowIfCancellationRequested();
                    if (!Guid.TryParseExact(Path.GetFileName(directory), "N", out var id) || id == current.Run) continue;
                    var file = new FileInfo(Path.Combine(directory, DifficultyIndex));
                    if (!file.Exists || file.LinkTarget != null) continue;
                    if (file.Length > 32 * 1024 * 1024) throw new InvalidDataException();
                    await using var stream = file.OpenRead();
                    var saved = await JsonSerializer.DeserializeAsync<FirstAttempts>(stream, JsonOptions, token).ConfigureAwait(false);
                    if (saved?.Run != id || saved.Mode != current.Mode || saved.Items == null) throw new InvalidDataException();
                    foreach (var item in saved.Items)
                    {
                        if (item == null || item.Case == null || item.Revision == null || Revision(item.Revision) != item.Revision ||
                            (item.Passed && item.Started == default)) throw new InvalidDataException();
                        if (keys.ContainsKey(item.Case)) MergeAttempt(earliest, item);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            logger.LogWarning("NUTS first-attempt history is unavailable for {Run} ({Reason}).", current.Run, ex.GetType().Name);
            return new([], [], "First-attempt history is unavailable. Reopen the assessment after checking its evidence folder.");
        }
        if (local.Items.Count == 0) notice = "This assessment has no matching observations with a recorded model revision.";
        var passes = earliest.Values.Where(a => a.Passed).GroupBy(a => keys[a.Case]).ToDictionary(g => g.Key, g => g.Count());
        return CreateDifficultyPlan(scenario, passes, notice, token);
    }

    private async Task SaveAttemptsAsync(string folder, FirstAttempts value, CancellationToken token)
    {
        try
        {
            var path = Path.Combine(folder, DifficultyIndex);
            if (File.Exists(path)) return;
            var temporary = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
            try
            {
                await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await JsonSerializer.SerializeAsync(stream, value, JsonOptions, token).ConfigureAwait(false);
                File.Move(temporary, path);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.SaveAttemptsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
