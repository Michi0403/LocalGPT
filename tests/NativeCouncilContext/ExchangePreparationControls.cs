using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Components.Shared;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal static class ExchangePreparationControls
{
    internal static async Task RunAsync()
    {
        var temp = Directory.CreateTempSubdirectory("private-split-");
        try { await ExerciseAsync(temp.FullName); }
        finally { temp.Delete(true); }
        Console.WriteLine("Passed private split, consent reset, legacy review, checkpoint pin, restart, refusal and queued source and template changes.");
    }

    private static async Task ExerciseAsync(string root)
    {
        var policy = FixtureProxy.Create<ILocalGptRuntimePolicyDataService>((name, args) => (name, args![0]) switch
        {
            ("GetString", "ModelTrainingRootFolderName") => "jobs",
            ("GetString", "ModelTrainingTrainFileName") => "train.jsonl",
            ("GetString", "ModelTrainingEvalFileName") => "eval.jsonl",
            ("GetString", "ModelTrainingDefaultsJson") => "{}",
            ("GetString", "ModelTrainingConfigFileName") => "config.json",
            ("GetString", "ModelTrainingOutputFolderName") => "output",
            ("GetJson", "ModelTrainingWorkerOptionsJson") => new Dictionary<string, bool>(),
            _ => throw new UnexpectedMethodException(name)
        });
        var paths = FixtureProxy.Create<ILocalGptApplicationPathService>((name, _) => name == "GetLayout"
            ? new LocalGptApplicationPathLayout { UserDataRoot = root } : throw new UnexpectedMethodException(name));
        var checkpoint = Directory.CreateDirectory(Path.Combine(root, "checkpoint")).FullName;
        var model = new LocalAiModelInstallation { ModelId = "test/text", Revision = new string('a', 40), LocalPath = checkpoint };
        var runtime = FixtureProxy.Create<ILocalAiRuntimeService>((name, _) => name == "GetInstalledModels"
            ? new[] { model } : throw new UnexpectedMethodException(name));
        var weights = Path.Combine(checkpoint, "model.safetensors");
        File.WriteAllBytes(weights, [7, 8, 9]);
        File.WriteAllText(Path.Combine(checkpoint, "config.json"), """{"model_type":"fixture"}""");
        var template = Path.Combine(checkpoint, "chat_template.jinja");
        File.WriteAllText(template, "original template");
        var queued = 0;
        var local = "";
        var scheduler = FixtureProxy.Create<IPythonJobOrchestrationService>((name, args) =>
        {
            if (name != "RunPackagedTrainingAsync") throw new UnexpectedMethodException(name);
            queued++;
            if (queued == 1) File.AppendAllText(local, " ");
            else File.WriteAllText(template, "modified template");
            var work = (Func<Action<PythonTrainingProgress>, CancellationToken, Task<string>>)args![0]!;
            return work(_ => throw new Exception("Trainer started on changed data."), CancellationToken.None);
        });
        ModelTrainingService Service(LearningExchange library) => new(policy, paths, runtime, scheduler,
            OperatingSystem.IsWindows() ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService(),
            null!, null!, null!, null!, null!, null!, null!, null!, null!, NullLogger<ModelTrainingService>.Instance, exchange: library);
        var library = new LearningExchange(paths);
        var training = Service(library);
        var area = Path.Combine(root, "LearningExchange");
        var incoming = Directory.CreateDirectory(Path.Combine(area, "incoming", "demo")).FullName;
        File.WriteAllLines(Path.Combine(incoming, "examples.jsonl"), [
            """{"prompt":"First task","completion":"first result"}""",
            """{"prompt":"Second task","completion":"second result"}"""]);
        using var panel = new LearningExchangePanel();
        var type = panel.GetType();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        void Inject(string name, object value) => type.GetProperty(name, flags)!.SetValue(panel, value);
        void Set(string name, object value) => type.GetField(name, flags)!.SetValue(panel, value);
        object? Read(string name) => type.GetField(name, flags)!.GetValue(panel);
        Task Invoke(string name, params object[] args) => (Task)type.GetMethod(name, flags)!.Invoke(panel, args)!;
        Task Preview(string action) => Invoke("PreviewAsync", Enum.Parse(type.GetMethod("PreviewAsync", flags)!.GetParameters()[0].ParameterType, action));
        Inject("Runtime", runtime);
        Inject("Exchange", library);
        Inject("Training", training);
        Inject("Logger", NullLogger<LearningExchangePanel>.Instance);
        await Invoke("RefreshAsync");
        Set("modelId", model.InstallationId);
        await Invoke("ChangeModelAsync");
        Set("folder", "demo");
        Set("format", "examples");
        Set("author", "Fixture");
        Set("license", "test-only");
        Set("origin", "synthetic");
        await Preview("Import");
        Set("consent", true);
        await Invoke("CommitAsync");
        var id = (string)Read("package")!;
        await Preview("Export");
        Set("consent", true);
        type.GetMethod("BeginPreparation", flags)!.Invoke(panel, null);
        Check(!(bool)Read("consent")! && !(bool)Read("preparationConsent")!, "Export consent crossed operations.");
        await Invoke("CreateTemplateAsync");
        local = Path.Combine(area, "reviews", id + ".json");
        var review = JsonNode.Parse(File.ReadAllText(local))!;
        review["trainingFamilies"] = new JsonArray("development", "other");
        review["evaluation"] = JsonSerializer.SerializeToNode(new[] { new { family = "fresh", prompt = "Independent task", completion = "held out" } });
        var reviewedText = review.ToJsonString();
        File.WriteAllText(local, reviewedText);
        await Invoke("CheckSplitAsync");
        var summary = (ModelTrainingExchangeReview)Read("split")!;
        Check(summary is { TrainSamples: 2, EvalSamples: 1 } && !(bool)Read("preparationConsent")!, "Split or preparation consent.");
        await Refuse(() => training.PrepareExchangeAsync(summary, false));
        await Refuse(() => training.PrepareExchangeAsync(summary with { TrainSamples = 8 }, true));
        File.AppendAllText(local, " ");
        await Refuse(() => training.PrepareExchangeAsync(summary, true));
        File.WriteAllText(local, reviewedText);
        File.WriteAllText(template, "modified template");
        await Refuse(() => training.PrepareExchangeAsync(summary, true));
        File.WriteAllText(template, "original template");
        Check(!Directory.Exists(Path.Combine(root, "jobs")), "Wrote an unconfirmed job.");
        Set("preparationConsent", true);
        await Invoke("PrepareDatasetAsync");
        var job = (string)Read("preparedFolder")!;
        var receipt = Path.Combine(job, "dataset.json");
        var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(receipt)));
        Check(Path.GetFileName(job) == "exchange-v1-" + digest && !(bool)Read("preparationConsent")! && Read("split") is null, "Wrong job or retained consent.");
        Check(!File.ReadAllText(Path.Combine(job, "train.jsonl")).Contains("Independent") &&
            File.ReadAllText(Path.Combine(job, "eval.jsonl")).Contains("Independent") &&
            !File.ReadAllText(receipt).Contains("Independent") && !Directory.EnumerateFileSystemEntries(Path.Combine(area, "outgoing")).Any(),
            "Private task leaked across partitions.");
        training = Service(new LearningExchange(paths));
        Check(await training.PrepareExchangeAsync(summary, true) == job, "Restart did not reuse the original job.");
        var request = new ModelTrainingBaseSelection(null, model.InstallationId, null, null);
        var handler = new ModelTrainingRunFunction(training, null!, NullLogger<ModelTrainingRunFunction>.Instance);
        var refusal = await handler.InvokeAsync(new()
        {
            Parameters = JsonSerializer.SerializeToElement(new { jobFolder = job, checkpointInstallationId = model.InstallationId })
        });
        Check(!refusal.Succeeded && !Directory.Exists(Path.Combine(job, "attempts")), "Unapproved training started.");
        await Refuse(() => training.TrainAsync(job, checkpoint));
        File.WriteAllText(template, "modified template");
        await Refuse(() => training.TrainAsync(job, request));
        File.WriteAllText(template, "original template");
        File.WriteAllBytes(weights, [9]);
        await Refuse(() => training.TrainAsync(job, request));
        File.WriteAllBytes(weights, [7, 8, 9]);
        var receiptBytes = File.ReadAllBytes(receipt);
        if (!OperatingSystem.IsWindows())
        {
            var attempts = Path.Combine(job, "attempts");
            var saved = attempts + ".saved";
            Directory.Move(attempts, saved);
            Directory.CreateSymbolicLink(attempts, saved);
            await Refuse(() => training.TrainAsync(job, request));
            Directory.Delete(attempts);
            Directory.Move(saved, attempts);
        }
        File.AppendAllText(receipt, " ");
        await Refuse(() => training.TrainAsync(job, request));
        File.WriteAllBytes(receipt, receiptBytes);
        var eval = Path.Combine(job, "eval.jsonl");
        var original = File.ReadAllBytes(eval);
        File.AppendAllText(eval, " ");
        await Refuse(() => training.PrepareExchangeAsync(summary, true));
        Check(File.ReadAllBytes(eval).Length == original.Length + 1, "Overwrote damaged evidence.");
        File.WriteAllBytes(eval, original);
        Check(queued == 0, "Ineligible job reached the worker.");
        await Refuse(() => training.TrainAsync(job, request));
        Check(queued == 1 && File.ReadAllText(local) == reviewedText + " ", "The queue guard was never exercised.");
        File.WriteAllText(local, reviewedText);
        await Refuse(() => training.TrainAsync(job, request));
        Check(queued == 2 && File.ReadAllText(template) == "modified template", "The queued template change was not exercised.");
        File.WriteAllText(template, "original template");
        Check(await training.PrepareExchangeAsync(summary, true) == job, "Interrupted job did not recover.");
        Set("modelId", "");
        await Invoke("ChangeModelAsync");
        Check(Read("preparedFolder") is null && Read("split") is null, "Changed model retained a private job.");

        // Recreate the old two-file checkpoint hash independently of the schema 2 implementation.
        var oldParts = new[] { "config.json", "model.safetensors" }.Select(name =>
        {
            var bytes = File.ReadAllBytes(Path.Combine(checkpoint, name));
            return new { name, bytes = bytes.Length, sha256 = Convert.ToHexString(SHA256.HashData(bytes)) };
        }).ToArray();
        var legacy = JsonNode.Parse(File.ReadAllText(Path.Combine(area, "library", id, "manifest.json")))!;
        legacy["schema"] = 1;
        legacy["checkpoint"] = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(oldParts)));
        File.WriteAllText(Path.Combine(incoming, "manifest.json"), legacy.ToJsonString());
        await Invoke("RefreshAsync");
        Set("modelId", model.InstallationId);
        await Invoke("ChangeModelAsync");
        Set("folder", "demo");
        Set("format", "manifest");
        await Preview("Import");
        Set("consent", true);
        await Invoke("CommitAsync");
        var oldId = (string)Read("package")!;
        Check(oldId != id && !(bool)Read("consent")!, "Legacy import lost identity or retained consent.");
        await Preview("PinText");
        var proposal = Read("review")!;
        var child = (string)proposal.GetType().GetProperty("ChildId")!.GetValue(proposal)!;
        Check(!(bool)Read("consent")! && child != oldId && !Directory.Exists(Path.Combine(area, "library", child)),
            "Legacy review wrote a package without a separate confirmation.");
        Set("consent", true);
        await Invoke("CommitAsync");
        Check((string)Read("package")! == child && !(bool)Read("consent")!
            && !File.Exists(Path.Combine(area, "reviews", child + ".json"))
            && File.ReadAllText(Path.Combine(area, "library", oldId, "manifest.json")) == legacy.ToJsonString(),
            "The reviewed copy lost the original package or inherited a private review.");
    }

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    private static async Task Refuse(Func<Task> action)
    {
        try { await action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception("Unexpected training admission.");
    }
}
