extern alias PortableExchange;

using SyntheticMlxExchange = PortableExchange::SyntheticMlxExchange;
using System.Collections.Frozen;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Components.Shared;
using LocalGPT.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

// Both modes use only generated, disposable fixtures.
var peft = args is [_, _, _, "--exchange", "--peft-pair", _];
if (!peft && args.Length != 3 && args is not [_, _, _, "--exchange"] and not [_, _, _, "--exchange", "--pair", _])
    throw new ArgumentException("Supply the new fixture directory, managed Python executable, compiled application directory and optional --exchange [--pair second-package-directory].");
var scratch = Path.GetFullPath(args[0]);
var python = Path.GetFullPath(args[1]);
var application = Path.GetFullPath(args[2]);
var job = Path.Combine(scratch, "training", "fixture");
var checkpoint = Path.Combine(scratch, "base");
var attempts = Path.Combine(job, "attempts");
var recipe = peft ? "{}" : File.ReadAllText(Path.Combine(scratch, "recipe.json"));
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
    PythonCore = new PythonCoreOptions { ModelRoot = checkpoint, PythonExecutable = python, DefaultDevice = peft ? "cpu" : "mlx", QueueCapacity = 1 }
});
using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
using var scheduler = new PythonTaskOrchestrationService(null!, options, services.GetRequiredService<IServiceScopeFactory>(),
    NullLogger<PythonTaskOrchestrationService>.Instance, history);
var env = Stub<IWebHostEnvironment>((_, _) => application);
if (peft)
{
    Check(Guid.TryParseExact(Path.GetFileName(scratch), "N", out _) &&
        new DirectoryInfo(scratch).Parent!.Name.StartsWith("peft-pair-", StringComparison.Ordinal) &&
        new DirectoryInfo(scratch).LinkTarget is null, "expected a generated PEFT pair");
    await CheckTrialAsync();
    return;
}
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
if (args.Length >= 4)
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
    await CheckTrialAsync();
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

async Task CheckTrialAsync()
{
    var recipient = Path.Combine(scratch, "recipient");
    var local = new LocalAiModelInstallation
    {
        ModelId = SyntheticMlxExchange.ModelId, Revision = SyntheticMlxExchange.Revision,
        InstallationId = "recipient-only", LocalPath = Path.Combine(recipient, "base")
    };
    var testPaths = Stub<ILocalGptApplicationPathService>((_, _) => new LocalGptApplicationPathLayout { UserDataRoot = recipient });
    TaskCompletionSource? admitted = null;
    string ManagedPython()
    {
        admitted?.TrySetResult();
        return python;
    }
    var registrations = Stub<ILocalAiRuntimeService>((m, _) => m.Name switch
    {
        "GetInstalledModels" => new[] { local },
        "GetManagedPythonExecutable" => ManagedPython(),
        _ => throw new NotSupportedException(m.Name)
    });
    MlxExchangeTrial Consumer(IPlatformRuntimeService? host = null) =>
        new(new LearningExchange(testPaths), registrations, scheduler, env, host ?? platform);
    var unsupported = Consumer(Stub<IPlatformRuntimeService>((m, _) => m.Name == "get_ToolchainPlatform"
        ? ToolchainPlatformKind.Linux : throw new NotSupportedException(m.Name)));
    Check(!unsupported.IsSupported, "unsupported host offered MLX");
    try
    {
        await unsupported.ReviewAsync(local.InstallationId, "unused", "1");
        throw new Exception("Unsupported host admitted MLX.");
    }
    catch (PlatformNotSupportedException) { }
    var format = peft ? "peft" : "mlx";
    var weightsFile = peft ? "adapter_model.safetensors" : "adapters.safetensors";
    var trial = peft ? unsupported : Consumer();
    Check(trial.Supports(format) && !trial.Supports("unknown"), "backend availability");
    Task<TextExchangeTrial.Review> ReviewSingle(string selected, string question) => peft
        ? trial.ReviewSelectionAsync(format, local.InstallationId, selected, null, question)
        : trial.ReviewAsync(local.InstallationId, selected, question);
    Task<TextExchangeTrial.Review> ReviewPair(string first, string second, string question) => peft
        ? trial.ReviewSelectionAsync(format, local.InstallationId, first, second, question)
        : trial.ReviewPairAsync(local.InstallationId, first, second, question);
    var folder = Directory.GetDirectories(Path.Combine(recipient, "LearningExchange", "library")).Single();
    var id = Path.GetFileName(folder);
    var exchange = new SyntheticMlxExchange(recipient);
    const string input = "123";
    var choice = await ReviewSingle(id, input);
    Check(choice.Format == format && choice.TokenCount == 6 && choice.Package == id && choice.TokenSignature.Length == 64, "prompt receipt");
    await Refuse(() => trial.CompareAsync(choice, input, false), "unconfirmed trial");
    await Refuse(() => trial.CompareAsync(choice, "124", true), "changed prompt");
    await Refuse(() => trial.CompareAsync(choice with { TokenSignature = new string('0', 64) }, input, true), "changed tokenizer proof");

    async Task RejectSource()
    {
        try { await trial.CompareAsync(choice, input, true); }
        catch (Exception ex) when (ex is IOException or InvalidDataException) { return; }
        throw new Exception("Stale adapter was used.");
    }

    foreach (var file in new[] { Path.Combine(local.LocalPath, "chat_template.jinja"),
        Path.Combine(folder, weightsFile), Path.Combine(folder, "adapter_config.json") })
    {
        var before = File.ReadAllBytes(file);
        try
        {
            File.WriteAllBytes(file, [.. before, (byte)' ']);
            await RejectSource();
        }
        finally { File.WriteAllBytes(file, before); }
    }

    // Hold the queue, request a comparison, then archive the selection before admission.
    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var reserved = scheduler.RunPackagedTrainingAsync(async (_, stop) =>
    {
        entered.SetResult();
        await release.Task.WaitAsync(TimeSpan.FromSeconds(15), stop);
        return "fixture";
    });
    await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
    var stale = RejectSource();
    try { await exchange.SetArchivedAsync(id, true); }
    finally { release.TrySetResult(); }
    await reserved;
    await stale;
    await exchange.SetArchivedAsync(id, false);

    admitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var active = trial.CompareAsync(choice, input, true);
    await admitted.Task.WaitAsync(TimeSpan.FromSeconds(10));
    var running = scheduler.ListJobs().Single(j => j.Operation == $"learning.{format}.compare" && j.CanCancel);
    var blocked = false;
    try { await exchange.SetArchivedAsync(id, true); }
    catch (IOException) { blocked = true; }
    Check(blocked && scheduler.CancelJob(running.JobId), "shared lock and running cancellation");
    try { await active; throw new Exception("Cancellation ignored."); }
    catch (OperationCanceledException) { }
    Check(scheduler.ListJobs().Single(j => j.JobId == running.JobId).Status == "Cancelled", "job cancellation status");
    await exchange.SetArchivedAsync(id, true);
    await RejectSource();
    await exchange.SetArchivedAsync(id, false);
    Console.WriteLine($"PASS {format} trial confirmation, prompt and token pin, changed sources, queue, active lease, cancellation, archive and restore.");

    // Exercise the compiled operator panel without connecting to an installed profile.
    using var panel = new LearningExchangePanel();
    var type = panel.GetType();
    const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    void Inject(string name, object value) => type.GetProperty(name, flags)!.SetValue(panel, value);
    void Set(string name, object? value) => type.GetField(name, flags)!.SetValue(panel, value);
    object? Read(string name) => type.GetField(name, flags)!.GetValue(panel);
    Task Invoke(string name, params object[] args) => (Task)type.GetMethod(name, flags)!.Invoke(panel, args)!;
    Inject("Exchange", new LearningExchange(testPaths));
    Inject("Trial", trial);
    Inject("Runtime", registrations);
    Inject("Logger", NullLogger<LearningExchangePanel>.Instance);
    await Invoke("RefreshAsync");
    Set("modelId", local.InstallationId);
    await Invoke("ChangeModelAsync");
    Set("package", id);
    var actionType = type.GetMethod("PreviewAsync", flags)!.GetParameters()[0].ParameterType;
    await Invoke("PreviewAsync", Enum.Parse(actionType, "Export"));
    Set("trialPrompt", input);
    var cancelling = Invoke("RunTrialAsync", false);
    type.GetMethod("CancelTrial", flags)!.Invoke(panel, null);
    await cancelling;
    Check(Read("trialReview") is null && Read("trialCancellation") is null && Read("comparison") is null,
        "cancelled panel left a pending review");
    await Invoke("RunTrialAsync", false);
    Check((MlxExchangeTrial.Review?)Read("trialReview") == choice && !(bool)Read("trialConsent")!, "panel prompt review");
    await Invoke("RunTrialAsync", true);
    Check(Read("comparison") is null && Read("trialReview") is null, "unconfirmed panel comparison");
    await Invoke("RunTrialAsync", false);
    Set("trialConsent", true);
    await Invoke("RunTrialAsync", true);
    var displayed = (MlxExchangeTrial.Comparison?)Read("comparison");
    Check(displayed is { FirstOnly: null, SecondOnly: null } && Read("trialReview") is null &&
        !(bool)Read("trialConsent")!, "single comparison shape and one-shot panel consent");
    await Invoke("ChangeModelAsync");
    Check(Read("comparison") is null && (string)Read("trialPrompt")! == "", "model change retained private text");
    Console.WriteLine("PASS compiled panel review, cancellation, confirmation, consent reset and clearing on model change.");

    // Fixed ascending digit sequences. Compare exact decoded text, without trimming or logging outputs.
    var probes = new[] { (input, "4"), ("345", "6"), ("567", "8") };
    var firstAnswers = new Dictionary<string, TextExchangeTrial.Comparison>();
    int original = 0, adapted = 0, changed = 0;
    foreach (var (question, target) in probes)
    {
        var review = question == input ? choice : await ReviewSingle(id, question);
        var pair = await trial.CompareAsync(review, question, true);
        firstAnswers.Add(question, pair);
        if (question == input)
            Check(pair == displayed, "fresh process replay");
        if (pair.Original == target) original++;
        if (pair.WithAdapter == target) adapted++;
        if (pair.Original != pair.WithAdapter) changed++;
    }
    Console.WriteLine($"PASS isolated CPU trial replay. Ascending digit probes, exact base {original}/3, adapter {adapted}/3, changed {changed}/3.");

    if (args.Length != 6) return;
    var other = await exchange.ImportSecondAsync(args[5], format);
    var otherFolder = Path.Combine(recipient, "LearningExchange", "library", other);
    async Task RejectPair(Func<Task> run, string label)
    {
        try { await run(); }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or InvalidDataException) { return; }
        throw new InvalidOperationException(label);
    }
    await RejectPair(() => ReviewPair(id, id, input), "repeated package");
    var reviewedPair = await ReviewPair(id, other, input);
    var reverse = await ReviewPair(other, id, input);
    Check(reviewedPair.First is { Rank: 2, Scale: 2 } && reviewedPair.Second is { Rank: 3, Scale: 1 } &&
        reviewedPair.Second.Id == other && reviewedPair.TokenSignature != reverse.TokenSignature &&
        reviewedPair.TokenSignature != choice.TokenSignature, "pair order or settings missing from review");
    await RejectPair(() => trial.CompareAsync(reviewedPair, input, false), "unconfirmed pair");
    await RejectPair(() => trial.CompareAsync(reviewedPair with { Second = reviewedPair.Second! with { Scale = 5 } },
        input, true), "changed scale");
    await RejectPair(() => trial.CompareAsync(reverse with { TokenSignature = reviewedPair.TokenSignature },
        input, true), "reused review after swap");
    var altered = Path.Combine(otherFolder, weightsFile);
    var saved = File.ReadAllBytes(altered);
    try
    {
        File.WriteAllBytes(altered, [.. saved, (byte)0]);
        await RejectPair(() => trial.CompareAsync(reviewedPair, input, true), "changed second adapter");
    }
    finally { File.WriteAllBytes(altered, saved); }

    var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var occupied = scheduler.RunPackagedTrainingAsync(async (_, stop) =>
    {
        held.SetResult();
        await resume.Task.WaitAsync(TimeSpan.FromSeconds(15), stop);
        return "fixture";
    });
    await held.Task.WaitAsync(TimeSpan.FromSeconds(5));
    var queued = RejectPair(() => trial.CompareAsync(reviewedPair, input, true), "archived second adapter in queue");
    try { await exchange.SetArchivedAsync(other, true); }
    finally { resume.TrySetResult(); }
    await occupied;
    await queued;
    await exchange.SetArchivedAsync(other, false);

    admitted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var pairedJob = trial.CompareAsync(reviewedPair, input, true);
    await admitted.Task.WaitAsync(TimeSpan.FromSeconds(10));
    try
    {
        foreach (var selected in new[] { id, other })
        {
            try { await exchange.SetArchivedAsync(selected, true); }
            catch (IOException) { continue; }
            throw new Exception("Archived one of the active pair.");
        }
    }
    finally
    {
        var jobInfo = scheduler.ListJobs().Single(j => j.Operation == $"learning.{format}.compare" && j.CanCancel);
        Check(scheduler.CancelJob(jobInfo.JobId), "pair cancellation request");
    }
    try { await pairedJob; throw new Exception("Pair cancellation ignored."); }
    catch (OperationCanceledException) { }
    foreach (var selected in new[] { id, other })
    {
        await exchange.SetArchivedAsync(selected, true);
        await exchange.SetArchivedAsync(selected, false);
    }
    Console.WriteLine($"PASS {format} pair consent, ordered token signatures, changed scale, stale source, queued archive and two active leases.");

    await Invoke("ChangeModelAsync");
    Set("package", id);
    await Invoke("PreviewAsync", Enum.Parse(actionType, "Export"));
    var candidates = (System.Collections.IEnumerable)type.GetProperty("AdditionalAdapters", flags)!.GetValue(panel)!;
    var available = candidates.Cast<object>().Single();
    Check((string)available.GetType().GetProperty("Id")!.GetValue(available)! == other, "second adapter choices");
    Set("trialPrompt", input);
    void SelectSecond(string? value)
    {
        Set("secondPackage", value);
        type.GetMethod("EditTrial", flags)!.Invoke(panel, null);
        Check(Read("trialReview") is null && !(bool)Read("trialConsent")! && Read("comparison") is null,
            "editing the pair retained the previous review");
    }
    SelectSecond(other);
    await Invoke("RunTrialAsync", false);
    Check((MlxExchangeTrial.Review?)Read("trialReview") == reviewedPair, "panel pair review");
    Set("trialConsent", true);
    SelectSecond(null);
    await Invoke("RunTrialAsync", true);
    Check(Read("comparison") is null, "removed adapter kept approval");
    SelectSecond(other);
    await Invoke("RunTrialAsync", false);
    Set("trialConsent", true);
    await Invoke("RunTrialAsync", true);
    var together = (MlxExchangeTrial.Comparison?)Read("comparison");
    if (together is not { FirstOnly: not null, SecondOnly: not null })
        throw new InvalidOperationException("Missing individual answers for the pair.");
    Check(together.Original == displayed!.Original && together.FirstOnly == displayed.WithAdapter && !(bool)Read("trialConsent")! &&
        Read("trialReview") is null, "paired panel result or one-shot approval");
    if (peft)
    {
        var expected = JsonNode.Parse(File.ReadAllText(Path.Combine(scratch, "answers.json")))!;
        string Digest(string value) => Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
        Check(Digest(displayed!.Original) == (string?)expected["base"] &&
            Digest(together.FirstOnly) == (string?)expected["first"] &&
            Digest(together.SecondOnly) == (string?)expected["second"] &&
            Digest(together.WithAdapter) == (string?)expected["pair"], "independent full-prefix reference");
        Console.WriteLine("PASS base, both individual answers and pair matched independent CPU generation.");
    }
    SelectSecond(null);
    await Invoke("RunTrialAsync", false);
    Set("trialConsent", true);
    await Invoke("RunTrialAsync", true);
    Check((MlxExchangeTrial.Comparison?)Read("comparison") == displayed, "single rollback after pair");
    var reversed = together with { FirstOnly = together.SecondOnly, SecondOnly = together.FirstOnly };
    Check(await trial.CompareAsync(reverse, input, true) == reversed, "reversed compatible pair");
    Check(await trial.CompareAsync(reviewedPair, input, true) == together, "pair reapplication");
    var pairCorrect = 0;
    var secondCorrect = 0;
    var differentFromBase = 0;
    foreach (var (question, target) in probes)
    {
        var resultPair = question == input ? together : await trial.CompareAsync(
            await ReviewPair(id, other, question), question, true);
        var single = await trial.CompareAsync(await ReviewSingle(other, question), question, true);
        Check(resultPair.Original == firstAnswers[question].Original && resultPair.Original == single.Original &&
            resultPair.FirstOnly == firstAnswers[question].WithAdapter && resultPair.SecondOnly == single.WithAdapter,
            "individual answers differed from isolated comparison");
        if (resultPair.SecondOnly == target) secondCorrect++;
        if (resultPair.WithAdapter == target) pairCorrect++;
        if (resultPair.Original != resultPair.WithAdapter) differentFromBase++;
    }
    Console.WriteLine($"PASS isolated answers reproduced. Exact base {original}/3, first {adapted}/3, " +
        $"second {secondCorrect}/3, pair {pairCorrect}/3, pair changed from base {differentFromBase}/3.");
    SelectSecond(other);
    await Invoke("ChangeModelAsync");
    Check(Read("secondPackage") is null && (string)Read("trialPrompt")! == "", "model change retained the pair");
    Console.WriteLine($"PASS compiled {format} pair selector, consent invalidation, removal, single rollback, reversed order and reapplication.");
}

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
