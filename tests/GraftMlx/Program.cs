extern alias PortableExchange;

using SyntheticMlxExchange = PortableExchange::SyntheticMlxExchange;
using System.Collections.Frozen;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

// Only the synthetic local checkpoint and fresh split created by New-Checkpoint.ps1 are used.
if (args.Length != 3 && args is not [_, _, _, "--exchange"])
    throw new ArgumentException("Supply the new fixture directory, managed Python executable, compiled application directory and optional --exchange.");
var scratch = Path.GetFullPath(args[0]);
var python = Path.GetFullPath(args[1]);
var application = Path.GetFullPath(args[2]);
var job = Path.Combine(scratch, "training", "fixture");
var checkpoint = Path.Combine(scratch, "base");
var attempts = Path.Combine(job, "attempts");
var recipe = File.ReadAllText(Path.Combine(scratch, "recipe.json"));
Check(!Directory.Exists(attempts) && new FileInfo(Path.Combine(checkpoint, "model.safetensors")).Length < 65536,
    "fresh tiny fixture");
var policy = Stub<ILocalGptRuntimePolicyDataService>((method, arguments) => (method.Name, arguments![0]) switch
{
    ("GetString", "ModelTrainingRootFolderName") => "training",
    ("GetString", "ModelTrainingTrainerScriptRelativePath") => "Runtime/Python/localgpt_lora_trainer.py",
    ("GetString", "ModelTrainingDefaultsJson") => recipe,
    ("GetString", "ModelTrainingTrainFileName") => "train.jsonl",
    ("GetString", "ModelTrainingEvalFileName") => "eval.jsonl",
    ("GetString", "ModelTrainingConfigFileName") => "config.json",
    ("GetString", "ModelTrainingOutputFolderName") => "output",
    ("GetString", "ModelTrainingPythonExecutableOverride") => python,
    ("GetJson", "ModelTrainingWorkerOptionsJson") => new Dictionary<string, bool>(),
    ("GetInt", "ModelTrainingTrainTimeoutSeconds") => 120,
    ("GetCollection", "ModelTrainingScrubbedEnvironmentMarkers") => new[] { "TOKEN", "PASSWORD", "PYTHONPATH", "SECRET", "API_KEY" }.ToFrozenSet(),
    _ => throw new InvalidOperationException($"Unexpected policy call {method.Name}.")
});
var paths = Stub<ILocalGptApplicationPathService>((_, _) => new LocalGptApplicationPathLayout { UserDataRoot = scratch });
var platform = new UnixPlatformRuntimeService();
var history = new TrainingAttemptMonitor(paths, policy, platform, NullLogger<TrainingAttemptMonitor>.Instance);
var options = Stub<IOptionsMonitor<ConfigurationRoot>>((_, _) => new ConfigurationRoot
{
    PythonCore = new PythonCoreOptions { ModelRoot = checkpoint, PythonExecutable = python, DefaultDevice = "mlx", QueueCapacity = 1 }
});
using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
using var scheduler = new PythonTaskOrchestrationService(null!, options, services.GetRequiredService<IServiceScopeFactory>(),
    NullLogger<PythonTaskOrchestrationService>.Instance, history);
var env = Stub<IWebHostEnvironment>((_, _) => application);
var model = new LocalAiModelInstallation
{
    ModelId = SyntheticMlxExchange.ModelId, InstallationId = SyntheticMlxExchange.InstallationId,
    Revision = SyntheticMlxExchange.Revision, LocalPath = checkpoint
};
var runtime = Stub<ILocalAiRuntimeService>((m, _) => m.Name == "GetInstalledModels"
    ? new[] { model } : throw new NotSupportedException(m.Name));
var training = new ModelTrainingService(policy, paths, runtime, scheduler, platform, env, null!, null!, null!, null!, null!,
    null!, null!, null!, NullLogger<ModelTrainingService>.Instance, exchange: new LearningExchange(paths));
ModelTrainingExchangeReview? review = null;
if (args.Length == 4)
{
    var portable = new SyntheticMlxExchange(scratch);
    var package = await portable.ImportAsync();
    review = await training.ReviewExchangeAsync(model.InstallationId, package);
    Check(review is { TrainSamples: 4, EvalSamples: 2, TrainFamilies: 4, EvalFamilies: 2, SharedAnswers: 1 }, "private split");
    await Refuse(() => training.PrepareExchangeAsync(review, false), "prepared without consent");
    job = await training.PrepareExchangeAsync(review, true);
    attempts = Path.Combine(job, "attempts");
    await portable.SetArchivedAsync(package, archived: true);
    await Refuse(() => training.PrepareExchangeAsync(review, true), "reused an archived package");
    await portable.SetArchivedAsync(package, archived: false);
    Check(job == await training.PrepareExchangeAsync(review, true) && !Directory.Exists(attempts), "restored job");
    Console.WriteLine("PASS private split, consent, archive refusal, restore and job reuse.");
}
var handler = new ModelTrainingRunFunction(training, null!, NullLogger<ModelTrainingRunFunction>.Instance);
Check(handler.Descriptor.RequiresHumanConfirmation && handler.Descriptor.SupportsDeferredApprovalRequest
    && handler.Descriptor.ApprovalRequiredBeforeCompletion && !handler.Descriptor.SupportsAutomaticInvocation, "approval descriptor");
var refusal = await handler.InvokeAsync(new()
{
    Parameters = review is null
        ? JsonSerializer.SerializeToElement(new { jobFolder = job, baseModelFolder = checkpoint })
        : JsonSerializer.SerializeToElement(new { jobFolder = job, checkpointInstallationId = model.InstallationId })
});
Check(!refusal.Succeeded && refusal.Error?.Contains("Approval is required", StringComparison.Ordinal) == true
    && !Directory.Exists(attempts), "unconfirmed call cannot create a training attempt");

// Exercise service admission, subprocess launch and provenance in a private test scheduler.
var result = JsonNode.Parse(review is null
    ? await training.TrainAsync(job, checkpoint)
    : await training.TrainAsync(job, new ModelTrainingBaseSelection(null, model.InstallationId, null, null)))!.AsObject();
var attempt = Directory.EnumerateDirectories(attempts).Single();
JsonNode Read(string name) => JsonNode.Parse(File.ReadAllText(Path.Combine(attempt, name)))!;
var proof = Read("provenance.json");
if (review is not null)
{
    Check(proof["Dataset"]!["Kind"]!.GetValue<string>() == "learning-exchange"
        && proof["Dataset"]!["Exchange"]!.Deserialize<ModelTrainingExchangeReview>() == review
        && proof["BaseSource"]!["InstallationId"]!.GetValue<string>() == model.InstallationId, "exchange provenance");
    Check(!Directory.EnumerateFileSystemEntries(Path.Combine(scratch, "LearningExchange", "outgoing")).Any(), "unexpected export");
    await new SyntheticMlxExchange(scratch).RoundTripAsync(attempt);
    Console.WriteLine("PASS portable MLX export and separate local recipient import.");
}
var config = Read("config.json");
var verification = result["adapter_verification"]!;
Check(Read("attempt.json")["status"]!.GetValue<string>() == "completed"
    && result["status"]!.GetValue<string>() == "adapter_ready" && result["requires_independent_benchmark"]!.GetValue<bool>()
    && JsonNode.DeepEquals(proof["AdapterVerification"], verification)
    && JsonNode.DeepEquals(proof["ObservedSchedule"], result["schedule_observed"])
    && proof["ConfigurationSha256"]!.GetValue<string>() == Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(attempt, "config.json"))))
    && verification["examples"]!.GetValue<int>() == 2 && verification["scored_tokens"]!.GetValue<int>() == 6, "saved evaluation and provenance");

// Replay the actual receipt with one field changed at a time, without a second training run.
var verify = typeof(ModelTrainingService).GetMethod("VerifyMlxEvaluationAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
var parameters = verify.GetParameters();
var dataset = proof["Dataset"].Deserialize(parameters[3].ParameterType);
var files = proof["AdapterFiles"].Deserialize(parameters[4].ParameterType);
async Task Verify(JsonNode receipt) =>
    await (Task)verify.Invoke(training, [config, result, receipt, dataset, files, CancellationToken.None])!;
await Verify(verification);
foreach (var field in new[] { "adapter_sha256", "adapter_config_sha256", "evaluation_sha256", "tokenization_sha256", "method",
    "evaluator", "examples", "scored_tokens", "baseline_eval_loss", "eval_loss" })
{
    var changed = verification.DeepClone();
    changed[field] = field switch
    {
        "examples" => 1,
        "scored_tokens" => 0L,
        "eval_loss" or "baseline_eval_loss" => 9.0,
        _ => "changed"
    };
    try { await Verify(changed); }
    catch (InvalidOperationException error) when (error.Message.StartsWith("MLX validation does not match", StringComparison.Ordinal)) { continue; }
    throw new InvalidOperationException("Accepted changed field " + field);
}
Console.WriteLine("PASS managed MLX training, approval refusal, provenance and 10 modified receipt controls.");

static async Task Refuse(Func<Task> action, string label)
{
    try { await action(); }
    catch (InvalidOperationException) { return; }
    throw new InvalidOperationException(label);
}

static void Check(bool success, string label)
{
    if (!success) throw new InvalidOperationException(label);
}
static T Stub<T>(Func<MethodInfo, object?[]?, object?> invoke) where T : class
{
    var stub = DispatchProxy.Create<T, QualificationProxy>();
    ((QualificationProxy)(object)stub).Handler = invoke;
    return stub;
}

public class QualificationProxy : DispatchProxy
{
    public Func<MethodInfo, object?[]?, object?> Handler { get; set; } = null!;
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
}
