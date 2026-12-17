using LocalGPT.Services;
using LocalGPT.Services.NutsComparison;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LocalGPT.Validation.Transfer;

internal sealed class StrategyControls
{
    internal void Check()
    {
        var count = 0;
        void Require(bool good, string description)
        {
            if (!good) throw new InvalidOperationException(description);
            Console.WriteLine($"PASS {description}");
            count++;
        }
        void Reject(Action action, string description)
        {
            try { action(); }
            catch (Exception e) when (e is InvalidDataException or JsonException)
            {
                Require(true, description);
                return;
            }
            throw new InvalidOperationException(description);
        }

        var evaluator = new StrategyComparison(new NutsTransferEvaluation());
        string Pin(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
        string Hash(string value) => Pin(Encoding.UTF8.GetBytes(value));
        var families = Enumerable.Range(0, 51).Select(i =>
            new StrategyFamily($"synthetic-{i}", Hash($"task-{i}"), Hash($"check-{i}"), i == 50)).ToArray();
        var plan = new StrategyPlan(1, Guid.NewGuid(), DateTimeOffset.UnixEpoch, Hash("common"), Hash("configured"),
            Hash("fixed"), Hash("learned"), 8, 1000, 0.1, 3, families);
        byte[] Serialize(StrategyPlan input) => JsonSerializer.SerializeToUtf8Bytes(input, evaluator.Json);
        var raw = Serialize(plan);
        var pin = Pin(raw);
        var rows = (from family in families
                    from repetition in Enumerable.Range(1, 3)
                    from strategy in Enum.GetValues<Strategy>()
                    select new StrategyReceipt(pin, family.Id, repetition, strategy, Guid.NewGuid(), Guid.NewGuid(),
                        plan.FrozenAtUtc.AddHours(1), plan.ConditionsSha256, family.PromptSha256, family.VerifierSha256,
                        plan.Policy(strategy), Hash($"choice-{strategy}"), 4, 400,
                        family.NegativeControl || strategy == Strategy.Learned ? Delivery.Verified : Delivery.Incorrect)).ToArray();
        StrategyReport Evaluate(StrategyReceipt[] input) => evaluator.Evaluate(raw, pin, input);
        var folder = Directory.CreateTempSubdirectory("strategy-pages-");
        try
        {
            var evidencePin = evaluator.EvidencePin(pin, rows);
            var pages = Enumerable.Range(0, 10).Select(i => evaluator.Export(plan, pin, rows, i)).ToArray();
            void Save(int index, StrategyPage value) => File.WriteAllBytes(Path.Combine(folder.FullName, $"{index}.json"),
                JsonSerializer.SerializeToUtf8Bytes(value, evaluator.Json));
            for (var index = 0; index < pages.Length; index++) Save(index, pages[index]);
            StrategyReport ReadPages() => evaluator.EvaluatePages(folder.FullName, pin, evidencePin);
            Require(ReadPages() is { MeetsThresholds: true, Observed: 459, ChangedDecisions: 150 }, "protected page replay");
            Reject(() => evaluator.EvaluatePages(folder.FullName, Hash("wrong plan"), evidencePin), "wrong independent plan pin");
            Reject(() => evaluator.EvaluatePages(folder.FullName, pin, Hash("wrong evidence")), "wrong independent evidence pin");
            Save(1, pages[0]);
            Reject(() => ReadPages(), "reused page");
            Save(1, pages[1] with { Plan = pages[1].Plan with { MaxActions = 9 } });
            Reject(() => ReadPages(), "different header on a later page");
            Save(1, pages[1] with { Plan = pages[1].Plan with { Families = [families[50] with { Id = "renamed" }] } });
            Reject(() => ReadPages(), "changed family despite unchanged approval pins");
            Save(1, pages[1]);
            Save(9, pages[9] with { Receipts = pages[9].Receipts.Reverse().ToArray() });
            Reject(() => ReadPages(), "reordered approved measurements");
            Save(9, pages[9] with { Receipts = pages[9].Receipts.Select(x => x with { Actions = 3 }).ToArray() });
            Reject(() => ReadPages(), "changed effort despite unchanged approval pins");
            File.Delete(Path.Combine(folder.FullName, "9.json"));
            Reject(() => ReadPages(), "missing final page");
        }
        finally { folder.Delete(recursive: true); }
        var valid = Evaluate(JsonSerializer.Deserialize<StrategyReceipt[]>(
            JsonSerializer.SerializeToUtf8Bytes(rows.Reverse(), evaluator.Json), evaluator.Json)!);
        Require(valid is { MeetsThresholds: true, Planned: 459, Observed: 459, ChangedDecisions: 150,
            FixedMinusOrdinary: 0, LearnedMinusFixed.Gain: 1, LearnedMinusOrdinary.Gain: 1, Attributable.Gain: 1 } &&
            valid.Attributable.Lower95 is > 0.56 and < 0.57 &&
            valid.Totals.All(x => x.Actions == 612 && x.Milliseconds == 61200), "three arms, effort and simultaneous family bounds");
        Require(Evaluate([]) is { MeetsThresholds: false, Planned: 459, Observed: 0, Attributable: null }, "preflight gives no gain");
        Require(Evaluate(rows[..^1]) is { MeetsThresholds: false, Observed: 458, LearnedMinusFixed: null }, "absent control slot");
        var missing = Evaluate([rows[0] with { Delivery = Delivery.Unmeasured }, .. rows.Skip(1)]);
        Require(!missing.MeetsThresholds && missing.LearnedMinusOrdinary is null && missing.Totals[0].Unmeasured == 1,
            "unmeasured evidence cannot be treated as baseline failure");
        Require(!Evaluate([.. rows[..^1], rows[^1] with { Delivery = Delivery.Failed }]).MeetsThresholds, "mandatory control failed");
        var same = rows.Select(x => x.Strategy == Strategy.Learned ? x with { DecisionSha256 = rows[1].DecisionSha256 } : x).ToArray();
        Require(Evaluate(same) is { MeetsThresholds: false, ChangedDecisions: 0, LearnedMinusFixed.Gain: 1, Attributable.Gain: 0 },
            "variance with unchanged decisions cannot qualify");
        var loss = Evaluate([same[0], same[1] with { Delivery = Delivery.Verified },
            same[2] with { Delivery = Delivery.Failed }, .. same.Skip(3)]);
        Require(loss.Attributable!.Gain == -1d / 150, "unchanged decisions cannot hide losses");
        foreach (var arm in new[] { Strategy.Ordinary, Strategy.Fixed })
            Require(!Evaluate(rows.Select(x => x.Strategy == arm ? x with { Delivery = Delivery.Verified } : x).ToArray()).MeetsThresholds,
                $"a tie against {arm} stops qualification");
        var effort = Evaluate(rows.Select(x => x.Strategy == Strategy.Learned && x.Family != "synthetic-50"
            ? x with { Delivery = x.Repetition switch { 1 => Delivery.TimedOut, 2 => Delivery.Exhausted, _ => Delivery.MissingArtifact } }
            : x).ToArray());
        Require(effort is { MeetsThresholds: false, LearnedMinusFixed.Gain: 0 } &&
            effort.Totals[2].Dispositions[Delivery.MissingArtifact] == 50, "timeouts, exhaustion and missing artifacts remain failures");
        var uncertain = Evaluate(rows.Select(x => x.Strategy == Strategy.Learned && x.Family != "synthetic-50" && x.Repetition > 1
            ? x with { Delivery = Delivery.Incorrect } : x).ToArray());
        Require(uncertain is { MeetsThresholds: false, LearnedMinusFixed.Gain: > 0.32, LearnedMinusFixed.Lower95: < 0 },
            "additional repetitions never increase the independent family count");

        // Ten repetitions make a gain of exactly one tenth representable on either side of the family cutoff.
        foreach (var size in new[] { 957, 958 })
        {
            var boundary = plan with
            {
                TrialId = Guid.NewGuid(), Repetitions = 10,
                Families = Enumerable.Range(0, size + 1).Select(i =>
                    new StrategyFamily($"threshold-{i}", Hash($"task-{i}"), Hash($"check-{i}"), i == size)).ToArray()
            };
            var bytes = Serialize(boundary);
            var digest = Pin(bytes);
            var sample = (from family in boundary.Families
                          from repetition in Enumerable.Range(1, boundary.Repetitions)
                          from template in rows.Take(3)
                          select template with
                          {
                              PlanSha256 = digest, Family = family.Id, Repetition = repetition, RunId = Guid.NewGuid(),
                              EvaluatorReceiptId = Guid.NewGuid(), PromptSha256 = family.PromptSha256,
                              VerifierSha256 = family.VerifierSha256,
                              Delivery = family.NegativeControl || repetition <= 5 ||
                                  repetition == 6 && template.Strategy == Strategy.Learned ? Delivery.Verified : Delivery.Incorrect
                          }).ToArray();
            var result = evaluator.Evaluate(bytes, digest, sample);
            Require(result.MeetsThresholds == (size == 958) && result.Attributable is { Gain: 0.1 } gain &&
                (gain.Lower95 > 0) == (size == 958), $"ten-point gain at {size} independent families");
            if (size == 958)
            {
                var win = Array.FindIndex(sample, x => x.Repetition == 6 && x.Strategy == Strategy.Learned);
                sample[win] = sample[win] with { DecisionSha256 = Hash("choice-Fixed") };
                Require(evaluator.Evaluate(bytes, digest, sample) is
                    { MeetsThresholds: false, LearnedMinusFixed.Gain: 0.1, Attributable.Gain: < 0.1 },
                    "one unchanged-decision win removes threshold credit");
            }
        }

        void RejectFirst(StrategyReceipt row, string why) => Reject(() => Evaluate([row, .. rows.Skip(1)]), why);
        var first = rows[0];
        RejectFirst(first with { PlanSha256 = Hash("another plan") }, "different trial");
        RejectFirst(first with { ConditionsSha256 = Hash("another machine") }, "changed comparison conditions");
        RejectFirst(first with { PromptSha256 = families[1].PromptSha256 }, "wrong prompt");
        RejectFirst(first with { VerifierSha256 = families[1].VerifierSha256 }, "changed verification contract");
        RejectFirst(first with { ServedPolicySha256 = plan.FixedSha256 }, "served wrong policy");
        RejectFirst(first with { StartedAtUtc = plan.FrozenAtUtc }, "pre-freeze receipt");
        RejectFirst(first with { Actions = 9 }, "action ceiling");
        RejectFirst(first with { Milliseconds = 1001 }, "time ceiling");
        RejectFirst(first with { DecisionSha256 = "" }, "missing execution choice");
        RejectFirst(first with { RunId = rows[2].RunId }, "cross-arm run reuse");
        RejectFirst(first with { EvaluatorReceiptId = rows[2].EvaluatorReceiptId }, "cross-arm verifier reuse");
        RejectFirst(first with { Repetition = 2 }, "reused strategy slot");
        Reject(() => evaluator.Evaluate(raw, Hash("changed"), []), "wrong external plan pin");
        void RejectPlan(StrategyPlan invalid, string why)
        {
            var bytes = Serialize(invalid);
            Reject(() => evaluator.Evaluate(bytes, Pin(bytes), []), why);
        }
        RejectPlan(plan with { FixedSha256 = plan.LearnedSha256 }, "indistinguishable policy revisions");
        RejectPlan(plan with { MinimumGain = 0.09 }, "lowered practical threshold");
        RejectPlan(plan with { Repetitions = 2 }, "insufficient paired repetitions");
        RejectPlan(plan with { Families = families[1..] }, "fewer than fifty families");
        RejectPlan(plan with { Families = families.Select(x => x with { NegativeControl = false }).ToArray() }, "no control");
        RejectPlan(plan with { Families = [.. families, families[0] with { Id = "repeat" }] }, "renamed task");
        foreach (var edit in new[] { "\"SchemaVersion\":1,\"SchemaVersion\":1,", "\"Extra\":4,\"SchemaVersion\":1,", "" })
        {
            var bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(raw).Replace("\"SchemaVersion\":1,", edit));
            Reject(() => evaluator.Evaluate(bytes, Pin(bytes), []), "strict comparison JSON");
        }
        Console.WriteLine($"{count} synthetic three-strategy controls passed.");
    }
}
