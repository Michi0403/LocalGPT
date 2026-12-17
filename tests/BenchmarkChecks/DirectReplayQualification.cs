using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal static class DirectReplayQualification
{
    internal static void Verify()
    {
        VerifyStockCheck();
        var root = Directory.CreateTempSubdirectory("nuts-replay-");
        try { VerifyIn(root.FullName); }
        finally { root.Delete(recursive: true); }
    }

    private static void VerifyStockCheck()
    {
        var sheet = new StockSheet("goods", "Shop", ["Item", "On hand"], "Sum",
            [new("Pens", 7, 5, 1), new("Paper", 30, 0, 3)]);
        JsonElement Example(object pens, object paper, string range = "B2:B3", string name = "Shop") =>
            JsonSerializer.SerializeToElement(new
            {
                sheetName = name,
                rows = new object[][] { ["Item", "On hand"], ["Pens", pens], ["Paper", paper], ["Sum", new { sum = range }] }
            });
        var scenario = new NutsBenchmarkScenario { Cases = [new() { Family = "goods" }] };
        var ledger = new StockLedger("fixture", [sheet]);
        var diagnostic = new StockLedgerReplay(ledger, scenario);
        diagnostic.Record(0, Example(11, 27), true);
        diagnostic.Record(0, Example(3, 27), false);
        if (sheet.Diagnose(Example(3, 27)) != "row 2 reversed delta"
            || sheet.Diagnose(Example(0, 27)) != "row 2 zero"
            || sheet.Diagnose(Example(5, 27)) != "row 2 received amount only"
            || sheet.Diagnose(Example(11, 30)) != "row 3 unchanged"
            || sheet.Diagnose(Example("11", 27)) != "row 2 type"
            || sheet.Diagnose(Example(11, 27, "B2:B2")) != "total formula"
            || sheet.Diagnose(Example(11, 27, name: "shop")) != "worksheet name"
            || (sheet with { TotalLabel = "Total" }).Diagnose(Example(11, 27)) != "labels or order"
            || (sheet with { Items = [sheet.Items[1], sheet.Items[0]] }).Diagnose(Example(27, 11)) != "labels or order"
            || (sheet with { Items = [sheet.Items[0]] }).Diagnose(Example(11, 27)) != "layout"
            || sheet.Diagnose(Example(10, 28)) != "row 2 other quantity + row 3 other quantity")
            throw new InvalidDataException("A stock fault was misclassified.");
        void MustReject(Action operation)
        {
            try { operation(); }
            catch (InvalidDataException) { return; }
            throw new InvalidDataException("Accepted inconsistent ledger evidence.");
        }
        MustReject(() => diagnostic.Record(0, Example(11, 27), false));
        MustReject(() => new StockLedgerReplay(ledger, new() { HeldOut = true, Cases = scenario.Cases }));
        MustReject(() => new StockLedgerReplay(ledger with { Cases = [sheet with { Family = "another" }] }, scenario));
        MustReject(() => (sheet with { Items = [sheet.Items[0], sheet.Items[0]] }).Validate());
        MustReject(() => (sheet with { Items = [new("Pens", 7, -5, 1)] }).Validate());
        Console.WriteLine("Passed independent stock movement, label, formula, calibration and conflicting score controls.");

        var reference = sheet.CreateReference();
        if (reference.Sha256 != "7C617FDD3A22F7BC453CA3DA9E1C75BA81C21345B037E46683E83B200A95F084")
            throw new InvalidDataException("The independent Python worksheet reference changed.");
        var balances = new StockBalanceReplay(ledger, new());
        var incorrect = Example(3, 30, "B2:B2");
        var saved = incorrect.GetRawText();
        if (balances.Record(1, 0, Example(11, 27)) != new StockBalanceReplay.Outcome(false, true, 0) ||
            balances.Record(1, 0, incorrect) != new StockBalanceReplay.Outcome(false, true, 3) ||
            balances.Record(2, 0, Example("11", 27)) != new StockBalanceReplay.Outcome(true, false, 0) ||
            balances.Record(2, 0, Example(3, 27, name: "Another")) != new StockBalanceReplay.Outcome(false, false, 1) ||
            incorrect.GetRawText() != saved)
            throw new InvalidDataException("Incorrect simulated balance review or mutating replay.");
        // The same total can hide incorrect rows or a formula that omits an item with a zero balance.
        if (balances.Record(2, 0, Example(10, 28)) != new StockBalanceReplay.Outcome(false, true, 2))
            throw new InvalidDataException("The same total concealed different balances.");
        var empty = sheet with { Items = [sheet.Items[0], new("Paper", 30, 0, 30)] };
        var other = new StockBalanceReplay(new StockLedger("fixture", [empty]), new());
        if (other.Record(1, 0, Example(11, 0, "B2:B2")) != new StockBalanceReplay.Outcome(false, true, 1))
            throw new InvalidDataException("The same cached sum concealed the wrong range.");
        var large = sheet with { Items = [new("Pens", int.MaxValue, int.MaxValue, 0), sheet.Items[1]] };
        new StockBalanceReplay(new StockLedger("fixture", [large]), new()).Record(1, 0, Example(4294967294L, 27));
        var changedLedger = new StockLedger("fixture", [sheet]);
        var pinned = new StockBalanceReplay(changedLedger, new());
        changedLedger.Cases[0] = sheet with { Items = [new("Pens", 7, 5, 2), sheet.Items[1]] };
        MustReject(() => pinned.Record(1, 0, Example(10, 27)));
        Console.WriteLine("Passed independent worksheet digest, changed ledger, large balances, equal totals and cached formula controls.");
        MustReject(() => balances.VerifyChanges(incorrect, Example(11, 27), ["B2", "B3"]));
        MustReject(() => balances.VerifyChanges(incorrect, Example(11, 27, name: "Another"), ["B2", "B3", "B4"]));
        Console.WriteLine("Passed simulated balance review, correction scope, refusal, remaining errors and receipt immutability.");
    }

    private static void VerifyIn(string root)
    {
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var scenario = new NutsBenchmarkScenario
        {
            Name = "replay control", HeldOut = true,
            Cases = [new() { Name = "one", TeamKey = "team", Role = "author", Prompt = "Return the fixture value.",
                Expected = new() { ["value"] = JsonSerializer.SerializeToElement(4) } }]
        };
        var scenarioFile = Path.Combine(root, "scenario.json");
        File.WriteAllBytes(scenarioFile, JsonSerializer.SerializeToUtf8Bytes(scenario, json));
        var model = new ProviderModelReference { ModelName = "replay", Endpoint = "http://fixture.invalid" };
        var key = model.SelectionKey;
        var profile = new ProviderBenchmarkPlannedProfile(key, "small", 2048, 128, null);
        var run = new ProviderModelBenchmarkReport
        {
            ExecutionKind = "DirectProvider", Disposition = ProviderBenchmarkRunDisposition.Running,
            StartedAtUtc = DateTimeOffset.UnixEpoch, RequestedTargets = [key], EffectiveTargets = [key], BlockedTargets = [],
            PlannedProfiles = [profile], PlannedTasksPerProfile = ["one"]
        };
        const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
        var scorer = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        typeof(NutsBenchmarkAssessment).GetMethod("Freeze", methods)!.Invoke(scorer, [scenario, run]);
        var tasks = (IReadOnlyList<ProviderModelBenchmarkTaskDefinition>)typeof(NutsBenchmarkAssessment)
            .GetMethod("CreateTasks", methods)!.Invoke(scorer, [scenario])!;
        var directory = Directory.CreateDirectory(Path.Combine(root, run.RunId.ToString("N"))).FullName;
        void Write<T>(string file, T data) => File.WriteAllBytes(Path.Combine(directory, file), JsonSerializer.SerializeToUtf8Bytes(data, json));
        var archive = new ProviderModelBenchmarkEvidenceArchive { SchemaVersion = 4, Report = run };
        Write("plan.json", archive);
        var pin = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, "plan.json"))));
        string Replay()
        {
            using var output = new StringWriter();
            new DirectEvidenceReplay(output).Verify(directory, scenarioFile, pin);
            return output.ToString();
        }
        void Reject(string reason)
        {
            try { Replay(); }
            catch (InvalidDataException error) when (error.Message.Contains(reason, StringComparison.Ordinal)) { return; }
            throw new InvalidDataException("Replay accepted inconsistent evidence. Expected rejection for " + reason);
        }
        var receipt = new ProviderModelBenchmarkTaskEvidenceArchive
        {
            SchemaVersion = 4, RunId = run.RunId, PlannedProfile = profile, TargetSelectionKey = key, ProfileName = profile.ProfileName,
            TaskOrdinal = 1, TaskName = "one", TaskPrompt = tasks[0].Prompt, AttemptCount = 1,
            Attempts = [new(1, DateTimeOffset.UnixEpoch, 0, null, null, Completed: false)]
        };
        Write("task-one.json", receipt);
        if (!Replay().Contains("0/1 final, 1 unfinished, 0 calls on final cases", StringComparison.Ordinal))
            throw new InvalidDataException("An unfinished receipt changed the denominator.");
        receipt.Attempts = [new(1, DateTimeOffset.UnixEpoch, 3, null, true)];
        receipt.Succeeded = true;
        receipt.NutsAnswerCorrect = receipt.AnswerCorrect = receipt.ResponseCompleted = receipt.NutsResponseFormatValid = true;
        receipt.ResponseText = System.Net.WebUtility.HtmlEncode("""{"value":4}""");
        Write("task-one.json", receipt);
        // Isolate duplicate identity from terminal filename matching regardless of directory enumeration order.
        Write("task-other.json", receipt);
        Reject("Duplicate");
        File.Delete(Path.Combine(directory, "task-other.json"));
        var saved = new ProviderModelBenchmarkTaskResult
        {
            TaskName = "one", EvidenceArtifactId = $"{run.RunId:N}/task-one.json", PlannedProfile = profile,
            AttemptCount = 1, Attempts = receipt.Attempts, AnswerCorrect = true, ResponseCompleted = true,
            NutsResponseFormatValid = true, NutsAnswerCorrect = true, Succeeded = true
        };
        var result = new ProviderModelBenchmarkProfileResult { ProfileName = profile.ProfileName,
            ContextTokens = profile.ContextTokens, OutputTokens = profile.OutputTokens, Tasks = [saved] };
        run.Targets = [new() { Model = model, Profiles = [result] }];
        run.Disposition = ProviderBenchmarkRunDisposition.Completed;
        Write("report.json", archive);
        var replay = Replay();
        if (!replay.Contains("Held-out scenario", StringComparison.Ordinal) || replay.Contains("Matched calibration") || replay.Contains("finals/h") ||
            !replay.Contains("1/1 final", StringComparison.Ordinal) || !replay.Contains("Correct 1", StringComparison.Ordinal) ||
            replay.Contains(key, StringComparison.Ordinal) || replay.Contains(tasks[0].Prompt, StringComparison.Ordinal))
            throw new InvalidDataException("Intact replay lost its result or leaked the fixture input.");

        void CheckReport(Action change, Action restore, string reason = "does not match the plan")
        {
            change();
            Write("report.json", archive);
            Reject(reason);
            restore();
            Write("report.json", archive);
        }
        var heldOut = run.NutsHeldOutScenarioSha256;
        CheckReport(() => run.NutsHeldOutScenarioSha256 = "", () => run.NutsHeldOutScenarioSha256 = heldOut);
        CheckReport(() => run.EffectiveTargets = [], () => run.EffectiveTargets = [key]);
        CheckReport(() => run.Disposition = ProviderBenchmarkRunDisposition.Running, () => run.Disposition = ProviderBenchmarkRunDisposition.Completed);
        CheckReport(() => run.Targets[0].Profiles.Add(result), () => run.Targets[0].Profiles.RemoveAt(1), "duplicate or unplanned profile");
        CheckReport(() => run.Targets[0].Profiles.Add(new() { ProfileName = "unplanned" }),
            () => run.Targets[0].Profiles.RemoveAt(1), "duplicate or unplanned profile");
        CheckReport(() => saved.PlannedProfile = profile with { OutputTokens = 256 }, () => saved.PlannedProfile = profile, "disagrees with a task");
        File.Delete(Path.Combine(directory, "task-one.json"));
        Reject("missing or unfinished");
        result.Tasks.Clear();
        Write("report.json", archive);
        Reject("missing or unfinished");
        File.AppendAllText(Path.Combine(directory, "plan.json"), " ");
        Reject("pinned SHA-256");
        Console.WriteLine("Passed pinned direct replay, in-flight accounting, terminal identity and missing evidence controls.");

        // Two hosts with the same model name, one additional profile and one route without evidence.
        File.Delete(Path.Combine(directory, "report.json"));
        var secondKey = new ProviderModelReference { ModelName = model.ModelName, Endpoint = "http://other.invalid" }.SelectionKey;
        var absent = new ProviderModelReference { ModelName = "absent", Endpoint = model.Endpoint }.SelectionKey;
        var second = profile with { TargetSelectionKey = secondKey };
        var large = profile with { ProfileName = "large", ContextTokens = 4096 };
        scenario = new() { Name = scenario.Name, HeldOut = false, Cases = scenario.Cases };
        File.WriteAllBytes(scenarioFile, JsonSerializer.SerializeToUtf8Bytes(scenario, json));
        run.NutsHeldOutScenarioSha256 = string.Empty;
        typeof(NutsBenchmarkAssessment).GetMethod("Freeze", methods)!.Invoke(scorer, [scenario, run]);
        run.Targets = [];
        run.Disposition = ProviderBenchmarkRunDisposition.Running;
        run.RequestedTargets = [key, secondKey, absent];
        run.EffectiveTargets = [key, secondKey, absent];
        run.PlannedProfiles = [profile, large, second, profile with { TargetSelectionKey = absent }];
        void SavePlan()
        {
            Write("plan.json", archive);
            pin = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(directory, "plan.json"))));
        }
        SavePlan();
        Write("task-two.json", new ProviderModelBenchmarkTaskEvidenceArchive
        {
            SchemaVersion = 4, RunId = run.RunId, PlannedProfile = second, TargetSelectionKey = secondKey, ProfileName = second.ProfileName,
            CapturedAtUtc = DateTimeOffset.UnixEpoch.AddHours(21),
            TaskOrdinal = 1, TaskName = "one", TaskPrompt = tasks[0].Prompt, AttemptCount = 2,
            Failure = ProviderBenchmarkTaskFailure.ProviderHttpFailure,
            Attempts = [new(1, DateTimeOffset.UnixEpoch, 4, ProviderBenchmarkTaskFailure.ProviderHttpFailure, null),
                        new(2, DateTimeOffset.UnixEpoch.AddSeconds(1), 5, ProviderBenchmarkTaskFailure.ProviderHttpFailure, null)]
        });
        Write("task-large.json", new ProviderModelBenchmarkTaskEvidenceArchive
        {
            SchemaVersion = 4, RunId = run.RunId, PlannedProfile = large, TargetSelectionKey = key, ProfileName = large.ProfileName,
            TaskOrdinal = 1, TaskName = "one", TaskPrompt = tasks[0].Prompt, AttemptCount = 1,
            Attempts = [new(1, DateTimeOffset.UnixEpoch, 0, null, null, Completed: false)]
        });
        receipt.CapturedAtUtc = DateTimeOffset.UnixEpoch.AddHours(24);
        Write("task-one.json", receipt);
        var snapshot = Replay();
        if (!snapshot.Contains("Calibration scenario") ||
            !snapshot.Contains("Last 3h through latest final, by endpoint [1, 0]. At 0.333 finals/h across all endpoints, 2 remaining would take 0.25 days") ||
            !snapshot.Contains("Last 24h through latest final, by endpoint [1, 1]. At 0.083 finals/h across all endpoints, 2 remaining would take 1.00 days") ||
            !snapshot.Contains("Endpoint 1 (2 routes) 1/3 final, 1 unfinished, 1 without receipts, 1 graded, 0 ungraded.") ||
            !snapshot.Contains("Endpoint 2 (1 route) 1/1 final, 0 unfinished, 0 without receipts, 0 graded, 1 ungraded.") ||
            snapshot.Contains(".invalid") || snapshot.Contains(tasks[0].Prompt) || snapshot.Contains("absent"))
            throw new InvalidDataException("Endpoint grouping changed the planned denominators or disclosed a route.");
        receipt.CapturedAtUtc = DateTimeOffset.UnixEpoch.AddHours(19);
        Write("task-one.json", receipt);
        var shortRun = Replay();
        if (shortRun.Contains("Last 24h") || !shortRun.Contains("Last 3h through latest final, by endpoint [1, 1]"))
            throw new InvalidDataException("Replay extrapolated a partial window or included a newer unfinished receipt.");
        receipt.CapturedAtUtc = DateTimeOffset.UnixEpoch.AddHours(-1);
        Write("task-one.json", receipt);
        if (Replay().Contains("finals/h")) throw new InvalidDataException("Replay projected a rate for inconsistent timestamps.");
        receipt.CapturedAtUtc = DateTimeOffset.UtcNow.AddDays(1);
        Write("task-one.json", receipt);
        if (Replay().Contains("finals/h")) throw new InvalidDataException("Replay projected a rate for a future receipt.");
        receipt.CapturedAtUtc = DateTimeOffset.UnixEpoch.AddHours(24);
        Write("task-one.json", receipt);
        Console.WriteLine("Passed rolling 3h and 24h pace, window boundaries, retries, unfinished cases and clock checks.");
        var checkpoint = Path.Combine(root, "restart.continuation.json");
        void Checkpoint(bool verify) => new DirectEvidenceReplay(TextWriter.Null).Verify(directory, scenarioFile, pin,
            continuation: index => index.SaveOrCheck(directory, checkpoint, verify));
        Checkpoint(false);
        Checkpoint(true);
        var raw = File.ReadAllText(checkpoint);
        var progress = JsonSerializer.Deserialize<DirectContinuation>(raw)!;
        if (raw.Contains(".invalid") || raw.Contains(tasks[0].Prompt) || raw.Contains("absent") ||
            progress.Profiles is not [
                { PlanOrdinal: 1, EndpointOrdinal: 1, Missing: [], InFlight: [], FinalOperationalFailures: [] },
                { PlanOrdinal: 2, EndpointOrdinal: 1, Missing: [], InFlight: [1] },
                { PlanOrdinal: 3, EndpointOrdinal: 2, Missing: [], InFlight: [], FinalOperationalFailures: [1] },
                { PlanOrdinal: 4, EndpointOrdinal: 1, Missing: [1], InFlight: [] }])
            throw new InvalidDataException("Continuation lost or exposed a case.");
        try { Checkpoint(false); throw new InvalidDataException("Replaced a prior checkpoint."); }
        catch (IOException) { }
        void RequireStale()
        {
            try { Checkpoint(true); }
            catch (InvalidDataException ex) when (ex.Message.Contains("stale", StringComparison.Ordinal)) { return; }
            throw new InvalidDataException("A stale checkpoint was reused.");
        }
        File.AppendAllText(checkpoint, " ");
        RequireStale();
        File.WriteAllText(checkpoint, raw);
        receipt.PlannedProfile = large;
        receipt.ProfileName = large.ProfileName;
        Write("task-large.json", receipt);
        RequireStale();
        Console.WriteLine("Passed restart snapshot, unavailable host, in-flight, late completion and tamper controls.");
        run.BlockedTargets = [secondKey];
        SavePlan();
        Reject("admitted routes");
        Console.WriteLine("Passed calibration and held-out labels, anonymous endpoint grouping, blocked routes and ungraded failures.");
        CheckMatchedBudgets();
    }

    private static void CheckMatchedBudgets()
    {
        var small = new ProviderBenchmarkPlannedProfile("local-one", "small", 100, 10, null);
        var next = small with { ProfileName = "next", ContextTokens = 200, OutputTokens = 20 };
        var comparison = new DirectProfileComparison();
        void Record(ProviderBenchmarkPlannedProfile profile, int ordinal, string outcome, string id = "fixture")
        {
            comparison.Record(profile, new()
            {
                TargetStableId = id, TaskOrdinal = ordinal,
                Attempts = [new(1, DateTimeOffset.UnixEpoch, ordinal, null, null)]
            }, outcome);
        }
        Record(small, 1, "InvalidFormat");
        Record(next, 1, "Correct");
        Record(small, 2, "Correct");
        Record(next, 2, "WrongContent");
        Record(small, 3, "WrongContent");
        Record(next, 3, "Correct");
        Record(small, 4, "ProviderHttpFailure");
        Record(next, 4, "Correct");
        var partial = small with { TargetSelectionKey = "partial" };
        var changed = small with { TargetSelectionKey = "changed" };
        var other = next with { TargetSelectionKey = "changed" };
        for (var i = 1; i <= 4; i++)
        {
            Record(partial, i, "Correct");
            Record(changed, i, "Correct");
            Record(other, i, "InvalidFormat", "different");
        }
        using var output = new StringWriter();
        comparison.Write(output, [small, next, partial, next with { TargetSelectionKey = "partial" }, changed, other], 4);
        var text = output.ToString();
        if (!text.Contains("1/3 complete routes with consistent IDs, 3/4 route-task pairs") ||
            !text.Contains("100/10 tokens, 1 correct, 1 invalid format, 3 calls, 6 summed ms") ||
            !text.Contains("200/20 tokens, 2 correct, 0 invalid format, 2 gained (1 from invalid format), 1 lost, 3 calls, 6 summed ms") ||
            !text.Contains("rose on 1 route, held steady on 0 and fell on 0. Largest gain 1, net change across remaining routes 0."))
            throw new InvalidDataException("A profile comparison admitted an unmatched route, ungraded case or incorrect recovery.");
        var losing = small with { TargetSelectionKey = "losing" };
        var loss = next with { TargetSelectionKey = "losing" };
        for (var i = 1; i <= 4; i++)
        {
            Record(losing, i, "Correct", "another");
            Record(loss, i, i == 1 ? "WrongContent" : "Correct", "another");
        }
        using var offset = new StringWriter();
        comparison.Write(offset, [small, next, losing, loss], 4);
        if (!offset.ToString().Contains("rose on 1 route, held steady on 0 and fell on 1. Largest gain 1, net change across remaining routes -1."))
            throw new InvalidDataException("A gain on one route masked a regression on another.");
        using var unpaired = new StringWriter();
        comparison.Write(unpaired, [small, next with { OllamaNumGpu = 0 }], 4);
        comparison.Write(unpaired, [next, small], 4);
        if (unpaired.ToString().Length != 0)
            throw new InvalidDataException("Incompatible profile sequences were treated as increasing token budgets.");
        Console.WriteLine("Passed matched budget recovery, regression, runtime setting, missing profile and ungraded case controls.");
    }
}
