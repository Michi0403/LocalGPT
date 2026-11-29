namespace LocalGPT.BusinessObjects;

/// <summary>
/// Represents the machine-derived coverage truth for one provider-model benchmark report.
/// </summary>
/// <remarks>
/// Coverage is calculated only from provider-qualified target results. Council/model prose is not an input.
/// </remarks>
public sealed class ProviderModelBenchmarkCoverageSnapshot
{
    /// <summary>Gets the distinct provider-qualified targets returned by the benchmark engine.</summary>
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

    /// <summary>Gets the exact provider-qualified identities returned by the measurement engine.</summary>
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

    /// <summary>Cases scheduled on admitted profiles before stop rules apply, when known.</summary>
    public long? PlannedTaskCount { get; }

    /// <summary>Cases with at least one recorded provider request.</summary>
    public int AttemptedTaskCount { get; }

    /// <summary>Cases that passed their operational checks, including legacy heuristic checks.</summary>
    public int SuccessfulTaskCount { get; }

    /// <summary>Cases for which a deterministic answer verdict was available.</summary>
    public int MeasurableTaskCount { get; }

    /// <summary>Cases that earned a positive deterministic answer verdict.</summary>
    public int CorrectTaskCount { get; }

    /// <summary>Cases with an observed provider or execution failure that prevented an answer verdict.</summary>
    public int OperationallyBlockedTaskCount { get; }

    /// <summary>Provider requests recorded across cases, including retries.</summary>
    public int ProviderCallCount { get; }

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

        AttemptedSelectionKeys = targets
            .Select(target => target.Model.SelectionKey)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();

        SuccessfulSelectionKeys = targets
            .Where(HasSuccessfulMeasuredRecommendation)
            .Select(target => target.Model.SelectionKey)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var successfulSet = SuccessfulSelectionKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        UnresolvedSelectionKeys = AttemptedSelectionKeys
            .Where(value => !successfulSet.Contains(value))
            .ToList();
        AttemptedTargetCount = AttemptedSelectionKeys.Count;
        SuccessfulTargetCount = SuccessfulSelectionKeys.Count;
        RequestedTargetCount = report.RequestedTargets?.Count;
        BlockedTargetCount = report.BlockedTargets?.Count;
        PlannedTaskCount = (long?)report.PlannedTasksPerProfile?.Count * report.PlannedProfiles?.Count;

        var tasks = targets.SelectMany(target => target.Profiles).SelectMany(profile => profile.Tasks)
            .Concat(report.UnlinkedTasks?.Select(item => item.Task) ?? []);
        foreach (var task in tasks)
        {
            ProviderCallCount += task.AttemptCount;
            if (task.AttemptCount > 0)
                AttemptedTaskCount++;
            if (task.Succeeded)
                SuccessfulTaskCount++;
            var verdict = task.NutsAnswerCorrect ?? task.AnswerCorrect;
            if (verdict.HasValue)
            {
                MeasurableTaskCount++;
                if (verdict.Value)
                    CorrectTaskCount++;
            }
            else if (task.Failure is ProviderBenchmarkTaskFailure.Cancelled or ProviderBenchmarkTaskFailure.TimedOut
                or ProviderBenchmarkTaskFailure.RepetitionStopped or ProviderBenchmarkTaskFailure.ProviderHttpFailure
                or ProviderBenchmarkTaskFailure.ProviderConnectionFailure or ProviderBenchmarkTaskFailure.ProviderFailure)
            {
                OperationallyBlockedTaskCount++;
            }
        }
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
