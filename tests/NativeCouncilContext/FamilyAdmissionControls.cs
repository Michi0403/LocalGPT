using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
        Console.WriteLine("Passed per-case calibration overlap, normalized family partitions, exact DX-call leakage, revision-bound manifests, row replay with recomputed hashes and historical dataset controls.");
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
        var preparing = true;
        var registry = FixtureProxy.Create<IDxAiFunctionRegistry>((name, args) => name switch
        {
            "GetFunctions" => new[] { descriptor },
            "InvokeAsync" when preparing && args![1] is DxAiFunctionInvocationRequest { PreviewOnly: true } =>
                Task.FromResult(new DxAiFunctionInvocationResult { Succeeded = true, SchemaHash = Hash(descriptor.ParameterSchemaJson) }),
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
        var interleavedDx = await service.BuildDxDatasetAsync("mixed", [dx[2], dx[0], dx[1]]);
        var interleavedKnowledge = await service.BuildKnowledgeDatasetAsync("mixed", [samples[1], samples[2], samples[0]]);
        preparing = false;
        await Inspect(interleavedDx.JobFolder);
        await Inspect(interleavedKnowledge.JobFolder);

        // A digest check alone accepts inconsistent content accompanied by a matching receipt.
        async Task RejectRehashed(string folder, params (string File, string Field, string Text)[] changes)
        {
            var receiptPath = Path.Combine(folder, "dataset.json");
            var previous = changes.Select(c => Path.Combine(folder, c.File)).Append(receiptPath)
                .ToDictionary(path => path, File.ReadAllBytes);
            var dataset = JsonNode.Parse(previous[receiptPath])!.AsObject();
            try
            {
                foreach (var (file, field, text) in changes)
                {
                    File.WriteAllText(Path.Combine(folder, file), text);
                    dataset[field] = Hash(text);
                }
                File.WriteAllText(receiptPath, dataset.ToJsonString());
                await RejectAsync(() => Inspect(folder));
            }
            finally
            {
                foreach (var (path, bytes) in previous) File.WriteAllBytes(path, bytes);
            }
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
                var revision = folder == dxJob.JobFolder ? Hash(descriptor.ParameterSchemaJson) : samples[i].ContentSha256;
                if (row.GetProperty("Source").GetString() != source || row.GetProperty("SourceRevision").GetString() != revision
                    || row.GetProperty("RowSha256").GetString() != Hash(lines[i]) || row.GetProperty("Evaluation").GetBoolean() != (i == 2))
                    throw new InvalidOperationException("Family row lost its exact source, revision, split or generated line.");
            }
            var changed = JsonNode.Parse(manifest)!;
            var changedRows = changed["Rows"]!.AsArray();
            (string, string, string) Families() => ("families.json", "FamiliesSha256", changed.ToJsonString());
            changedRows[2]!["Family"] = changedRows[0]!["Family"]!.GetValue<string>();
            await RejectRehashed(folder, Families());
            changedRows[2]!["Family"] = rows[2].GetProperty("Family").GetString();
            changedRows[2]!["SourceRevision"] = Hash("different revision");
            await RejectRehashed(folder, Families());
            changedRows[2]!["SourceRevision"] = rows[2].GetProperty("SourceRevision").GetString();
            await RejectRehashed(folder, ("train.jsonl", "TrainSha256", string.Join("\n", lines)));
            var target = JsonNode.Parse(lines[2])!;
            var firstPrompt = JsonNode.Parse(lines[0])!["prompt"]!.GetValue<string>();
            target["prompt"] = "   " + firstPrompt.ToUpperInvariant();
            changedRows[2]!["PromptSha256"] = rows[0].GetProperty("PromptSha256").GetString();
            changedRows[2]!["RowSha256"] = Hash(target.ToJsonString());
            await RejectRehashed(folder, Families(), ("eval.jsonl", "EvaluationSha256", target.ToJsonString()));
            target = JsonNode.Parse(lines[2])!;
            changedRows[2]!["PromptSha256"] = rows[2].GetProperty("PromptSha256").GetString();
            if (folder == dxJob.JobFolder)
            {
                var original = descriptor;
                descriptor = descriptor with { ParameterSchemaJson = """{"type":"object"}""" };
                await RejectAsync(() => Inspect(folder));
                descriptor = original;
                var key = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "dx-evaluation.json")))!;
                (string, string, string) Key() => ("dx-evaluation.json", "DxEvaluationSha256", key.ToJsonString());
                key[0]!["ExpectedResult"] = new JsonObject { ["attempt"] = 1 };
                await RejectRehashed(folder, Key());
                key[0]!["ExpectedResult"] = null;
                key[0]!["Arguments"]!["index"] = 1;
                await RejectRehashed(folder, Key());
                target["completion"] = JsonNode.Parse(lines[0])!["completion"]!.GetValue<string>();
                changedRows[2]!["RowSha256"] = Hash(target.ToJsonString());
                await RejectRehashed(folder, Families(), Key(), ("eval.jsonl", "EvaluationSha256", target.ToJsonString()));
            }
            else
            {
                target["completion"] = "unreviewed answer";
                changedRows[2]!["RowSha256"] = Hash(target.ToJsonString());
                await RejectRehashed(folder, Families(), ("eval.jsonl", "EvaluationSha256", target.ToJsonString()));
                var revisions = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "knowledge-revisions.json")))!;
                revisions[2]!["Evaluation"] = false;
                await RejectRehashed(folder, ("knowledge-revisions.json", "KnowledgeRevisionsSha256", revisions.ToJsonString()));
            }
            await Inspect(folder);
            File.AppendAllText(familyFile, " ");
            await RejectAsync(() => Inspect(folder));
        }
        var legacy = Directory.CreateDirectory(Path.Combine(root, "historical")).FullName;
        File.WriteAllText(Path.Combine(legacy, "train.jsonl"), "historical input");
        File.WriteAllText(Path.Combine(legacy, "eval.jsonl"), "historical evaluation");
        var old = await Inspect(legacy);
        if (old.GetProperty("Kind").GetString() != "legacy-unverified" || old.GetProperty("FamilyQualification").GetString() != "Unverified")
            throw new InvalidOperationException("Historical data was attributed to reviewed families.");
        var identity = JsonNode.Parse(old.GetRawText())!;
        identity["Kind"] = "identity";
        File.WriteAllText(Path.Combine(legacy, "dataset.json"), identity.ToJsonString());
        if ((await Inspect(legacy)).GetProperty("FamilyQualification").GetString() != "Unverified")
            throw new InvalidOperationException("An identity dataset inherited reviewed family status.");
    }

    private static async Task RejectAsync(Func<Task> action)
    {
        try { await action(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidOperationException("Governed preparation accepted a known overlap or changed artifact.");
    }
}
