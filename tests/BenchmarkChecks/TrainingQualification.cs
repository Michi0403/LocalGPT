using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Collections.Frozen;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

internal sealed class TrainingQualification
{
    public async Task RunAsync(string packagedRoot, string managedPython, string localCheckpoint, string fixtureParent, bool queueInterruption)
    {
        var fixture = Path.Combine(Path.GetFullPath(fixtureParent), "training-" + Guid.NewGuid().ToString("N"));
        var job = Directory.CreateDirectory(Path.Combine(fixture, "ModelTraining", "qa")).FullName;
        var trainFile = Path.Combine(job, "train.jsonl");
        var evalFile = Path.Combine(job, "eval.jsonl");
        await File.WriteAllTextAsync(trainFile, "{\"prompt\":\"Add one and two.\",\"completion\":\"Three.\"}\n");
        await File.WriteAllTextAsync(evalFile, "{\"prompt\":\"Add two and two.\",\"completion\":\"Four.\"}\n");
        var originalTrain = await File.ReadAllBytesAsync(trainFile);
        var originalEval = await File.ReadAllBytesAsync(evalFile);
        var seedService = new LocalGptRuntimePolicySeedDataService(NullLogger<LocalGptRuntimePolicySeedDataService>.Instance);
        var seeds = (IReadOnlyList<LocalGptRuntimeSystemVariableSeed>)typeof(LocalGptRuntimePolicySeedDataService)
            .GetMethod("CreateModelTrainingValues", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(seedService, null)!;
        var settings = seeds.ToDictionary(seed => seed.Name, seed => seed.Value);
        var defaults = JsonNode.Parse(settings["ModelTrainingDefaultsJson"])!.AsObject();
        defaults["backend"] = "cuda";
        defaults["max_steps"] = 1;
        defaults["gradient_accumulation_steps"] = 1;
        var policy = FaultProxy.For<ILocalGptRuntimePolicyDataService>((method, args) => method.Name switch
        {
            "GetString" when (string)args[0]! == "ModelTrainingDefaultsJson" => defaults.ToJsonString(),
            "GetString" => settings[(string)args[0]!],
            "GetInt" => int.Parse(settings[(string)args[0]!]),
            "GetJson" => JsonSerializer.Deserialize(settings[(string)args[0]!], method.ReturnType),
            "GetCollection" => new[] { "API_KEY", "TOKEN", "PASSWORD", "SECRET", "CREDENTIAL" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            _ => throw new InvalidOperationException(method.Name)
        });
        var layout = new LocalGptApplicationPathLayout { UserDataRoot = fixture };
        var paths = FaultProxy.For<ILocalGptApplicationPathService>((method, _) =>
            method.Name == "GetLayout" ? layout : throw new InvalidOperationException(method.Name));
        var runtime = FaultProxy.For<ILocalAiRuntimeService>((method, _) => method.Name switch
        {
            "GetManagedPythonExecutable" => managedPython,
            "GetStatusAsync" => Task.FromResult(new LocalAiRuntimeStatus { PythonExecutableExists = File.Exists(managedPython),
                VirtualEnvironmentExists = File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(managedPython))!, "pyvenv.cfg")) }),
            _ => throw new InvalidOperationException($"Offline fixture attempted unexpected runtime operation {method.Name}.")
        });
        var host = FaultProxy.For<IWebHostEnvironment>((method, _) => method.Name == "get_ContentRootPath" ? packagedRoot :
            throw new InvalidOperationException(method.Name));
        var monitor = FaultProxy.For<IOptionsMonitor<ConfigurationRoot>>((_, _) => new ConfigurationRoot());
        using var services = new ServiceCollection().BuildServiceProvider();
        IPlatformRuntimeService platform = OperatingSystem.IsWindows() ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
        TrainingAttemptMonitor History(ILocalGptApplicationPathService roots) => new(roots, policy, platform,
            NullLogger<TrainingAttemptMonitor>.Instance);
        PythonTaskOrchestrationService Jobs(TrainingAttemptMonitor? history = null) => new(null!, monitor, services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<PythonTaskOrchestrationService>.Instance, history ?? History(paths));
        ModelTrainingService Training(IPythonJobOrchestrationService jobs) => new(policy, paths, runtime, jobs,
            platform, host, null!, null!, null!, null!, null!, null!, null!,
            new GraftImageLoraDeploymentStore(paths, policy, platform), NullLogger<ModelTrainingService>.Instance);
        using var jobs = Jobs();
        var training = Training(jobs);
        FileInfo[] Attempts() => Directory.Exists(Path.Combine(job, "attempts"))
            ? new DirectoryInfo(Path.Combine(job, "attempts")).EnumerateFiles("attempt.json", SearchOption.AllDirectories).ToArray() : [];
        async Task<JsonObject> ReadAttempt(FileInfo file) => JsonNode.Parse(await File.ReadAllTextAsync(file.FullName))!.AsObject();
        async Task<bool> HasBytes(string path, byte[] expected) => (await File.ReadAllBytesAsync(path)).SequenceEqual(expected);
        void Require(bool good, string description)
        {
            if (!good) throw new InvalidDataException(description);
        }

        if (queueInterruption)
        {
            var occupied = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _ = jobs.RunPackagedTrainingAsync(async (_, token) =>
            {
                occupied.SetResult();
                await Task.Delay(Timeout.Infinite, token);
                return string.Empty;
            });
            await occupied.Task;
            var queuedRun = training.TrainAsync(job, new ModelTrainingBaseSelection(localCheckpoint, null, null, null));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            while (!queuedRun.IsCompleted && jobs.ListJobs().All(item => item.Status != "Queued" || !item.CanCancel)) await Task.Delay(20, timeout.Token);
            if (queuedRun.IsCompleted) { await queuedRun; throw new InvalidDataException("Interrupted training fixture completed unexpectedly."); }
            var file = Attempts().Single();
            var queued = await ReadAttempt(file);
            Require(queued["status"]?.GetValue<string>() == "queued" && jobs.ListJobs().Single(item => item.Status == "Queued").JobId ==
                queued["attemptId"]?.GetValue<Guid>(), "Job and disk did not both record the queued attempt.");
            await File.WriteAllTextAsync(Path.Combine(fixtureParent, "fixture-ready"), file.FullName);
            await queuedRun;
            return;
        }

        using (var cancellation = new CancellationTokenSource())
        {
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var preparing = training.PrepareAsync(true, new ImmediateProgress(_ => entered.TrySetResult()), cancellation.Token);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await Task.Delay(400);
            cancellation.Cancel();
            try { await preparing; throw new InvalidOperationException("Preparation did not cancel."); }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            Require(Attempts().Length == 0, "Preparation cancellation created a training attempt.");
        }
        var ready = JsonNode.Parse(await Training(jobs).PrepareAsync(true))!.AsObject();
        Require(ready["training_readiness"]?["ready"]?.GetValue<bool>() == true && ready["backend"]?.GetValue<string>() == "cuda-nvidia",
            "Managed Python did not report a ready CUDA backend on retry.");
        Console.WriteLine($"Ready after preparation cancellation: {ready["device_name"]}, {ready["memory_total_mib"]} MiB, fp16={ready["supports_fp16"]}, bf16={ready["supports_bf16"]}.");

        var emptyCheckpoint = Directory.CreateDirectory(Path.Combine(fixture, "empty-checkpoint"));
        try { await training.TrainAsync(job, new ModelTrainingBaseSelection(emptyCheckpoint.FullName, null, null, null)); throw new InvalidDataException("Empty checkpoint admitted."); }
        catch (InvalidOperationException failure) when (failure.Message.Contains("safetensors", StringComparison.OrdinalIgnoreCase)) { }
        Require(Attempts().Length == 0 && jobs.ListJobs().Count == 0, "Checkpoint selection failure launched a worker.");

        async Task RefuseRecipe(string label, string expectedMessage)
        {
            var existing = Attempts().Select(file => file.FullName).ToHashSet();
            try { await training.TrainAsync(job, new ModelTrainingBaseSelection(localCheckpoint, null, null, null)); throw new InvalidDataException($"{label} was admitted."); }
            catch (InvalidOperationException error) when (error.Message.Contains(expectedMessage, StringComparison.OrdinalIgnoreCase)) { }
            var file = Attempts().Single(file => !existing.Contains(file.FullName));
            var state = await ReadAttempt(file);
            Require(state["status"]?.GetValue<string>() == "failed" && state["trainerExitCode"]?.GetValue<int>() > 0 &&
                !File.Exists(Path.Combine(file.DirectoryName!, "provenance.json")), $"Unexpected {label} terminal receipt.");
            Console.WriteLine($"{label}: refused, attempt {state["attemptId"]}, exit {state["trainerExitCode"]}.");
        }
        defaults["precision"] = "int8";
        await RefuseRecipe("Unsupported dtype", "precision");
        defaults["precision"] = "auto";
        defaults["backend"] = "cpu";
        defaults["allow_cpu"] = true;
        defaults["quantization"] = "none";
        defaults["precision"] = "fp16";
        await RefuseRecipe("CPU plus unsupported fp16", "fp16 training is not supported on backend cpu");
        defaults["precision"] = "auto";
        defaults["quantization"] = "4bit";
        await RefuseRecipe("CPU plus 4-bit quantization", "4-bit QLoRA");
        defaults["backend"] = "cuda";
        defaults["allow_cpu"] = false;
        defaults["quantization"] = "none";
        defaults["batch_size"] = 65536;
        await RefuseRecipe("Insufficient CUDA memory", "estimated to need");
        defaults["batch_size"] = 1;

        var before = Attempts().Select(file => file.FullName).ToHashSet();
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var run = training.TrainAsync(job, new ModelTrainingBaseSelection(localCheckpoint, null, null, null), deadline.Token);
        PythonJobSnapshot? active = null;
        while (!run.IsCompleted)
        {
            active = jobs.ListJobs().FirstOrDefault(item => item.Status == "Running" &&
                item.TrainingProgress?.Phase is "Loading model" or "Evaluating base model" or "Training");
            if (active is not null) break;
            await Task.Delay(50, deadline.Token);
        }
        if (active is null) { await run; throw new InvalidDataException("No running training worker was observed."); }
        Require(jobs.CancelJob(active.JobId), "Maintained monitor rejected cancellation.");
        try { await run; throw new InvalidDataException("Training continued after monitor cancellation."); }
        catch (OperationCanceledException) { }
        var cancelledFile = Attempts().Single(file => !before.Contains(file.FullName));
        var cancelled = await ReadAttempt(cancelledFile);
        Require(cancelled["status"]?.GetValue<string>() == "cancelled" && jobs.ListJobs().Single(item => item.JobId == active.JobId).Status == "Cancelled" &&
            !File.Exists(Path.Combine(cancelledFile.DirectoryName!, "provenance.json")), "Disk and monitor disagreed about cancellation.");
        var terminalHistory = History(paths);
        terminalHistory.Reconcile(CancellationToken.None);
        using var reopened = Jobs(terminalHistory);
        var savedTrain = await File.ReadAllBytesAsync(trainFile);
        var savedEval = await File.ReadAllBytesAsync(evalFile);
        var savedJobs = reopened.ListJobs();
        Require(savedJobs.Count == 5 && savedJobs.Count(row => row.Status == "Failed") == 4 &&
            savedJobs.Single(row => row.JobId == active.JobId) is { Status: "Cancelled", CanCancel: false } &&
            active.JobId == cancelled["attemptId"]?.GetValue<Guid>() &&
            Attempts().Length == 5 && originalTrain.SequenceEqual(savedTrain) && originalEval.SequenceEqual(savedEval),
            "Restart changed the attempt count, receipt or source splits.");
        Console.WriteLine($"Cancelled in {active.TrainingProgress!.Phase}: {active.JobId}. The reopened monitor restored all five terminal attempts under {Path.GetFileName(fixture)}.");

        var crash = Directory.CreateDirectory(Path.Combine(fixture, "queue-interruption")).FullName;
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        foreach (var argument in new[] { Assembly.GetExecutingAssembly().Location, "--verify-benchmark", "--training-queue-interruption", packagedRoot, managedPython, localCheckpoint, crash })
            start.ArgumentList.Add(argument);
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Queue fixture failed to launch.");
        var marker = Path.Combine(crash, "fixture-ready");
        TrainingAttemptMonitor? interruptedHistory = null;
        FileInfo? stateFile = null;
        byte[]? whileQueued = null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            while (!File.Exists(marker) || new FileInfo(marker).Length == 0)
            {
                if (child.HasExited) throw new InvalidDataException("Queue fixture exited before reaching an actual queued attempt.");
                await Task.Delay(25, timeout.Token);
            }
            stateFile = new FileInfo(await File.ReadAllTextAsync(marker));
            var childFixture = stateFile.Directory!.Parent!.Parent!.Parent!.Parent!.FullName;
            var childPaths = FaultProxy.For<ILocalGptApplicationPathService>((method, _) => method.Name == "GetLayout" ?
                new LocalGptApplicationPathLayout { UserDataRoot = childFixture } : throw new InvalidOperationException(method.Name));
            interruptedHistory = History(childPaths);
            whileQueued = await File.ReadAllBytesAsync(stateFile.FullName);
            interruptedHistory.Reconcile(CancellationToken.None);
            using var observer = Jobs(interruptedHistory);
            var live = observer.ListJobs().Single();
            Require(live is { Status: "Queued", CanCancel: false, CompletedAtUtc: null } && !observer.CancelJob(live.JobId) &&
                await HasBytes(stateFile.FullName, whileQueued), "Startup modified or claimed a live owner's queued job.");
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            await child.WaitForExitAsync();
        }
        var legacyId = Guid.NewGuid();
        var legacyFile = Path.Combine(Directory.CreateDirectory(Path.Combine(stateFile!.Directory!.Parent!.FullName, legacyId.ToString("N"))).FullName, "attempt.json");
        var legacy = JsonNode.Parse(whileQueued!)!.AsObject();
        legacy.Remove("ownerId");
        legacy["attemptId"] = legacyId;
        await File.WriteAllTextAsync(legacyFile, legacy.ToJsonString());
        var legacyBytes = await File.ReadAllBytesAsync(legacyFile);
        using var recoveredJobs = Jobs(interruptedHistory);
        Require(recoveredJobs.ListJobs().Count(item => item.Status == "Owner unavailable") == 1 &&
            await HasBytes(stateFile.FullName, whileQueued!), "Read-only listing rewrote the abandoned attempt.");
        interruptedHistory!.Reconcile(CancellationToken.None);
        var interrupted = await ReadAttempt(stateFile);
        var recovered = recoveredJobs.ListJobs();
        var item = recovered.Single(row => row.Status == "Interrupted");
        Require(item.JobId == interrupted["attemptId"]?.GetValue<Guid>() && item.CompletedAtUtc.HasValue && !item.Succeeded && !item.CanCancel &&
            !recoveredJobs.CancelJob(item.JobId) && interrupted["lastOwnedStatus"]?.GetValue<string>() == "queued" &&
            interrupted["status"]?.GetValue<string>() == "interrupted" && recovered.Single(row => row.JobId == legacyId) is { Status: "Owner unverified", CanCancel: false } &&
            !File.Exists(Path.Combine(stateFile.DirectoryName!, "provenance.json")), "Durable startup recovery or legacy classification failed.");
        var recoveredBytes = await File.ReadAllBytesAsync(stateFile.FullName);
        interruptedHistory.Reconcile(CancellationToken.None);
        Require(await HasBytes(legacyFile, legacyBytes) && await HasBytes(stateFile.FullName, recoveredBytes) &&
            recoveredJobs.ListJobs().Count == 2, "Repeated startup changed terminal or historical state.");
        Console.WriteLine($"Live owner preserved, dead queued owner recovered: {item.JobId}. Repeated startup preserved identical receipts; legacy {legacyId} remained unverified.");
    }

    private sealed class ImmediateProgress(Action<string> observe) : IProgress<string>
    {
        public void Report(string message) => observe(message);
    }
}
