using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Calculates a paired family-level comparison after the caller joins authenticated run and evaluator records.</summary>
public sealed class NutsTransferEvaluation(ILogger<NutsTransferEvaluation> diagnosticLogger)
{
    public NutsTransferResult Evaluate(NutsTransferManifest manifest, IReadOnlyList<NutsTransferOutcome> outcomes)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(manifest);
            ArgumentNullException.ThrowIfNull(outcomes);
            var families = manifest.Families;
            var plannedRuns = 2L * Math.Max(0, manifest.Repetitions) * (families?.Count ?? 0);
            var measured = 0;
            var baselinePasses = 0;
            var candidatePasses = 0;
            var heldOut = 0;
            var controls = 0;
            NutsTransferResult Incomplete(string reason) =>
                new(false, reason, plannedRuns, outcomes.Count, measured, heldOut, controls,
                    baselinePasses, candidatePasses, null, null, null);

            if (manifest.SchemaVersion != 1 || manifest.Id == Guid.Empty || manifest.FrozenAtUtc == default
                || manifest.Repetitions < 3 || !double.IsFinite(manifest.MinimumGain)
                || manifest.MinimumGain is <= 0 or > 1 || !IsDigest(manifest.ConditionsSha256)
                || string.IsNullOrWhiteSpace(manifest.BaselineRevision) || string.IsNullOrWhiteSpace(manifest.CandidateRevision)
                || manifest.BaselineRevision == manifest.CandidateRevision || families is null)
                return Incomplete("Invalid comparison manifest.");

            var familyById = new Dictionary<string, NutsTransferFamily>(StringComparer.OrdinalIgnoreCase);
            var promptHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var family in families)
            {
                if (family is null || string.IsNullOrWhiteSpace(family.Id) || family.Id != family.Id.Trim()
                    || !familyById.TryAdd(family.Id, family) || !IsDigest(family.PromptSha256)
                    || !promptHashes.Add(family.PromptSha256))
                    return Incomplete("A family identifier or frozen prompt digest is missing or repeated.");
                if (family.NegativeControl) controls++;
                else heldOut++;
            }
            if (heldOut < 50 || controls == 0)
                return Incomplete("At least 50 held-out families and a separate negative control are required.");

            var slots = new HashSet<(string Family, int Repetition, bool Candidate)>();
            var sameModelByPair = new Dictionary<(string Family, int Repetition), bool>();
            var runIds = new HashSet<Guid>();
            var receiptIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var functionalPairs = (long)heldOut * manifest.Repetitions;
            // Start with a candidate pass and baseline failure in every functional pair.
            var bestPossibleNetWins = functionalPairs;
            var controlFailed = false;
            foreach (var outcome in outcomes)
            {
                if (outcome is null || string.IsNullOrWhiteSpace(outcome.FamilyId)
                    || !familyById.TryGetValue(outcome.FamilyId, out var family)
                    || outcome.Repetition < 1 || outcome.Repetition > manifest.Repetitions
                    || outcome.StartedAtUtc <= manifest.FrozenAtUtc || outcome.CouncilRunId == Guid.Empty
                    || string.IsNullOrWhiteSpace(outcome.EvaluatorReceiptId) || outcome.EvaluatorReceiptId != outcome.EvaluatorReceiptId.Trim()
                    || outcome.Revision != (outcome.Candidate ? manifest.CandidateRevision : manifest.BaselineRevision)
                    || !string.Equals(outcome.ConditionsSha256, manifest.ConditionsSha256, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(outcome.PromptSha256, family.PromptSha256, StringComparison.OrdinalIgnoreCase))
                    return Incomplete("A receipt does not match the frozen comparison.");
                if (!slots.Add((family.Id, outcome.Repetition, outcome.Candidate))
                    || !runIds.Add(outcome.CouncilRunId) || !receiptIds.Add(outcome.EvaluatorReceiptId))
                    return Incomplete("A planned slot, Council run or evaluator receipt was used more than once.");
                var pair = (family.Id, outcome.Repetition);
                var sameModel = outcome.SameModelRevisionInBothArms;
                if (!sameModelByPair.TryAdd(pair, sameModel) && sameModelByPair[pair] != sameModel)
                    return Incomplete("The two arms disagree on whether the selected model revision changed.");

                if (!family.NegativeControl && (outcome.Candidate
                        ? sameModel || outcome.EffectPassed == false
                        : !sameModel && outcome.EffectPassed == true))
                    bestPossibleNetWins--;

                if (outcome.EffectPassed is not bool passed) continue;
                measured++;
                if (family.NegativeControl)
                {
                    controlFailed |= !passed;
                    continue;
                }
                if (passed)
                {
                    if (outcome.Candidate) candidatePasses++;
                    else baselinePasses++;
                }
            }

            // Family is the independent unit. The repetitions within one family share a task.
            // Each paired family mean lies in [-1, 1]. Hoeffding's two-sided bound uses that
            // range and remains defined for binary outcomes and zero observed variance.
            var bestPossibleGain = (double)bestPossibleNetWins / functionalPairs;
            var radius = Math.Sqrt(2 * Math.Log(40) / heldOut);
            var futile = controlFailed || bestPossibleGain < manifest.MinimumGain || bestPossibleGain - radius <= 0;
            if (slots.Count != plannedRuns || measured != plannedRuns)
                return Incomplete("Planned ordinary runs or independent measurements are missing.") with
                    { BestPossibleGain = bestPossibleGain, IsFutile = futile };

            // Fully measured families have equal repetition counts, so the bound is now the observed gain.
            var gain = bestPossibleGain;
            var lower = Math.Max(-1, gain - radius);
            var upper = Math.Min(1, gain + radius);
            var reason = controlFailed ? "A mandatory negative control failed."
                : gain < manifest.MinimumGain ? "The measured gain missed the frozen practical threshold."
                : lower <= 0 ? "The family-level interval includes zero."
                : "The measured gain met the frozen threshold and all controls passed.";
            return new(!futile, reason, plannedRuns, outcomes.Count, measured, heldOut, controls,
                baselinePasses, candidatePasses, gain, lower, upper) { BestPossibleGain = gain, IsFutile = futile };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsTransferEvaluation.Evaluate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsDigest(string? value)
    {
        try
        {
            return value is { Length: 64 } && value.All(Uri.IsHexDigit);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsTransferEvaluation.IsDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
