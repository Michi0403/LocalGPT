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
    throw new ArgumentException("Supply an isolated SSD profile, seeded fixture folder, managed Python executable, compiled app directory and CPython shared library.");

var scratch = Path.GetFullPath(args[0]);
var fixtures = Path.GetFullPath(args[1]);
var python = Path.GetFullPath(args[2]);
var app = Path.GetFullPath(args[3]);
var library = Path.GetFullPath(args[4]);
IPlatformRuntimeService platform = OperatingSystem.IsWindows() ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
var nativePaths = typeof(ModelTrainingService).Assembly.GetType("LocalGPT.LocalGptApplicationDataPaths", throwOnError: true)!;
var nativeRoot = (string)nativePaths.GetMethod("ResolveUserRoot")!.Invoke(null, null)!;
Check(platform.IsSameOrDescendantPath(scratch, nativeRoot), "The application did not resolve isolated Python state.");
var home = Path.Combine(scratch, Guid.NewGuid().ToString("N"));
var modelRoot = Path.Combine(home, "models");
var manifests = Path.Combine(modelRoot, ".localgpt", "manifests");
Directory.CreateDirectory(manifests);
var registered = new List<LocalAiModelInstallation>();
var revision = new string('1', 40);
foreach (var (mode, capability) in new[] { ("text-to-video", LocalAiCapability.TextToVideo), ("image-to-video", LocalAiCapability.ImageToVideo) })
{
    var model = new LocalAiModelInstallation
    {
        InstallationId = mode, ModelId = $"seeded-cogvideox/{mode}", Revision = revision,
        SourceProvider = "Hugging Face Hub", LocalPath = Path.Combine(modelRoot, mode), Capabilities = [capability]
    };
    var checkpoint = Path.Combine(fixtures, mode);
    foreach (var file in Directory.EnumerateFiles(checkpoint, "*", SearchOption.AllDirectories))
    {
        var destination = Path.Combine(model.LocalPath, Path.GetRelativePath(checkpoint, file));
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(file, destination);
    }
    await File.WriteAllTextAsync(Path.Combine(manifests, mode + ".json"), JsonSerializer.Serialize(model));
    registered.Add(model);
}

var toolchains = Stub<IToolchainExecutionProfileService>((_, _) => Task.FromResult<ToolchainExecutionProfile?>(null));
using var services = new ServiceCollection().AddLogging().AddSingleton(toolchains).BuildServiceProvider();
var policy = Stub<ILocalGptRuntimePolicyDataService>((method, values) => (method.Name, values![0]) switch
{
    ("GetJson", "ModelTrainingVideoLoraOptionsJson") => JsonSerializer.Deserialize("""
        {"Width":16,"Height":16,"Frames":9,"FramesPerSecond":4,"MaxSteps":4,"LoraRank":4,"LearningRate":0.01,
        "Seed":1234,"Device":"cpu","VerificationSteps":3,"GuidanceScale":2,"MaximumSamples":8,
        "MaximumClipBytes":1048576,"MaximumDecodedPixels":4194304}
        """, method.ReturnType),
    ("GetJson", "PythonNetRuntimeParametersJson") => new PythonNetRuntimeParameters { DefaultQueueCapacity = 8, MinimumQueueCapacity = 1, MaximumQueueCapacity = 16 },
    ("GetJson", "LocalAiRuntimeParametersJson") => new LocalAiRuntimeParameters
    {
        MinimumImageDimension = 16, MaximumImageDimension = 128, MaximumVideoWidth = 128, MaximumVideoHeight = 128,
        MinimumGenerationSteps = 1, MaximumGenerationSteps = 16, MinimumGuidanceScale = 1, MaximumGuidanceScale = 8,
        MinimumVideoFrames = 5, MaximumVideoFrames = 49, MinimumFramesPerSecond = 1, MaximumFramesPerSecond = 24,
        MinimumInputMegabytes = 1, MaximumInputMegabytes = 128, MinimumImagePixels = 16, MaximumImagePixels = 4194304
    },
    ("GetString", "ModelTrainingRootFolderName") => "ModelTraining",
    ("GetString", "ModelTrainingTrainerScriptRelativePath") => "Runtime/Python/localgpt_lora_trainer.py",
    ("GetString", "ModelTrainingPythonExecutableOverride") => "",
    ("GetInt", "ModelTrainingTrainTimeoutSeconds") => 90,
    ("GetCollection", "ArtifactTextExtensions") => FrozenSet<string>.Empty,
    ("GetCollection", "ModelTrainingScrubbedEnvironmentMarkers") => new[] { "TOKEN", "PASSWORD", "PYTHONPATH" }.ToFrozenSet(),
    _ => throw new InvalidOperationException($"Unexpected policy call {method.Name}.")
});
var paths = Stub<ILocalGptApplicationPathService>((_, _) => new LocalGptApplicationPathLayout { UserDataRoot = home });
var configuration = new ConfigurationRoot
{
    PythonCore = new PythonCoreOptions
    {
        ModelRoot = modelRoot, ArtifactRoot = Path.Combine(home, "published"), PythonExecutable = python,
        VirtualEnvironmentPath = Path.GetDirectoryName(Path.GetDirectoryName(python))!, PythonRuntime = library,
        QueueCapacity = 8, DefaultDevice = "cpu", CacheModels = true
    }
};
var options = Stub<IOptionsMonitor<ConfigurationRoot>>((_, _) => configuration);
var environment = Stub<IWebHostEnvironment>((_, _) => app);
var uploads = Stub<IChatUploadWorkspaceService>((method, values) =>
    method.Name == "ResolveWorkspacePath" && Equals(values![0], "videos") ? fixtures : null);
var catalog = new LocalGptCatalogService(policy, NullLogger<LocalGptCatalogService>.Instance);
var artifacts = new LocalAiArtifactService(options, platform, NullLogger<LocalAiArtifactService>.Instance, catalog);
var checkpointFiles = new GraftImageLoraDeploymentStore(paths, policy, platform);
var deployments = new GraftVideoLoraDeploymentStore(checkpointFiles);
await using var coordinator = new PythonNetRuntimeCoordinator(options, environment, platform, policy,
    services.GetRequiredService<Microsoft.Extensions.Logging.ILogger<PythonNetRuntimeCoordinator>>());
LocalAiRuntimeService OpenRuntime(GraftVideoLoraDeploymentStore store) =>
    new(options, null!, null!, toolchains, null!, coordinator, artifacts, uploads, platform, null!, environment, policy, null!,
        checkpointFiles, NullLogger<LocalAiRuntimeService>.Instance, applicationPaths: paths, videoDeployments: store);
var media = OpenRuntime(deployments);
var provider = Stub<IProviderModelRuntimeService>((_, _) => Task.FromResult<IReadOnlyList<MultiModelCouncilModelCandidate>>([]));
var history = new TrainingAttemptMonitor(paths, policy, platform, NullLogger<TrainingAttemptMonitor>.Instance);
var scheduler = new PythonTaskOrchestrationService(coordinator, options, services.GetRequiredService<IServiceScopeFactory>(),
    NullLogger<PythonTaskOrchestrationService>.Instance, history);
var training = new ModelTrainingService(policy, paths, media, scheduler, platform, environment, null!, null!, null!, null!, null!,
    provider, null!, checkpointFiles, NullLogger<ModelTrainingService>.Instance, videoDeployments: deployments);
var jsonType = typeof(ModelTrainingService).Assembly.GetType("LocalGPT.Services.Helpers.DxAiFunctionJsonService", throwOnError: true)!;
var json = (IDxAiFunctionJsonService)ActivatorUtilities.CreateInstance(services, jsonType);
var trainer = new GraftVideoLoraRunFunction(training, uploads, json, NullLogger<GraftVideoLoraRunFunction>.Instance);
var deploy = new GraftVideoLoraDeployFunction(media, deployments, json, NullLogger<GraftVideoLoraDeployFunction>.Instance);
Check((await training.GetCatalogAsync()).Count(entry => entry.Status == "video_lora_metadata_compatible") == 2, "Both pinned classes should be identified.");
Check(trainer.Descriptor.RequiresHumanConfirmation && !trainer.Descriptor.SupportsAutomaticInvocation &&
    deploy.Descriptor.RequiresHumanConfirmation && !deploy.Descriptor.SupportsAutomaticInvocation, "Approval descriptor");

var captions = new[] { "orange square moves right", "green frame moves down", "blue ball moves left" };
foreach (var model in registered)
{
    var mode = model.InstallationId;
    var image = mode == "image-to-video";
    var samples = Enumerable.Range(0, 3).Select(index =>
    {
        var clip = $"clip-{index}.mp4";
        var condition = image ? $"source-{index}.png" : null;
        return new GraftVideoLoraSample(clip, Digest(Path.Combine(fixtures, clip)), captions[index], $"family-{index}", index == 2,
            condition, condition is null ? null : Digest(Path.Combine(fixtures, condition)));
    }).ToArray();
    var request = new GraftVideoLoraTrainingRequest
    {
        Mode = mode, CheckpointInstallationId = mode, CheckpointRevision = revision,
        WorkspaceName = "videos", Samples = samples
    };
    Check(!(await trainer.InvokeAsync(Invocation(request, false))).Succeeded, "Training accepted without approval.");
    request.Mode = image ? "text-to-video" : "image-to-video";
    Check(!(await trainer.InvokeAsync(Invocation(request))).Succeeded, "Training accepted an incompatible pipeline.");
    request.Mode = mode;
    request.Samples = [samples[0], samples[1], samples[2] with { ClipSha256 = new string('F', 64) }];
    Check(!(await trainer.InvokeAsync(Invocation(request))).Succeeded, "Training accepted altered clip bytes.");
    request.Samples = [samples[0], samples[1], samples[2] with { Caption = string.Concat(Enumerable.Repeat("extra detail ", 32)) }];
    var tooLong = await trainer.InvokeAsync(Invocation(request));
    Check(!tooLong.Succeeded && tooLong.Error?.Contains("checkpoint token limit", StringComparison.Ordinal) == true,
        "An approved overlong caption was silently truncated.");
    request.Samples = samples;
    var trained = await trainer.InvokeAsync(Invocation(request));
    Check(trained.Succeeded, trained.Error);
    var result = JsonSerializer.SerializeToNode(trained.Value)!.AsObject();
    var attempt = result["attemptId"]!.GetValue<Guid>();
    var sha = result["adapterSha256"]!.GetValue<string>();
    var folder = result["evidenceFolder"]!.GetValue<string>();
    var provenance = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(folder, "provenance.json")))!;
    Check(result["quality"]?.GetValue<string>() == "unqualified" && Digest(result["adapterPath"]!.GetValue<string>()) == sha &&
        provenance["IndependentVerification"]?["mode"]?.GetValue<string>() == mode &&
        provenance["IndependentVerification"]?["comparisons"]?[0]?["base"]?["decoded_sha256"]?.GetValue<string>() !=
        provenance["IndependentVerification"]?["comparisons"]?[0]?["adapted"]?["decoded_sha256"]?.GetValue<string>(),
        "Independent adapter and frame readback evidence.");
    var deployment = new GraftVideoLoraDeploymentRequest
    {
        AttemptId = attempt, Mode = mode, CheckpointInstallationId = mode, CheckpointRevision = revision,
        AdapterSha256 = sha, Active = true
    };
    Check(!(await deploy.InvokeAsync(Invocation(deployment, false))).Succeeded, "Deployment accepted without approval.");
    deployment.AdapterSha256 = new string('E', 64);
    Check(!(await deploy.InvokeAsync(Invocation(deployment))).Succeeded, "Deployment accepted a different adapter SHA.");
    deployment.AdapterSha256 = sha;
    var approval = await deploy.InvokeAsync(Invocation(deployment));
    Check(approval.Succeeded, approval.Error);
    var reopened = OpenRuntime(new GraftVideoLoraDeploymentStore(checkpointFiles));
    var baseline = await Render(reopened, mode, null);
    var adapted = await Render(reopened, mode, attempt);
    Check(baseline.Succeeded && adapted.Succeeded && adapted.ArtifactSha256 != baseline.ArtifactSha256 &&
        adapted.Metadata.GetValueOrDefault("graft_deployment_id") == attempt.ToString("N") &&
        adapted.Metadata.GetValueOrDefault("graft_adapter_sha256") == sha &&
        adapted.Metadata.GetValueOrDefault("graft_video_mode") == mode, "Normal serving: " + adapted.Message);
    var published = artifacts.Resolve(adapted.ArtifactId, adapted.ArtifactFileName);
    Check(published is { ContentType: "video/mp4" } && Digest(published.FullPath) == adapted.ArtifactSha256, "Published MP4 bytes and digest.");
    var opposite = image ? "text-to-video" : "image-to-video";
    await RequireUnavailable(reopened, opposite, attempt);
    deployment.Active = false;
    var rolledBack = await deploy.InvokeAsync(Invocation(deployment));
    Check(rolledBack.Succeeded, rolledBack.Error);
    await RequireUnavailable(reopened, mode, attempt);
    var restored = await Render(reopened, mode, null);
    Check(restored.Succeeded && restored.ArtifactSha256 == baseline.ArtifactSha256, "Baseline artifact drifted during adapter rollout.");
    Console.WriteLine($"PASS {mode}: attempt {attempt}, adapter {sha}, baseline MP4 {baseline.ArtifactSha256}, adapted MP4 {adapted.ArtifactSha256}");
}

DxAiFunctionInvocationRequest Invocation(object parameters, bool approved = true) => new()
{
    UserConfirmed = approved,
    Parameters = JsonSerializer.SerializeToElement(parameters, new JsonSerializerOptions(JsonSerializerDefaults.Web))
};

Task<LocalAiRuntimeJobResult> Render(LocalAiRuntimeService runtime, string mode, Guid? deploymentId) => mode == "image-to-video"
    ? runtime.GenerateVideoFromWorkspaceImageAsync(new LocalAiImageToVideoRequest
    {
        ModelInstallationId = mode, GraftVideoLoraDeploymentId = deploymentId, Prompt = captions[2],
        WorkspaceName = "videos", RelativePath = "source-2.png", Width = 16, Height = 16, Frames = 9,
        Steps = 3, GuidanceScale = 2, FramesPerSecond = 4, Seed = 1234
    })
    : runtime.GenerateVideoAsync(new LocalAiVideoGenerationRequest
    {
        ModelInstallationId = mode, GraftVideoLoraDeploymentId = deploymentId, Prompt = captions[2],
        Width = 16, Height = 16, Frames = 9, Steps = 3, GuidanceScale = 2, FramesPerSecond = 4, Seed = 1234
    });

async Task RequireUnavailable(LocalAiRuntimeService runtime, string mode, Guid attempt)
{
    try { await Render(runtime, mode, attempt); }
    catch (InvalidOperationException) { return; }
    throw new InvalidOperationException("The GRAFT adapter was accepted outside its active, approved mode.");
}

static void Check(bool success, string? diagnosis)
{
    if (!success) throw new InvalidOperationException("CogVideoX qualification failed: " + diagnosis);
}

static string Digest(string file)
{
    using var stream = File.OpenRead(file);
    return Convert.ToHexString(SHA256.HashData(stream));
}

static T Stub<T>(Func<MethodInfo, object?[]?, object?> invoke) where T : class
{
    var stub = DispatchProxy.Create<T, VideoFixtureProxy>();
    ((VideoFixtureProxy)(object)stub).Handler = invoke;
    return stub;
}

public class VideoFixtureProxy : DispatchProxy
{
    public Func<MethodInfo, object?[]?, object?> Handler { get; set; } = null!;
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args);
}
