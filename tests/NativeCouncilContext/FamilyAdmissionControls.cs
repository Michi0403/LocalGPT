using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal static class FamilyAdmissionControls
{
    internal static async Task RunAsync()
    {
        VerifyCalibration();
        var root = Directory.CreateTempSubdirectory("codex-testing-families-");
        try { await VerifyTrainingAsync(root.FullName); }
        finally { root.Delete(true); }
        Console.WriteLine("Passed per-case calibration overlap, normalized family partitions, exact DX-call leakage, revision-bound manifests, tamper detection and historical dataset controls.");
    }

    private static void VerifyCalibration()
    {
        var assessor = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        var service = new NativeNutsAssessmentService(null!, null!, assessor, null!, null!, null!);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var freeze = typeof(NutsBenchmarkAssessment).GetMethod("Freeze", flags)!;
        var validate = typeof(NativeNutsAssessmentService).GetMethod("ValidateCalibration", flags)!;
        NutsBenchmarkCase Case(string label, string prompt, string? family, string role = "author") => new()
        {
            Name = label, Prompt = prompt, Family = family, Role = role, TeamKey = "fixture",
            Expected = new() { ["result"] = JsonSerializer.SerializeToElement("ok") }
        };
        ProviderModelBenchmarkReport Freeze(params NutsBenchmarkCase[] cases)
        {
            var scenario = new NutsBenchmarkScenario { Name = "Codex testing", HeldOut = true, Cases = cases.ToList() };
            var report = new ProviderModelBenchmarkReport { Disposition = ProviderBenchmarkRunDisposition.Completed, CompletedAtUtc = DateTimeOffset.UtcNow };
            freeze.Invoke(assessor, [scenario, report]);
            return report;
        }
        var first = Case("one", "Find first example", "source file");
        var second = Case("two", "Classify second example", "schema");
        var prior = Freeze(first, second);
        void Check(ProviderModelBenchmarkReport current, bool allowed)
        {
            try { validate.Invoke(service, [prior.RunId, prior, current]); }
            catch (TargetInvocationException ex) when (ex.InnerException is ArgumentException && !allowed) { return; }
            if (!allowed) throw new InvalidOperationException("Reviewer calibration accepted an overlapping or unattributed exercise.");
        }
        Check(Freeze(second, first), false);
        Check(Freeze(Case("renamed", "ＦＩＮＤ  first\texample", "other", "reviewer")), false);
        Check(Freeze(Case("paraphrase", "Different wording", "ＳＯＵＲＣＥ  FiLe")), false);
        Check(Freeze(Case("other scope", "Different wording", "source file", "reviewer")), true);
        Check(Freeze(Case("new", "Independent exercise", "separate")), true);
        Check(Freeze(Case("unknown", "Different wording", null)), false);
        prior.NutsCalibrationCases = null;
        Check(Freeze(Case("new", "Independent exercise", "separate")), false);
    }

    private static async Task VerifyTrainingAsync(string root)
    {
        string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        var paths = FixtureProxy.Create<ILocalGptApplicationPathService>((name, _) => name == "GetLayout"
            ? new LocalGptApplicationPathLayout { UserDataRoot = root } : throw new UnexpectedMethodException(name));
        var policy = FixtureProxy.Create<ILocalGptRuntimePolicyDataService>((name, args) => (name, args![0]) switch
        {
            ("GetInt", "ModelTrainingModelKeyMaximumLength") => 64,
            ("GetString", "ModelTrainingRootFolderName") => "jobs",
            ("GetString", "ModelTrainingTrainFileName") => "train.jsonl",
            ("GetString", "ModelTrainingEvalFileName") => "eval.jsonl",
            _ => throw new UnexpectedMethodException(name)
        });
        var descriptor = new DxaichatFunctionInfo("fixture", "", "", "", "", "", SupportsDirectInvocation: true);
        var registry = FixtureProxy.Create<IDxAiFunctionRegistry>((name, _) => name switch
        {
            "GetFunctions" => new[] { descriptor },
            "InvokeAsync" => Task.FromResult(new DxAiFunctionInvocationResult { Succeeded = true, SchemaHash = Hash("fixture-schema") }),
            _ => throw new UnexpectedMethodException(name)
        });
        var entries = Enumerable.Range(1, 3).Select(i => new CouncilKnowledgeEntry { Content = $"fixture answer {i}" }).ToArray();
        var knowledge = FixtureProxy.Create<ICouncilKnowledgeService>((name, args) => name switch
        {
            "GetEntryAsync" => Task.FromResult(entries.Single(e => e.Id == (Guid)args![0]!)),
            "InspectTrainingRevision" => (Hash(((CouncilKnowledgeEntry)args![0]!).Content), (string?)null),
            _ => throw new UnexpectedMethodException(name)
        });
        var service = new ModelTrainingService(policy, paths, null!, null!, null!, null!, null!, null!, null!, null!, knowledge,
            null!, registry, null!, NullLogger<ModelTrainingService>.Instance);
        var dx = Enumerable.Range(1, 3).Select(i => new ModelTrainingDxCase($"case {i}", $"fixture prompt {i}", descriptor.Name,
            JsonSerializer.SerializeToElement(new { index = i, mode = 1 }), i == 3, null, $"reviewed family {i}")).ToArray();
        Task RejectDx(ModelTrainingDxCase replacement) => RejectAsync(() => service.BuildDxDatasetAsync("fixture", [dx[0], dx[1], replacement]));
        await RejectDx(dx[2] with { Family = null });
        await RejectDx(dx[2] with { Family = "ＲＥＶＩＥＷＥＤ  family 1" });
        await RejectDx(dx[2] with { Prompt = "ＦＩＸＴＵＲＥ  prompt 1" });
        await RejectDx(dx[2] with { Arguments = JsonSerializer.SerializeToElement(new { mode = 1, index = 1 }) });
        var samples = entries.Select((entry, i) => new ModelTrainingKnowledgeSample(entry.Id, Hash(entry.Content),
            $"source question {i}", i == 2, $"knowledge family {i}")).ToArray();
        await RejectAsync(() => service.BuildKnowledgeDatasetAsync("fixture", [samples[0], samples[1], samples[2] with { Family = samples[0].Family }]));
        if (Directory.Exists(Path.Combine(root, "jobs"))) throw new InvalidOperationException("Rejected preparation left a dataset.");
        var dxJob = await service.BuildDxDatasetAsync("fixture", dx);
        var knowledgeJob = await service.BuildKnowledgeDatasetAsync("fixture", samples);
        async Task<JsonElement> Inspect(string folder)
        {
            var method = typeof(ModelTrainingService).GetMethod("InspectDatasetAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
            var task = (Task)method.Invoke(service, [folder, Path.Combine(folder, "train.jsonl"), Path.Combine(folder, "eval.jsonl"), CancellationToken.None])!;
            await task;
            return JsonSerializer.SerializeToElement(task.GetType().GetProperty("Result")!.GetValue(task));
        }
        foreach (var folder in new[] { dxJob.JobFolder, knowledgeJob.JobFolder })
        {
            var familyFile = Path.Combine(folder, "families.json");
            var manifest = File.ReadAllText(familyFile);
            var receipt = await Inspect(folder);
            if (receipt.GetProperty("FamilyQualification").GetString() != "OperatorReviewed" || receipt.GetProperty("FamiliesSha256").GetString() != Hash(manifest))
                throw new InvalidOperationException("The dataset receipt lost its reviewed partitions.");
            var rows = JsonSerializer.Deserialize<JsonElement>(manifest).GetProperty("Rows");
            var lines = File.ReadAllLines(Path.Combine(folder, "train.jsonl")).Concat(File.ReadAllLines(Path.Combine(folder, "eval.jsonl"))).ToArray();
            for (var i = 0; i < 3; i++)
            {
                var row = rows[i];
                var source = folder == dxJob.JobFolder ? descriptor.Name : entries[i].Id.ToString("D");
                var revision = folder == dxJob.JobFolder ? Hash("fixture-schema") : samples[i].ContentSha256;
                if (row.GetProperty("Source").GetString() != source || row.GetProperty("SourceRevision").GetString() != revision
                    || row.GetProperty("RowSha256").GetString() != Hash(lines[i]) || row.GetProperty("Evaluation").GetBoolean() != (i == 2))
                    throw new InvalidOperationException("Family row lost its exact source, revision, split or generated line.");
            }
            File.AppendAllText(familyFile, " ");
            await RejectAsync(() => Inspect(folder));
        }
        var legacy = Directory.CreateDirectory(Path.Combine(root, "historical")).FullName;
        File.WriteAllText(Path.Combine(legacy, "train.jsonl"), "historical input");
        File.WriteAllText(Path.Combine(legacy, "eval.jsonl"), "historical evaluation");
        var old = await Inspect(legacy);
        if (old.GetProperty("Kind").GetString() != "legacy-unverified" || old.GetProperty("FamilyQualification").GetString() != "Unverified")
            throw new InvalidOperationException("Historical data was attributed to reviewed families.");
    }

    private static async Task RejectAsync(Func<Task> action)
    {
        try { await action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Governed preparation accepted a known overlap or changed artifact.");
    }
}
