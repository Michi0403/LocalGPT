using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed class DifficultyQualification
{
    private readonly NutsBenchmarkAssessment assessment = new(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);
    private readonly DateTimeOffset start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private object Call(string method, params object?[] values) =>
        typeof(NutsBenchmarkAssessment).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(assessment, values)!;

    private string Digest(int model) => Convert.ToHexString(SHA256.HashData(BitConverter.GetBytes(model)));

    private ProviderModelBenchmarkReport Run(NutsBenchmarkScenario scenario, params int[] models)
    {
        var report = new ProviderModelBenchmarkReport
        {
            ExecutionKind = "DirectProvider", Disposition = ProviderBenchmarkRunDisposition.Completed,
            DirectRouteRevisions = []
        };
        Call("Freeze", scenario, report);
        foreach (var model in models)
        {
            var route = new ProviderModelReference
            {
                ProviderName = "fixture", Endpoint = $"http://127.0.0.1:{32000 + report.Targets.Count}", ModelName = $"subject-{model}",
                RevisionDigest = Digest(model)
            };
            report.DirectRouteRevisions.Add(route.SelectionKey, "sha256:" + route.RevisionDigest.ToLowerInvariant());
            report.Targets.Add(new()
            {
                Model = route,
                Profiles = [new()
                {
                    ProfileName = "base",
                    Tasks = scenario.Cases.Select(item => new ProviderModelBenchmarkTaskResult
                    {
                        TaskName = item.Name.Trim(), AttemptCount = 1, Succeeded = true, ResponseCompleted = true,
                        NutsResponseFormatValid = true, NutsAnswerCorrect = true, AnswerCorrect = true,
                        Attempts = [new(1, start.AddMinutes(model), 20, null, true)]
                    }).ToList()
                }]
            });
        }
        return report;
    }

    private async Task<JsonElement> Plan(string method, params object?[] values)
    {
        var task = (Task)Call(method, values);
        await task;
        return JsonSerializer.SerializeToElement(task.GetType().GetProperty("Result")!.GetValue(task), json);
    }

    private void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException("NUTS difficulty: " + reason);
    }

    public async Task VerifyAsync()
    {
        var root = Directory.CreateTempSubdirectory("nuts-difficulty-");
        try
        {
            var text = new BenchmarkResources().Text("DefaultTeamsScenario");
            var all = (NutsBenchmarkScenario)Call("Parse", text);
            var baseline = new NutsBenchmarkScenario { Name = "Practice", Cases = all.Cases.Take(2).ToList() };
            var original = (string)Call("Serialize", baseline);
            Check(!original.Contains("difficulty", StringComparison.OrdinalIgnoreCase), "baseline serialization changed");
            Task<JsonElement> Direct(NutsBenchmarkScenario scenario, ProviderModelBenchmarkReport report, bool save = false)
            {
                if (save) Directory.CreateDirectory(Path.Combine(root.FullName, report.RunId.ToString("N")));
                return Plan("DirectDifficultyAsync", scenario, report, root.FullName, save, CancellationToken.None);
            }
            int Count(JsonElement plan, int row = 0) => plan.GetProperty("rows")[row].GetProperty("firstPasses").GetInt32();
            NutsBenchmarkScenario Next(JsonElement plan) => (NutsBenchmarkScenario)Call("Parse", plan.GetProperty("batches")[0].GetRawText());

            var repeated = Run(baseline, 1, 2, 3, 3, 4, 5, 6, 7, 8);
            var retry = repeated.Targets[4].Profiles[0].Tasks[0];
            retry.AttemptCount = 2;
            retry.Attempts!.Add(new(2, start.AddHours(1), 2, null, true));
            var later = repeated.Targets[5];
            var failed = Run(baseline, 5).Targets[0].Profiles.Single();
            failed.Tasks[0].Attempts = [new(1, start, 8, ProviderBenchmarkTaskFailure.WrongAnswer, false)];
            later.Profiles.Add(failed);
            repeated.Targets[6].Profiles[0].Tasks[0].NutsResponseFormatValid = false;
            repeated.Targets[7].VerifiedRevisionDigest = Digest(99);
            repeated.Targets[8].Profiles[0].Tasks[0].Attempts = null;
            var first = await Direct(baseline, repeated);
            Check(Count(first) == 3 && Count(first, 1) == 7 && Next(first).Cases.Count == 1, "retry, alias, or role aggregation");
            Check(Next(first).Cases.Single().Difficulty?.OriginalName == baseline.Cases[1].Name, "wrong case advanced");
            var good = Run(baseline, 1, 2, 3, 4);
            var plan = await Direct(baseline, good);
            var harder = Next(plan);
            Check(harder.Cases.Count == 2 && harder.Cases.All(c => c.Difficulty?.Level == 2), "four first passes");
            Check(harder.Cases[1].Prompt.Contains(baseline.Cases[0].Prompt, StringComparison.Ordinal) &&
                JsonElement.DeepEquals(harder.Cases[1].Expected["related"], JsonSerializer.SerializeToElement(baseline.Cases[0].Expected)),
                "related role exercise and answer");
            Check(plan.GetRawText() == (await Direct(baseline, good)).GetRawText() &&
                original == (string)Call("Serialize", baseline), "regeneration changed source or result");
            Check(Count(await Direct(harder, Run(harder, 1, 2, 3))) == 3, "level one evidence leaked");
            var third = Next(await Direct(harder, Run(harder, 1, 2, 3, 4)));
            Check(third.Cases.All(c => c.Difficulty?.Level == 3) &&
                third.Cases[0].Difficulty!.ParentSha256 != harder.Cases[0].Difficulty!.ParentSha256, "recursive new level");
            VerifyAnswer(baseline.Cases[1], harder.Cases[1], 80);
            VerifyAnswer(harder.Cases[1], third.Cases[1], harder.Cases[1].Expected["audit"].EnumerateArray().Last().GetInt32());

            var sealedCases = new NutsBenchmarkScenario { Name = "Qualification", HeldOut = true, Cases = baseline.Cases };
            Check((await Direct(sealedCases, Run(sealedCases, 1, 2, 3, 4))).GetProperty("batches").GetArrayLength() == 0, "held-out leak");
            Check((await Direct(harder, good)).GetProperty("rows").GetArrayLength() == 0, "wrong definition accepted");
            good.Disposition = ProviderBenchmarkRunDisposition.Cancelled;
            Check((await Direct(baseline, good)).GetProperty("rows").GetArrayLength() == 0, "cancelled assessment accepted");
            var complete = await Direct(all, Run(all, 1, 2, 3, 4));
            var variants = complete.GetProperty("batches").EnumerateArray().SelectMany(b =>
                ((NutsBenchmarkScenario)Call("Parse", b.GetRawText())).Cases).ToList();
            Check(variants.Count == 71 && variants.Zip(all.Cases).All(pair =>
                pair.First.TeamKey == pair.Second.TeamKey && pair.First.Role == pair.Second.Role &&
                pair.First.Family == pair.Second.Family && pair.First.Prompt.Contains(pair.Second.Prompt, StringComparison.Ordinal)),
                "default scenario coverage");
            var large = new NutsBenchmarkScenario
            {
                Name = "Size guard", Cases = Enumerable.Range(1, 25).Select(n => new NutsBenchmarkCase
                {
                    Name = $"case-{n}", TeamKey = "audit", Role = $"auditor-{n}",
                    Prompt = new string('x', n == 1 ? 12000 : 10000), Expected = baseline.Cases[1].Expected
                }).ToList()
            };
            var split = await Direct(large, Run(large, 1, 2, 3, 4));
            Check(split.GetProperty("rows")[0].GetProperty("notice").ValueKind == JsonValueKind.String &&
                split.GetProperty("batches").GetArrayLength() > 1 &&
                split.GetProperty("batches").EnumerateArray().Sum(b =>
                    ((NutsBenchmarkScenario)Call("Parse", b.GetRawText())).Cases.Count) == 24,
                "oversize notice or batch split");

            await Direct(baseline, Run(baseline, 1, 2, 3), true);
            var fourth = Run(baseline, 3, 4);
            var combined = await Direct(baseline, fourth, true);
            Check(Count(combined) == 4 && (await Direct(baseline, fourth)).GetRawText() == combined.GetRawText(), "saved run deduplication");
            var revised = (NutsBenchmarkScenario)Call("Parse", original);
            revised.Cases[0].Expected["result"] = JsonSerializer.SerializeToElement("new key");
            var fresh = await Direct(revised, Run(revised, 1));
            Check(Count(fresh) == 1 && Count(fresh, 1) == 4, "an edited answer inherited previous evidence");
            var reference = "Shared reference";
            revised.Attachments = [new("reference.txt", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(reference))), reference)];
            var attached = await Direct(revised, Run(revised, 1, 2, 3, 5));
            Check(Count(attached, 1) == 4 && Next(attached).Attachments!.Single().Text == reference,
                "attachment isolation and reuse");
            foreach (var file in root.GetFiles("*.json", SearchOption.AllDirectories))
            {
                var index = await File.ReadAllTextAsync(file.FullName);
                Check(!index.Contains("127.0.0.1") && !index.Contains(baseline.Cases[0].Name) && !index.Contains("prompt"), "private payload in index");
            }
            await VerifyNativeAsync(baseline, root.CreateSubdirectory("native").FullName);
            Console.WriteLine("Passed NUTS first-attempt progression, all 71 cases, two promotions, stored history and native provenance.");
        }
        finally { root.Delete(true); }
    }

    private void VerifyAnswer(NutsBenchmarkCase source, NutsBenchmarkCase next, int initial)
    {
        var prompt = next.Prompt.Split("Read adjustments (ID=delta) in order: ").Last();
        var parts = prompt.Split(". Ignore cancelled ID ");
        var skip = int.Parse(parts[1].Split(' ')[0]);
        var seen = new HashSet<int> { skip };
        var audit = new List<int>();
        foreach (var entry in parts[0].Split(", "))
        {
            var fields = entry.Split('=');
            if (seen.Add(int.Parse(fields[0]))) audit.Add(initial += int.Parse(fields[1]));
        }
        bool Accepted()
        {
            var answer = new Dictionary<string, object> { ["answer"] = source.Expected, ["audit"] = audit };
            if (next.Expected.TryGetValue("related", out var related)) answer["related"] = related;
            return ((ValueTuple<bool, bool>)Call("AssessAnswer", JsonSerializer.Serialize(answer), next.Expected)).Item2;
        }
        Check(Accepted(), "independent solution rejected");
        audit[^1]++;
        Check(!Accepted(), "wrong running total accepted");
    }

    private async Task VerifyNativeAsync(NutsBenchmarkScenario scenario, string root)
    {
        var routes = Enumerable.Range(1, 5).ToDictionary(n => $"route-{n}", n => Digest(Math.Min(n, 4)));
        var resultType = typeof(NativeNutsAssessmentService).GetNestedType("Result", BindingFlags.NonPublic)!;
        var result = JsonSerializer.Deserialize(JsonSerializer.Serialize(new
        {
            AssessmentId = Guid.NewGuid(),
            Cases = scenario.Cases.Select((item, index) => new
            {
                RunId = Guid.NewGuid(), Case = item.Name, Status = "Completed", EffectiveTeam = item.TeamKey,
                ProviderTurns = routes.Keys.Select((route, n) => new
                {
                    Route = route, Order = n, item.Role, StartedAtUtc = start.UtcDateTime, CompletedAtUtc = start.AddSeconds(1).UtcDateTime
                }),
                Outcomes = routes.Select((route, n) => new
                {
                    Subject = route.Key, Step = n, AnswerSha256 = Digest(10), Status = "Correct",
                    FirstAttempt = index == 0 || n > 0, MeasuredRevision = route.Value, Reviews = Array.Empty<string>()
                })
            })
        }), resultType)!;
        var plan = await Plan("NativeDifficultyAsync", scenario, result, routes, routes.Keys.ToArray(), root, false, CancellationToken.None);
        var rows = plan.GetProperty("rows");
        Check(rows[0].GetProperty("firstPasses").GetInt32() == 4 && rows[1].GetProperty("firstPasses").GetInt32() == 3,
            "native duplicate or corrected response");

        var changed = JsonSerializer.SerializeToNode(result, resultType)!;
        var attempts = changed["Cases"]![0]!["Outcomes"]!;
        attempts[0]!["ProviderAttempts"] = 2;
        attempts[1]!["PlanningRetried"] = true;
        var restored = JsonSerializer.Deserialize(changed, resultType)!;
        var checkedPlan = await Plan("NativeDifficultyAsync", scenario, restored, routes, routes.Keys.ToArray(), root, false, CancellationToken.None);
        Check(checkedPlan.GetProperty("rows")[0].GetProperty("firstPasses").GetInt32() == 2,
            "a stale first-attempt flag cannot override recorded provider or planning retries");
    }
}
