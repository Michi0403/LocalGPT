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
        var root = Directory.CreateTempSubdirectory("nuts-replay-");
        try { VerifyIn(root.FullName); }
        finally { root.Delete(recursive: true); }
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
        if (!replay.Contains("1/1 final", StringComparison.Ordinal) || !replay.Contains("Correct 1", StringComparison.Ordinal) ||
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
        CheckReport(() => saved.PlannedProfile = profile with { OutputTokens = 256 }, () => saved.PlannedProfile = profile, "disagrees with a task");
        File.Delete(Path.Combine(directory, "task-one.json"));
        Reject("missing or unfinished");
        result.Tasks.Clear();
        Write("report.json", archive);
        Reject("missing or unfinished");
        File.AppendAllText(Path.Combine(directory, "plan.json"), " ");
        Reject("pinned SHA-256");
        Console.WriteLine("Passed pinned direct replay, in-flight accounting, terminal identity and missing evidence controls.");
    }
}
