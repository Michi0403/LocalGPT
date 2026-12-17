using LocalGPT.Services.NutsComparison;
using System.Security.Cryptography;
using System.Text;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;

namespace LocalGPT.Validation.Transfer;

internal sealed class TransferChecks
{
    internal void Run(string[] args)
    {
        if (args.Length != 0)
        {
            Environment.ExitCode = new StrategyComparison(new NutsTransferEvaluation()).Run(args);
            return;
        }

        // These are arithmetic controls. No generated row represents an application run.
        var evaluator = new NutsTransferEvaluation();
        string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        var families = Enumerable.Range(0, 51)
            .Select(i => new NutsTransferFamily($"family-{i}", Digest($"synthetic prompt {i}"), i == 50)).ToArray();
        var frozen = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var manifest = new NutsTransferManifest(1, Guid.NewGuid(), frozen, "baseline", "candidate",
            Digest("synthetic settings"), 0.1, 3, families);
        var rows = (from family in families
                    from repetition in Enumerable.Range(1, manifest.Repetitions)
                    from candidate in new[] { false, true }
                    select new NutsTransferOutcome(family.Id, repetition, candidate, Guid.NewGuid(),
                        $"{family.Id}/{repetition}/{candidate}", frozen.AddMinutes(1),
                        candidate ? "candidate" : "baseline", manifest.ConditionsSha256, family.PromptSha256,
                        family.NegativeControl || candidate)).ToArray();
        int checks = 0;
        void Require(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException(name);
            Console.WriteLine($"PASS {name}");
            checks++;
        }
        NutsTransferResult ChangeFirst(NutsTransferOutcome changed) =>
            evaluator.Evaluate(manifest, rows.Select((r, i) => i == 0 ? changed : r).ToArray());
        var positive = evaluator.Evaluate(manifest, rows.Reverse().ToArray());
        Require(positive.Qualified && positive.HeldOutFamilies == 50 && positive.ControlFamilies == 1
            && positive.AssessedRuns == 306 && positive.PlannedRuns == 306 && positive.BaselinePasses == 0
            && positive.CandidatePasses == 150 && positive.Gain == 1 && positive.BestPossibleGain == 1
            && positive.Lower95 > 0 && !positive.IsFutile, "complete paired arithmetic");
        Require(!evaluator.Evaluate(manifest, rows.Select(r => r with { EffectPassed = true }).ToArray()).Qualified, "unchanged baseline");
        var noModelChange = evaluator.Evaluate(manifest, rows.Select(r => r with { SameModelRevisionInBothArms = true }).ToArray());
        Require(!noModelChange.Qualified && noModelChange.AssessedRuns == 306 && noModelChange.CandidatePasses == 150 &&
            noModelChange.Gain == 0, "same model variance contributes no routing gain");
        var tiedPrefix = rows.Take(186).Select(r => r with { EffectPassed = true }).ToArray();
        var stillPossible = evaluator.Evaluate(manifest, tiedPrefix[..184]);
        Require(!stillPossible.Qualified && !stillPossible.IsFutile && stillPossible.BestPossibleGain == 58d / 150,
            "an incomplete trial can still meet the frozen gate");
        var futile = evaluator.Evaluate(manifest, tiedPrefix);
        Require(!futile.Qualified && futile.IsFutile && futile.BestPossibleGain == 57d / 150
            && futile.Gain is null && futile.Lower95 is null, "optimistic bound can rule out an incomplete trial");
        var unchangedPartial = evaluator.Evaluate(manifest, rows[..2].Select(r => r with
            { EffectPassed = null, SameModelRevisionInBothArms = true }).ToArray());
        Require(unchangedPartial.BestPossibleGain == 149d / 150 && unchangedPartial.AssessedRuns == 0,
            "a known unchanged route contributes no possible win");
        var conflictingPair = ChangeFirst(rows[0] with { SameModelRevisionInBothArms = true });
        Require(!conflictingPair.Qualified && conflictingPair.BestPossibleGain is null,
            "inconsistent model-change evidence yields no bound");
        var smallGain = evaluator.Evaluate(manifest, rows.Select(r => r with {
            EffectPassed = r.FamilyId == "family-50" || r.Candidate && r.Repetition == 1 }).ToArray());
        Require(!smallGain.Qualified && smallGain.Gain > manifest.MinimumGain && smallGain.Lower95 < 0, "uncertain effect");
        Require(!evaluator.Evaluate(manifest, rows.Select(r => r with {
            EffectPassed = r.FamilyId == "family-50" || !r.Candidate }).ToArray()).Qualified, "negative gain");
        Require(!evaluator.Evaluate(manifest, rows.Select(r => r.FamilyId == "family-50" && r.Candidate
            ? r with { EffectPassed = false } : r).ToArray()).Qualified, "negative control failure");
        var failedControl = evaluator.Evaluate(manifest, [rows[^1] with { EffectPassed = false }]);
        Require(!failedControl.Qualified && failedControl.IsFutile && failedControl.BestPossibleGain == 1,
            "a failed control stops an incomplete trial regardless of possible gain");
        Require(!evaluator.Evaluate(manifest with { Families = families.Skip(1).ToArray() }, rows).Qualified, "insufficient unseen families");
        Require(!evaluator.Evaluate(manifest with { Families = families[..50] }, rows).Qualified, "missing negative control");
        Require(!evaluator.Evaluate(manifest with { MinimumGain = double.NaN }, rows).Qualified, "invalid predeclared threshold");
        Require(!evaluator.Evaluate(manifest with { Repetitions = 2 }, rows).Qualified, "two repetitions");
        Require(!evaluator.Evaluate(manifest with { Families = [.. families, families[0] with { Id = "new-name" }] }, rows).Qualified, "repeated prompt");
        Require(!evaluator.Evaluate(manifest, rows[..^1]).Qualified, "missing slot");
        var missing = ChangeFirst(rows[0] with { EffectPassed = null });
        Require(!missing.Qualified && missing.AssessedRuns == 305 && missing.PlannedRuns == 306, "unmeasured outcome");
        Require(!ChangeFirst(rows[0] with { CouncilRunId = rows[1].CouncilRunId }).Qualified, "reused run");
        Require(!ChangeFirst(rows[0] with { EvaluatorReceiptId = rows[1].EvaluatorReceiptId }).Qualified, "reused evaluator receipt");
        Require(!ChangeFirst(rows[1] with { CouncilRunId = Guid.NewGuid(), EvaluatorReceiptId = "extra" }).Qualified, "reused slot");
        Require(!ChangeFirst(rows[0] with { StartedAtUtc = frozen }).Qualified, "run predates freeze");
        Require(!ChangeFirst(rows[0] with { ConditionsSha256 = Digest("changed") }).Qualified, "changed settings");
        Require(!ChangeFirst(rows[0] with { PromptSha256 = families[1].PromptSha256 }).Qualified, "wrong task");
        Require(!ChangeFirst(rows[0] with { Revision = manifest.CandidateRevision }).Qualified, "wrong arm revision");
        Console.WriteLine($"{checks} synthetic comparison controls passed.");
        new StrategyControls().Check();
    }
}
