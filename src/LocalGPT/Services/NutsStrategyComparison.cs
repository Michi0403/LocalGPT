using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services.NutsComparison;

// One arithmetic and validation contract for the operator's offline check and the protected Council journal.
/// <summary>Identifies a strategy for comparing frozen trial results.</summary>
internal enum Strategy { Ordinary, Fixed, Learned }
internal enum Delivery { Verified, Incorrect, MissingArtifact, TimedOut, Exhausted, Failed, Unmeasured }
internal sealed record StrategyFamily(string Id, string PromptSha256, string VerifierSha256, bool NegativeControl);
internal sealed record StrategyPlan(int SchemaVersion, Guid TrialId, DateTimeOffset FrozenAtUtc,
    string ConditionsSha256, string OrdinarySha256, string FixedSha256, string LearnedSha256,
    int MaxActions, int MaxMilliseconds, double MinimumGain, int Repetitions, StrategyFamily[] Families)
{
    internal string Policy(Strategy strategy) => strategy switch
    {
        Strategy.Ordinary => OrdinarySha256,
        Strategy.Fixed => FixedSha256,
        Strategy.Learned => LearnedSha256,
        _ => throw new InvalidDataException("Unknown strategy.")
    };
}
internal sealed record StrategyReceipt(string PlanSha256, string Family, int Repetition, Strategy Strategy,
    Guid RunId, Guid EvaluatorReceiptId, DateTimeOffset StartedAtUtc, string ConditionsSha256,
    string PromptSha256, string VerifierSha256, string ServedPolicySha256, string DecisionSha256,
    int Actions, int Milliseconds, Delivery Delivery);
internal sealed record StrategyPage(int Page, int PageCount, int FamilyCount, int ReceiptCount, string PlanSha256,
    string EvidenceSha256, StrategyPlan Plan, StrategyReceipt[] Receipts);
internal sealed record StrategyTotals(Strategy Strategy, int Passes, int ControlFailures, int Unmeasured,
    long Actions, long Milliseconds, IReadOnlyDictionary<Delivery, int> Dispositions);
internal sealed record StrategyGain(double Gain, double Lower95, double Upper95);
internal sealed record StrategyReport(bool MeetsThresholds, string Reason, int Planned, int Observed,
    StrategyTotals[] Totals, int? ChangedDecisions = null, double? FixedMinusOrdinary = null,
    StrategyGain? LearnedMinusOrdinary = null, StrategyGain? LearnedMinusFixed = null,
    StrategyGain? Attributable = null);

internal sealed partial class StrategyComparison(ILogger diagnosticLogger, NutsTransferEvaluation transfer)
{
    internal const int MinimumAssessmentFamilies = 50;
    internal const int MaximumFamilies = 10000;

    internal string EvidencePin(string planPin, IEnumerable<StrategyReceipt> rows)
    {
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(Convert.FromHexString(planPin));
            foreach (var row in rows)
                hash.AppendData(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(row, Json)));
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StrategyComparison.EvidencePin failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal StrategyPage Export(StrategyPlan plan, string pin, StrategyReceipt[] rows, int page)
    {
        try
        {
            var pages = (Math.Max(plan.Families.Length, rows.Length) + 49) / 50;
            return new(page, pages, plan.Families.Length, rows.Length, pin, EvidencePin(pin, rows),
                plan with { Families = plan.Families.Skip(page * 50).Take(50).ToArray() }, rows.Skip(page * 50).Take(50).ToArray());
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StrategyComparison.Export failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal JsonSerializerOptions Json { get; } = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        AllowDuplicateProperties = false,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    internal StrategyReport Evaluate(byte[] rawPlan, string pin, StrategyReceipt[] rows)
    {
        try
        {
            if (!Same(pin, Convert.ToHexString(SHA256.HashData(rawPlan))))
                throw new InvalidDataException("The plan differs from its independent pin.");
            var plan = JsonSerializer.Deserialize<StrategyPlan>(rawPlan, Json) ?? throw new InvalidDataException("Missing plan.");
            var strategies = Enum.GetValues<Strategy>();
            if (plan.SchemaVersion != 1 || plan.TrialId == Guid.Empty || plan.FrozenAtUtc == default ||
                plan.FrozenAtUtc > DateTimeOffset.UtcNow || plan.Families.Length is <= MinimumAssessmentFamilies or > MaximumFamilies ||
                plan.Repetitions is < 3 or > 100 || plan.MaxActions < 1 || plan.MaxMilliseconds < 1 ||
                !double.IsFinite(plan.MinimumGain) || plan.MinimumGain is < 0.1 or > 1 || !Digest(plan.ConditionsSha256) ||
                strategies.Any(s => !Digest(plan.Policy(s))) || strategies.Select(plan.Policy).Distinct(StringComparer.OrdinalIgnoreCase).Count() != 3)
                throw new InvalidDataException("Invalid strategy plan, threshold, common budget or policy revisions.");
            var families = new Dictionary<string, StrategyFamily>(StringComparer.OrdinalIgnoreCase);
            var prompts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var family in plan.Families)
                if (family is null || string.IsNullOrWhiteSpace(family.Id) || family.Id != family.Id.Trim() ||
                    !families.TryAdd(family.Id, family) || !Digest(family.PromptSha256) ||
                    !prompts.Add(family.PromptSha256) || !Digest(family.VerifierSha256))
                    throw new InvalidDataException("Invalid or repeated family, task or verifier contract.");
            var tasks = plan.Families.Where(f => !f.NegativeControl).ToArray();
            if (tasks.Length < MinimumAssessmentFamilies || tasks.Length == families.Count)
                throw new InvalidDataException("Require at least 50 assessment families and a separate control.");

            var planned = families.Count * plan.Repetitions * strategies.Length;
            var slots = new Dictionary<(string, int, Strategy), StrategyReceipt>();
            var runs = new HashSet<Guid>();
            var receipts = new HashSet<Guid>();
            foreach (var row in rows)
            {
                if (row is null || !families.TryGetValue(row.Family, out var family) || row.Family != family.Id ||
                    row.Repetition < 1 || row.Repetition > plan.Repetitions || !Enum.IsDefined(row.Delivery) ||
                    row.StartedAtUtc <= plan.FrozenAtUtc || row.StartedAtUtc > DateTimeOffset.UtcNow ||
                    !Same(row.PlanSha256, pin) || !Same(row.ConditionsSha256, plan.ConditionsSha256) ||
                    !Same(row.PromptSha256, family.PromptSha256) || !Same(row.VerifierSha256, family.VerifierSha256) ||
                    !Same(row.ServedPolicySha256, plan.Policy(row.Strategy)) || !Digest(row.DecisionSha256) ||
                    row.Actions < 0 || row.Actions > plan.MaxActions || row.Milliseconds < 0 || row.Milliseconds > plan.MaxMilliseconds ||
                    row.RunId == Guid.Empty || row.EvaluatorReceiptId == Guid.Empty || !runs.Add(row.RunId) ||
                    !receipts.Add(row.EvaluatorReceiptId) || !slots.TryAdd((row.Family, row.Repetition, row.Strategy), row))
                    throw new InvalidDataException("Unmatched, out-of-budget or reused strategy evidence.");
            }

            var totals = strategies.Select(strategy =>
            {
                var arm = rows.Where(x => x.Strategy == strategy).ToArray();
                return new StrategyTotals(strategy, arm.Count(x => !families[x.Family].NegativeControl && x.Delivery == Delivery.Verified),
                    arm.Count(x => families[x.Family].NegativeControl && x.Delivery is not (Delivery.Verified or Delivery.Unmeasured)),
                    arm.Count(x => x.Delivery == Delivery.Unmeasured), arm.Sum(x => (long)x.Actions), arm.Sum(x => (long)x.Milliseconds),
                    arm.GroupBy(x => x.Delivery).ToDictionary(group => group.Key, group => group.Count()));
            }).ToArray();
            var failedControl = totals.Any(x => x.ControlFailures > 0);
            if (rows.Length != planned || totals.Any(x => x.Unmeasured > 0))
                return new(false, failedControl ? "Control failed in an incomplete trial." : "Missing slots or measurements.",
                    planned, rows.Length, totals);

            // Keep the existing paired evaluator as the arithmetic and control gate. No repetition
            // is an independent family. Never credit a win to learning if the executed choice was identical.
            var changes = rows.Count(x => x.Strategy == Strategy.Learned && !families[x.Family].NegativeControl &&
                !Same(x.DecisionSha256, slots[(x.Family, x.Repetition, Strategy.Fixed)].DecisionSha256));
            var radius = Math.Sqrt(2 * Math.Log(40 * 3) / tasks.Length);
            StrategyGain Compare(Strategy baseline, bool attribution)
            {
                var manifest = new NutsTransferManifest(1, plan.TrialId, plan.FrozenAtUtc, plan.Policy(baseline),
                    plan.LearnedSha256, plan.ConditionsSha256, plan.MinimumGain, plan.Repetitions,
                    plan.Families.Select(f => new NutsTransferFamily(f.Id, f.PromptSha256, f.NegativeControl)).ToArray());
                var paired = rows.Where(x => x.Strategy == baseline || x.Strategy == Strategy.Learned).Select(x =>
                {
                    var passed = x.Delivery == Delivery.Verified;
                    if (attribution && passed && x.Strategy == Strategy.Learned && !families[x.Family].NegativeControl)
                    {
                        var reference = slots[(x.Family, x.Repetition, baseline)];
                        if (Same(x.DecisionSha256, reference.DecisionSha256) && reference.Delivery != Delivery.Verified)
                            passed = false;
                    }
                    return new NutsTransferOutcome(x.Family, x.Repetition, x.Strategy == Strategy.Learned, x.RunId,
                        x.EvaluatorReceiptId.ToString("N"), x.StartedAtUtc, plan.Policy(x.Strategy), x.ConditionsSha256, x.PromptSha256, passed);
                }).ToArray();
                var result = transfer.Evaluate(manifest, paired);
                var gain = result.Gain ?? throw new InvalidDataException("Invalid paired projection.");
                return new(gain, Math.Max(-1, gain - radius), Math.Min(1, gain + radius));
            }
            var ordinary = Compare(Strategy.Ordinary, false);
            var fixedPolicy = Compare(Strategy.Fixed, false);
            var attributable = Compare(Strategy.Fixed, true);
            var met = !failedControl && new[] { ordinary, fixedPolicy, attributable }.All(x =>
                x.Gain >= plan.MinimumGain && x.Lower95 > 0);
            return new(met, failedControl ? "Mandatory control failed." : met ? "Comparison thresholds met." :
                "Insufficient measured or attributable gain.", planned, rows.Length, totals, changes,
                ordinary.Gain - fixedPolicy.Gain, ordinary, fixedPolicy, attributable);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StrategyComparison.Evaluate failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool Same(string a, string b)
    {
        try
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StrategyComparison.Same failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private bool Digest(string? value)
    {
        try
        {
            return value is { Length: 64 } && value.All(Uri.IsHexDigit);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("StrategyComparison.Digest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
