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

if (args.Length != 5)
    throw new ArgumentException("Supply private scratch folder, pinned tiny checkpoint, sample upload folder, managed Python executable and compiled application directory.");

var scratch = Path.GetFullPath(args[0]);
var checkpoint = Path.GetFullPath(args[1]);
var uploads = Path.GetFullPath(args[2]);
var python = Path.GetFullPath(args[3]);
var application = Path.GetFullPath(args[4]);
Directory.CreateDirectory(scratch);
var userData = Path.Combine(scratch, Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(userData);
var wrongModel = Path.Combine(userData, "wrong-architecture");
Directory.CreateDirectory(wrongModel);
await File.WriteAllTextAsync(Path.Combine(wrongModel, "model_index.json"), """{"_class_name":"StableDiffusionXLPipeline"}""");
var revision = "f63f624ad8f785183be8b0ef38b391fe34b0594b";
LocalAiModelInstallation Installation(string name, string path, string version) => new()
{
    InstallationId = name, ModelId = name, LocalPath = path, Revision = version, SourceProvider = "Hugging Face Hub",
    Capabilities = [LocalAiCapability.ImageGeneration]
};
IReadOnlyList<LocalAiModelInstallation> models =
[
    Installation("pinned", checkpoint, revision), Installation("mutable", checkpoint, "main"),
    Installation("wrong", wrongModel, revision)
];
var runtime = Stub<ILocalAiRuntimeService>((method, _) => method.Name switch
{
    "GetInstalledModels" => models,
    "GetManagedPythonExecutable" => python,
    _ => throw new MissingMethodException(method.Name)
});
var services = new ServiceCollection().AddLogging().BuildServiceProvider();
using var serviceProvider = services;
var policy = Stub<ILocalGptRuntimePolicyDataService>((method, arguments) => (method.Name, arguments![0]) switch
{
    ("GetJson", "ModelTrainingImageLoraOptionsJson") => JsonSerializer.Deserialize("""
        {"Resolution":64,"MaxSteps":4,"LoraRank":4,"LearningRate":0.001,"Seed":1234,"Device":"cpu","VerificationSteps":4,
        "GuidanceScale":2,"MaximumSamples":8,"MaximumImageBytes":1048576,"MaximumDecodedPixels":4194304}
        """, method.ReturnType),
    ("GetString", "ModelTrainingRootFolderName") => "ModelTraining",
    ("GetString", "ModelTrainingTrainerScriptRelativePath") => "Runtime/Python/localgpt_lora_trainer.py",
    ("GetString", "ModelTrainingPythonExecutableOverride") => "",
    ("GetInt", "ModelTrainingTrainTimeoutSeconds") => 90,
    ("GetCollection", "ModelTrainingScrubbedEnvironmentMarkers") => new[] { "TOKEN", "PASSWORD", "PYTHONPATH" }.ToFrozenSet(),
    _ => throw new InvalidOperationException($"Unexpected policy call {method.Name}.")
});
var paths = Stub<ILocalGptApplicationPathService>((_, _) => new LocalGptApplicationPathLayout { UserDataRoot = userData });
IPlatformRuntimeService platform = OperatingSystem.IsWindows() ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
var history = new TrainingAttemptMonitor(paths, policy, platform, NullLogger<TrainingAttemptMonitor>.Instance);
var options = Stub<IOptionsMonitor<ConfigurationRoot>>((_, _) => new ConfigurationRoot());
var scheduler = new PythonTaskOrchestrationService(null!, options, services.GetRequiredService<IServiceScopeFactory>(),
    NullLogger<PythonTaskOrchestrationService>.Instance, history);
var env = Stub<IWebHostEnvironment>((_, _) => application);
var provider = Stub<IProviderModelRuntimeService>((_, _) => Task.FromResult<IReadOnlyList<MultiModelCouncilModelCandidate>>([]));
var training = new ModelTrainingService(policy, paths, runtime, scheduler, platform, env, null!, null!, null!, null!, null!,
    provider, null!, NullLogger<ModelTrainingService>.Instance);
var workspace = Stub<IChatUploadWorkspaceService>((method, arguments) =>
    method.Name == "ResolveWorkspacePath" && Equals(arguments![0], "approved-images") ? uploads : null);
var jsonType = typeof(ModelTrainingService).Assembly.GetType("LocalGPT.Services.Helpers.DxAiFunctionJsonService", throwOnError: true)!;
var json = (IDxAiFunctionJsonService)ActivatorUtilities.CreateInstance(services, jsonType);
var handler = new ModelTrainingImageLoraRunFunction(training, workspace, json, NullLogger<ModelTrainingImageLoraRunFunction>.Instance);
Check(handler.Descriptor.RequiresHumanConfirmation && handler.Descriptor.SupportsDeferredApprovalRequest
    && handler.Descriptor.ApprovalRequiredBeforeCompletion && !handler.Descriptor.SupportsAutomaticInvocation, "approval descriptor");

var catalog = await training.GetCatalogAsync();
Check(catalog.Single(row => row.Model == "pinned").Status == "image_lora_metadata_compatible" &&
    catalog.Where(row => row.Model is "wrong" or "mutable").All(row => row.Status == "checkpoint_unsupported"), "metadata admission");
var captions = new[] { "orange stripe", "green diamond", "blue frame" };
var samples = Enumerable.Range(0, 3).Select(i => new ModelTrainingImageLoraSample($"sample-{i}.png",
    Digest(Path.Combine(uploads, $"sample-{i}.png")), captions[i], $"family-{i}", i == 2)).ToArray();
var input = new ModelTrainingImageLoraRequest
{
    CheckpointInstallationId = "pinned", CheckpointRevision = revision, WorkspaceName = "approved-images", Samples = samples
};

async Task<DxAiFunctionInvocationResult> Invoke(bool approved = true) => await handler.InvokeAsync(new()
{
    UserConfirmed = approved,
    Parameters = JsonSerializer.SerializeToElement(input, new JsonSerializerOptions(JsonSerializerDefaults.Web))
});

var refusal = await Invoke(approved: false);
Check(!refusal.Succeeded && refusal.Error?.Contains("Approval is required", StringComparison.Ordinal) == true, "unapproved submission");
input.Samples = [samples[0], samples[1], samples[2] with { Family = samples[0].Family.ToUpperInvariant() }];
refusal = await Invoke();
Check(!refusal.Succeeded && refusal.Error?.Contains("boundaries", StringComparison.Ordinal) == true, "cross-split family leakage");
input.Samples = [samples[0], samples[1], samples[2] with { ImageSha256 = new string('A', 64) }];
refusal = await Invoke();
Check(!refusal.Succeeded && refusal.Error?.Contains("changed before training", StringComparison.Ordinal) == true, "stale image hash");
input.Samples = [samples[0], samples[1], samples[2] with { RelativePath = "../sample-2.png" }];
refusal = await Invoke();
Check(!refusal.Succeeded && refusal.Error?.Contains("workspace-relative", StringComparison.Ordinal) == true, "workspace traversal");

input.Samples = samples;
var outcome = await Invoke();
Check(outcome.Succeeded, outcome.Error);
var result = JsonSerializer.SerializeToNode(outcome.Value)!.AsObject();
Check(result["status"]?.GetValue<string>() == "media_adapter_render_verified" && result["quality"]?.GetValue<string>() == "unqualified",
    "rendering evidence must not authorize quality claims");
var evidence = result["evidenceFolder"]!.GetValue<string>();
var adapter = result["adapterPath"]!.GetValue<string>();
var receipt = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(evidence, "provenance.json")))!.AsObject();
var id = receipt["AttemptId"]!.GetValue<Guid>();
Check(receipt["Revision"]?.GetValue<string>() == revision && receipt["Training"]?["observed_steps"]?.GetValue<int>() == 4 &&
    receipt["Inputs"]!.AsArray().Count == 3 && receipt["Adapter"]?["Sha256"]?.GetValue<string>() == Digest(adapter) &&
    receipt["Renders"]![0]!["Base"]!["Sha256"]?.GetValue<string>() == Digest(Path.Combine(evidence, "output", "base-1.png")) &&
    receipt["Renders"]![0]!["Adapted"]!["Sha256"]?.GetValue<string>() == Digest(Path.Combine(evidence, "output", "adapted-1.png")) &&
    receipt["IndependentVerification"]?["comparisons"]?[0]?["base"]?["pixel_sha256"]?.GetValue<string>() !=
    receipt["IndependentVerification"]?["comparisons"]?[0]?["adapted"]?["pixel_sha256"]?.GetValue<string>(), "durable exact render evidence");
Check(new DirectoryInfo(evidence).GetDirectories().All(item => item.Name != "inputs") &&
    !File.Exists(Path.Combine(evidence, "image-lora-config.json")), "private inputs cleared");
var reopenedScheduler = new PythonTaskOrchestrationService(null!, options, services.GetRequiredService<IServiceScopeFactory>(),
    NullLogger<PythonTaskOrchestrationService>.Instance, history);
Check(reopenedScheduler.ListJobs().Any(job => job.JobId == id && job.Status == "Completed"), "reopened scheduler receipt");
Console.WriteLine($"PASS GRAFT image LoRA managed attempt {id}, {receipt["Training"]?["trainable_parameters"]} trained parameters");
Console.WriteLine($"Adapter SHA-256 {Digest(adapter)}");
Console.WriteLine($"Comparison {receipt["IndependentVerification"]?["comparisons"]}");

static void Check(bool success, string? description)
{
    if (!success) throw new InvalidOperationException("GRAFT qualification failed: " + description);
}

static string Digest(string file)
{
    using var stream = File.OpenRead(file);
    return Convert.ToHexString(SHA256.HashData(stream));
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
