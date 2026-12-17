using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Text.Json;
using LocalGPT.BusinessObjects;

internal static class RetryQualification
{
    internal static async Task VerifyAsync(ProviderModelReference model, ProviderBenchmarkPlannedProfile profile)
    {
        var stopped = ProviderBenchmarkTaskFailure.RepetitionStopped;
        var wrong = ProviderBenchmarkTaskFailure.WrongAnswer;
        ProviderBenchmarkAttempt Attempt(int ordinal, ProviderBenchmarkTaskFailure? failure) =>
            new(ordinal, DateTimeOffset.UnixEpoch, ordinal == 1 ? 900 : ordinal * 100, failure,
                failure == wrong ? false : failure is null ? true : null);
        ProviderModelBenchmarkTaskResult Case(string name, params ProviderBenchmarkAttempt[] attempts) => new()
        {
            TaskName = name, PlannedProfile = profile, AttemptCount = attempts.Length, Attempts = [.. attempts],
            Succeeded = attempts[^1].AnswerCorrect == true, Failure = attempts[^1].Failure,
            AnswerCorrect = attempts[^1].AnswerCorrect, ResponseCompleted = attempts[^1].AnswerCorrect.HasValue
        };
        var conflict = Case("conflicting", Attempt(1, stopped), Attempt(2, null));
        conflict.NutsAnswerCorrect = false;
        var legacy = Case("unknown", Attempt(1, stopped), Attempt(2, null));
        legacy.Attempts = null;
        var cases = new[]
        {
            Case("recovered", Attempt(1, stopped), Attempt(2, wrong), Attempt(3, null)),
            Case("role correction", Attempt(1, wrong) with { Failure = ProviderBenchmarkTaskFailure.ResponseCriteriaUnmet }, Attempt(2, null)),
            Case("ungraded refusal", Attempt(1, ProviderBenchmarkTaskFailure.ResponseCriteriaUnmet), Attempt(2, null)),
            Case("lost", Attempt(1, null), Attempt(2, wrong)),
            Case("repeated", Attempt(1, stopped), Attempt(2, stopped)),
            Case("first", Attempt(1, null)),
            Case("in flight", Attempt(1, stopped), Attempt(2, null) with { Completed = false, AnswerCorrect = null }),
            Case("misordered", Attempt(1, stopped), Attempt(3, null)),
            Case("invalid timing", Attempt(1, stopped), Attempt(2, null) with { ElapsedMilliseconds = -1 }),
            Case("ungraded", Attempt(1, null) with { AnswerCorrect = null }, Attempt(2, null)),
            Case("cancelled", Attempt(1, stopped), Attempt(2, ProviderBenchmarkTaskFailure.Cancelled)),
            conflict, legacy
        };
        var report = new ProviderModelBenchmarkReport
        {
            PlannedProfiles = [profile], PlannedTasksPerProfile = cases.Select(item => item.TaskName).ToList(),
            UnlinkedTasks = cases.Select((task, i) => new ProviderBenchmarkUnlinkedTask(model.SelectionKey, profile.ProfileName, i + 1, task)).ToList()
        };
        var restored = JsonSerializer.Deserialize<ProviderModelBenchmarkReport>(JsonSerializer.Serialize(report))!;
        var coverage = new ProviderModelBenchmarkCoverageSnapshot(restored);
        if (coverage.RetryEvidence is not { RetriedCases: 12, ComparableCases: 4, RecoveredCases: 2, LostCases: 1,
                ExtraCalls: 5, ExtraMilliseconds: 1100 })
            throw new InvalidDataException("Unexpected retry counts or duration " + JsonSerializer.Serialize(coverage.RetryEvidence));
        var summary = await AuditSummaryFixture.VisibleTextAsync(restored);
        foreach (var expected in new[] { "Retried cases with comparable outcomes 4 of 12", "Correct answers recovered by retries 2",
            "First-pass successes lost on retry 1", "Extra calls on comparable cases 5" })
            if (!summary.Contains(expected, StringComparison.Ordinal))
                throw new InvalidDataException($"Retry audit lacks '{expected}'.");
        restored.Targets = [new() { Model = model }, new() { Model = model }];
        if (new ProviderModelBenchmarkCoverageSnapshot(restored).RetryEvidence is not null)
            throw new InvalidDataException("A duplicate target was silently treated as unique.");
        restored.Targets = [];
        restored.PlannedProfiles = null;
        if (new ProviderModelBenchmarkCoverageSnapshot(restored).RetryEvidence is not null ||
            !(await AuditSummaryFixture.VisibleTextAsync(restored)).Contains("Retry comparison unavailable", StringComparison.Ordinal))
            throw new InvalidDataException("Legacy results without a plan implied a retry comparison.");
        Console.WriteLine("Passed matched retry effort, recovery, regression, incomplete history and rendered audit checks.");
    }
}
