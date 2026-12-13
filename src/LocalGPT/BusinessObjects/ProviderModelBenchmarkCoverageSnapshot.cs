namespace LocalGPT.BusinessObjects;

/// <summary>
/// Represents the machine-derived coverage truth for one provider-model benchmark report.
/// </summary>
/// <remarks>
/// Coverage is calculated from provider-qualified target results and task receipts matched to the original plan.
/// </remarks>
public sealed class ProviderModelBenchmarkCoverageSnapshot
{
    /// <summary>Gets the distinct provider-qualified targets with a target result or a plan-matched provider attempt.</summary>
    /// <value>The attempted target count value exposed by <see cref="ProviderModelBenchmarkCoverageSnapshot"/>.</value>
    public int AttemptedTargetCount { get; init; }

    /// <summary>
    /// Gets or sets the successful target count that quantifies the associated provider model benchmark coverage snapshot data.
    /// </summary>
    /// <value>The successful target count value exposed by <see cref="ProviderModelBenchmarkCoverageSnapshot"/>.</value>
    public int SuccessfulTargetCount { get; init; }

    /// <summary>Gets the number of attempted targets without a successful measured recommendation.</summary>
    /// <value>The unresolved target count value exposed by <see cref="ProviderModelBenchmarkCoverageSnapshot"/>.</value>
    public int UnresolvedTargetCount => UnresolvedSelectionKeys.Count;

    /// <summary>Gets the exact provider-qualified identities with target results or recovered attempts.</summary>
    /// <value>The attempted selection keys value exposed by <see cref="ProviderModelBenchmarkCoverageSnapshot"/>.</value>
    public List<string> AttemptedSelectionKeys { get; init; } = [];

    /// <summary>
    /// Gets or sets the successful selection keys collection maintained or exposed by this provider model benchmark coverage snapshot instance for downstream processing.
    /// </summary>
    /// <value>The successful selection keys value exposed by <see cref="ProviderModelBenchmarkCoverageSnapshot"/>.</value>
    public List<string> SuccessfulSelectionKeys { get; init; } = [];

    /// <summary>
    /// Gets or sets the unresolved selection keys collection maintained or exposed by this provider model benchmark coverage snapshot instance for downstream processing.
    /// </summary>
    /// <value>The unresolved selection keys value exposed by <see cref="ProviderModelBenchmarkCoverageSnapshot"/>.</value>
    public List<string> UnresolvedSelectionKeys { get; init; } = [];

    /// <summary>Gets a value indicating whether the mechanically derived arithmetic invariant is satisfied.</summary>
    /// <value>The is arithmetic consistent value exposed by <see cref="ProviderModelBenchmarkCoverageSnapshot"/>.</value>
    public bool IsArithmeticConsistent => AttemptedTargetCount - SuccessfulTargetCount == UnresolvedTargetCount;

    /// <summary>Requested provider routes, when the original plan records them.</summary>
    public int? RequestedTargetCount { get; }

    /// <summary>Requested provider routes excluded before dispatch, when known.</summary>
    public int? BlockedTargetCount { get; }

    /// <summary>Routes admitted after capability filtering, when the original plan records them.</summary>
    public int? EligibleTargetCount { get; }

    /// <summary>Cases scheduled on admitted profiles before stop rules apply, when known.</summary>
    public long? PlannedTaskCount { get; }

    /// <summary>Cases with at least one recorded provider request.</summary>
    public int AttemptedTaskCount { get; }

    /// <summary>Cases that passed their operational checks, including legacy heuristic checks.</summary>
    public int SuccessfulTaskCount { get; }

    /// <summary>Completed cases with only operational evidence and no measured correctness verdict.</summary>
    public int OperationalOnlyTaskCount { get; }

    /// <summary>Cases for which a deterministic answer verdict was available.</summary>
    public int MeasurableTaskCount { get; }

    /// <summary>Cases that earned a positive deterministic answer verdict.</summary>
    public int CorrectTaskCount { get; }

    /// <summary>Cases with an observed provider or execution failure that prevented an answer verdict.</summary>
    public int OperationallyBlockedTaskCount { get; }

    /// <summary>Provider requests recorded across cases, including retries.</summary>
    public int ProviderCallCount { get; }

    /// <summary>One outcome per original planned case, or null if the plan did not survive.</summary>
    public IReadOnlyList<ProviderBenchmarkCaseOutcome>? PlannedCases { get; }

    /// <summary>Recorded, deterministic negative verdicts.</summary>
    public int IncorrectTaskCount => MeasurableTaskCount - CorrectTaskCount;

    /// <summary>Subset of failed cases with an explicit negative JSON format check, including older receipts.</summary>
    public int InvalidFormatTaskCount { get; }

    /// <summary>Cases stopped by a recorded cancellation.</summary>
    public int CancelledTaskCount { get; }

    /// <summary>Planned cases with no determinable outcome.</summary>
    public int? UnmeasuredTaskCount => PlannedCases?.Count(item => item.Disposition == ProviderBenchmarkCaseDisposition.Unmeasured);

    /// <summary>Cases with a measured first-attempt answer, excluding historical unknowns.</summary>
    public int FirstAttemptAssessedCount { get; }

    /// <summary>Cases with a correct first-attempt answer.</summary>
    public int FirstAttemptPassedCount { get; }

    /// <summary>First-to-final changes on unambiguous planned cases. Legacy and conflicting plans have no comparison.</summary>
    public ProviderBenchmarkRetryEvidence? RetryEvidence { get; }

    /// <summary>Receipts outside the surviving plan or with ambiguous case identity.</summary>
    public int? UnmatchedTaskReceiptCount { get; }

    /// <summary>
    /// Initializes a deterministic coverage snapshot from benchmark results without consulting Council reviewer text.
    /// </summary>
    /// <param name="report">The provider benchmark report whose measured target results are authoritative.</param>
    public ProviderModelBenchmarkCoverageSnapshot(ProviderModelBenchmarkReport report)
    {
        ArgumentNullException.ThrowIfNull(report);

        var targets = report.Targets
            .GroupBy(target => target.Model.SelectionKey, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();

        var attemptedSet = targets.Select(target => target.Model.SelectionKey).ToHashSet(StringComparer.OrdinalIgnoreCase);

        SuccessfulSelectionKeys = targets
            .Where(HasSuccessfulMeasuredRecommendation)
            .Select(target => target.Model.SelectionKey)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();

        SuccessfulTargetCount = SuccessfulSelectionKeys.Count;
        RequestedTargetCount = report.RequestedTargets?.Count;
        BlockedTargetCount = report.BlockedTargets?.Count;
        EligibleTargetCount = report.EffectiveTargets?.Count;
        PlannedTaskCount = (long?)report.PlannedTasksPerProfile?.Count * report.PlannedProfiles?.Count;

        IEnumerable<ProviderModelBenchmarkTaskResult> tasks = targets.SelectMany(target => target.Profiles).SelectMany(profile => profile.Tasks)
            .Concat(report.UnlinkedTasks?.Select(item => item.Task) ?? []);
        if (report.PlannedProfiles is { } profiles && report.PlannedTasksPerProfile is { } names)
        {
            var receipts = new Dictionary<(ProviderBenchmarkPlannedProfile Profile, int Ordinal), ProviderModelBenchmarkTaskResult>();
            var unmatched = 0;
            var planned = profiles.ToHashSet();
            var byName = profiles.ToLookup(profile => (profile.TargetSelectionKey, profile.ProfileName));
            void Match(ProviderBenchmarkPlannedProfile? profile, int ordinal, ProviderModelBenchmarkTaskResult receipt)
            {
                if (profile is null || !planned.Contains(profile) || (receipt.PlannedProfile is { } recorded && recorded != profile) ||
                    ordinal < 1 || ordinal > names.Count ||
                    !string.Equals(names[ordinal - 1], receipt.TaskName, StringComparison.Ordinal) ||
                    !receipts.TryAdd((profile, ordinal), receipt))
                    unmatched++;
            }

            foreach (var target in targets)
            foreach (var profile in target.Profiles)
            {
                var identity = new ProviderBenchmarkPlannedProfile(target.Model.SelectionKey, profile.ProfileName,
                    profile.ContextTokens, profile.OutputTokens, profile.OllamaNumGpu);
                for (var index = 0; index < profile.Tasks.Count; index++)
                    Match(identity, index + 1, profile.Tasks[index]);
            }
            foreach (var orphan in report.UnlinkedTasks ?? [])
            {
                var identity = orphan.Task.PlannedProfile;
                if (identity is not null && (identity.TargetSelectionKey != orphan.TargetSelectionKey || identity.ProfileName != orphan.ProfileName))
                {
                    unmatched++;
                    continue;
                }
                if (identity is null)
                {
                    // Pre-v4 task files only identify the profile by its display name.
                    var candidates = byName[(orphan.TargetSelectionKey, orphan.ProfileName)];
                    if (candidates.Count() == 1)
                        identity = candidates.First();
                }
                Match(identity, orphan.TaskOrdinal, orphan.Task);
            }
            UnmatchedTaskReceiptCount = unmatched;
            var outcomes = new List<ProviderBenchmarkCaseOutcome>();
            foreach (var profile in profiles)
            for (var index = 0; index < names.Count; index++)
            {
                receipts.TryGetValue((profile, index + 1), out var receipt);
                outcomes.Add(new(profile, index + 1, names[index], Disposition(receipt), receipt?.EvidenceArtifactId));
            }
            PlannedCases = outcomes;
            // A crash can leave a started call on disk before the engine writes its target summary.
            attemptedSet.UnionWith(receipts.Where(pair => pair.Value.AttemptCount > 0)
                .Select(pair => pair.Key.Profile.TargetSelectionKey));
            tasks = receipts.Values;
            if (unmatched == 0 && planned.Count == profiles.Count && targets.Count == report.Targets.Count)
                RetryEvidence = new ProviderBenchmarkRetryEvidence(tasks);
        }
        AttemptedSelectionKeys = attemptedSet.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList();
        AttemptedTargetCount = AttemptedSelectionKeys.Count;
        var successfulSet = SuccessfulSelectionKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        UnresolvedSelectionKeys = AttemptedSelectionKeys.Where(value => !successfulSet.Contains(value)).ToList();
        foreach (var task in tasks)
        {
            ProviderCallCount += task.AttemptCount;
            if (task.AttemptCount > 0)
                AttemptedTaskCount++;
            if (task.Succeeded)
                SuccessfulTaskCount++;
            if (task.Attempts?.FirstOrDefault() is { Ordinal: 1, Completed: true, AnswerCorrect: bool first })
            {
                FirstAttemptAssessedCount++;
                if (first) FirstAttemptPassedCount++;
            }
            var disposition = Disposition(task);
            if (disposition is ProviderBenchmarkCaseDisposition.Passed or ProviderBenchmarkCaseDisposition.Failed)
            {
                MeasurableTaskCount++;
                if (disposition == ProviderBenchmarkCaseDisposition.Passed)
                    CorrectTaskCount++;
                else if (task.NutsResponseFormatValid == false || task.Failure == ProviderBenchmarkTaskFailure.InvalidResponseFormat)
                    InvalidFormatTaskCount++;
            }
            else if (disposition == ProviderBenchmarkCaseDisposition.Blocked)
            {
                OperationallyBlockedTaskCount++;
            }
            else if (disposition == ProviderBenchmarkCaseDisposition.Cancelled)
                CancelledTaskCount++;
            else if (disposition == ProviderBenchmarkCaseDisposition.Operational)
                OperationalOnlyTaskCount++;
        }
    }

    private ProviderBenchmarkCaseDisposition Disposition(ProviderModelBenchmarkTaskResult? task)
    {
        return task?.Failure switch
        {
            ProviderBenchmarkTaskFailure.Cancelled => ProviderBenchmarkCaseDisposition.Cancelled,
            ProviderBenchmarkTaskFailure.TimedOut or ProviderBenchmarkTaskFailure.RepetitionStopped
                or ProviderBenchmarkTaskFailure.ProviderHttpFailure or ProviderBenchmarkTaskFailure.ProviderConnectionFailure
                or ProviderBenchmarkTaskFailure.ProviderFailure or ProviderBenchmarkTaskFailure.NoAnswer => ProviderBenchmarkCaseDisposition.Blocked,
            _ => (task?.NutsAnswerCorrect ?? task?.AnswerCorrect) switch
            {
                true => ProviderBenchmarkCaseDisposition.Passed,
                false => ProviderBenchmarkCaseDisposition.Failed,
                null when task?.ResponseCompleted == true || task?.Succeeded == true => ProviderBenchmarkCaseDisposition.Operational,
                _ => ProviderBenchmarkCaseDisposition.Unmeasured
            }
        };
    }

    /// <summary>
    /// Determines whether successful measured recommendation for <see cref="ProviderModelBenchmarkCoverageSnapshot"/>, keeping the operation consistent with the state and invariants of the surrounding provider model benchmark coverage snapshot workflow.
    /// </summary>
    /// <param name="target">A provider-qualified benchmark target result.</param>
    /// <returns><see langword="true"/> only when the target completed without a target error and produced a recommendation profile.</returns>
    private bool HasSuccessfulMeasuredRecommendation(ProviderModelBenchmarkTargetResult target)
    {
        return string.IsNullOrWhiteSpace(target.Error)
            && !string.IsNullOrWhiteSpace(target.Recommendation.ProfileName);
    }
}

/// <summary>Measures the extra calls on matched tasks with a verifiable first and final outcome.</summary>
public sealed class ProviderBenchmarkRetryEvidence
{
    /// <summary>Number of tasks with multiple recorded calls, including unfinished histories.</summary>
    public int RetriedCases { get; }
    /// <summary>Number of retried tasks with comparable outcomes.</summary>
    public int ComparableCases { get; }
    /// <summary>Tasks that changed from an incorrect answer or provider failure to a correct answer.</summary>
    public int RecoveredCases { get; }
    /// <summary>Tasks that lost an initially correct answer.</summary>
    public int LostCases { get; }
    /// <summary>Additional provider calls on comparable tasks, excluding the initial requests.</summary>
    public long ExtraCalls { get; }
    /// <summary>Summed recorded duration of additional calls on comparable tasks. Concurrent durations can overlap.</summary>
    public decimal ExtraMilliseconds { get; }

    /// <summary>Compares each unique, plan-matched task once. No timing or outcome is inferred for missing attempts.</summary>
    public ProviderBenchmarkRetryEvidence(IEnumerable<ProviderModelBenchmarkTaskResult> tasks)
    {
        foreach (var task in tasks)
        {
            if (task.AttemptCount < 2) continue;
            RetriedCases++;
            if (task.Attempts is not { } attempts || attempts.Count != task.AttemptCount ||
                attempts.Where((attempt, i) => attempt.Ordinal != i + 1 || !attempt.Completed || attempt.ElapsedMilliseconds < 0 ||
                    !Comparable(attempt)).Any() ||
                attempts[^1].Failure != task.Failure || attempts[^1].AnswerCorrect != task.AnswerCorrect ||
                task.NutsAnswerCorrect is bool nuts && nuts != task.AnswerCorrect ||
                task.Succeeded != (task.AnswerCorrect == true) ||
                task.AnswerCorrect.HasValue && task.ResponseCompleted != true ||
                task.Succeeded && task.NutsResponseFormatValid == false ||
                task.Failure == ProviderBenchmarkTaskFailure.InvalidResponseFormat && task.NutsResponseFormatValid == true)
                continue;

            ComparableCases++;
            ExtraCalls += attempts.Count - 1;
            for (var index = 1; index < attempts.Count; index++)
                ExtraMilliseconds += attempts[index].ElapsedMilliseconds;
            if (attempts[0].AnswerCorrect == true)
            {
                if (!task.Succeeded) LostCases++;
            }
            else if (task.Succeeded) RecoveredCases++;
        }

        bool Comparable(ProviderBenchmarkAttempt attempt) => attempt.Failure switch
        {
            null => attempt.AnswerCorrect == true,
            // Role correction can carry a measured negative answer, or only an operational refusal.
            ProviderBenchmarkTaskFailure.WrongAnswer or ProviderBenchmarkTaskFailure.InvalidResponseFormat
                or ProviderBenchmarkTaskFailure.ResponseCriteriaUnmet => attempt.AnswerCorrect == false,
            ProviderBenchmarkTaskFailure.TimedOut or ProviderBenchmarkTaskFailure.RepetitionStopped or ProviderBenchmarkTaskFailure.NoAnswer
                or ProviderBenchmarkTaskFailure.ProviderHttpFailure or ProviderBenchmarkTaskFailure.ProviderConnectionFailure
                or ProviderBenchmarkTaskFailure.ProviderFailure => attempt.AnswerCorrect is null,
            _ => false
        };
    }
}

/// <summary>Single disposition projected from an original plan slot and the receipt for that slot.</summary>
public sealed record ProviderBenchmarkCaseOutcome(ProviderBenchmarkPlannedProfile Profile, int TaskOrdinal, string TaskName,
    ProviderBenchmarkCaseDisposition Disposition, string? EvidenceArtifactId);

/// <summary>Operational cases returned an answer without a deterministic correctness verdict.</summary>
public enum ProviderBenchmarkCaseDisposition { Passed, Failed, Operational, Blocked, Cancelled, Unmeasured }
