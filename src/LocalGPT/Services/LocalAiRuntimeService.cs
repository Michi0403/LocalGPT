using LocalGPT.BusinessObjects;
using LocalGptConfigurationRoot = LocalGPT.BusinessObjects.ConfigurationRoot;
using LocalGPT.Interfaces;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services;

/// <summary>Coordinates LocalGPT-managed Python environments, specialized local models and media inference.</summary>
/// <param name="options">Options containing the caller-supplied values that control this operation.</param>
/// <param name="configurationWriter">Configuration writer dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="toolchainDiscovery">Toolchain discovery service dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="toolchainProfiles">Toolchain execution profile service dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="projectMaintenance">Project maintenance service dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="python">Python net runtime coordinator dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="artifacts">Local ai artifact service dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="uploads">Chat upload workspace service dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="platform">Platform runtime service dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="hardwareInventory">Local hardware discovery used for accelerator profile suggestions.</param>
/// <param name="environment">Web host environment dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="runtimePolicy">Local gpt runtime policy data service dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
/// <param name="console">Publishes setup progress to LocalGPT's operator console.</param>
/// <param name="imageDeployments">Validates approved optional Stable Diffusion adapters before inference.</param>
/// <param name="videoDeployments">Verifies optional CogVideoX deployment evidence before rendering.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
/// <param name="whisperDeployments">Validates separately approved explicit Whisper adapter tests.</param>
/// <param name="applicationPaths">Supplies the owned user-data root for private transcription inputs.</param>
/// <param name="exchange">Verifies per-request operator-selected learning packages independently of GRAFT deployments.</param>
public sealed partial class LocalAiRuntimeService(
    IOptionsMonitor<LocalGptConfigurationRoot> options,
    IConfigurationWriter configurationWriter,
    IToolchainDiscoveryService toolchainDiscovery,
    IToolchainExecutionProfileService toolchainProfiles,
    IProjectMaintenanceService projectMaintenance,
    IPythonNetRuntimeCoordinator python,
    ILocalAiArtifactService artifacts,
    IChatUploadWorkspaceService uploads,
    IPlatformRuntimeService platform,
    IHardwareInventoryService hardwareInventory,
    IWebHostEnvironment environment,
    ILocalGptRuntimePolicyDataService runtimePolicy,
    IConsoleCommandService console,
    GraftImageLoraDeploymentStore imageDeployments,
    ILogger<LocalAiRuntimeService> logger, GraftWhisperLoraTestDeploymentStore? whisperDeployments = null,
    ILocalGptApplicationPathService? applicationPaths = null, GraftVideoLoraDeploymentStore? videoDeployments = null,
    LearningExchange? exchange = null) : ILocalAiRuntimeService
{
    /// <summary>
    /// Stores the internal JSON options state used by <see cref="LocalAiRuntimeService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    /// <summary>
    /// Gets the parameters value that forms part of the local AI runtime state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The parameters value exposed by <see cref="LocalAiRuntimeService"/>.</value>
    private LocalAiRuntimeParameters Parameters => runtimePolicy.GetJson<LocalAiRuntimeParameters>("LocalAiRuntimeParametersJson");

    private void ReportInstallProgress(IProgress<string>? progress, string message)
    {
        try
        {
            console.PublishOperatorMessage(message);
            progress?.Report(message);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.ReportInstallProgress failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task InstallTrainingDependenciesAsync(bool useMlx, bool userConfirmed, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        try
        {
            RequireConfirmation(userConfirmed, "installing LoRA training dependencies");
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            var setting = useMlx ? "ModelTrainingMlxPackagesJson" : "ModelTrainingPyTorchPackagesJson";
            var profile = runtimePolicy.GetJson<LocalAiPackageProfile>(setting);
            if (!useMlx)
                await PinInstalledTorchAsync(profile,
                    "PyTorch could not load in the managed Python environment. Install the build for this machine in Install → Local AI runtimes, then retry LoRA preparation.",
                    progress, cancellationToken).ConfigureAwait(false);

            await InstallPackagesAsync(profile, cancellationToken, progress).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "LoRA dependency installation was canceled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning("LoRA dependency installation failed with {ExceptionType}.", exception.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Stores the in-memory executable capabilities collection maintained internally by <see cref="LocalAiRuntimeService"/> for its current workflow state.
    /// </summary>
    private readonly IReadOnlyDictionary<LocalAiCapability, string> builtInModelAdapters =
        new Dictionary<LocalAiCapability, string>
        {
            [LocalAiCapability.ImageGeneration] = "image",
            [LocalAiCapability.ImageEditing] = "image-edit",
            [LocalAiCapability.TextToVideo] = "video",
            [LocalAiCapability.ImageToVideo] = "image-to-video",
            [LocalAiCapability.SpeechRecognition] = "asr",
            [LocalAiCapability.SpeechSynthesis] = "audio",
            [LocalAiCapability.AudioGeneration] = "audio"
        };

    /// <inheritdoc />
    public bool SupportsModelCapability(LocalAiCapability capability)
    {
        try
        {
            return builtInModelAdapters.ContainsKey(capability);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.SupportsModelCapability failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    /// <summary>
    /// Defines the runtime policy profile key constant used by <see cref="LocalAiRuntimeService"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const string RuntimePolicyProfileKey = "localai.runtime-policy";
    /// <summary>
    /// Stores the internal configured override state used by <see cref="LocalAiRuntimeService"/> while executing its surrounding workflow.
    /// </summary>
    private PythonCoreOptions? configuredOverride;
    /// <summary>
    /// Stores the internal runtime policy restart required state used by <see cref="LocalAiRuntimeService"/> while executing its surrounding workflow.
    /// </summary>
    private bool runtimePolicyRestartRequired;
    /// <summary>
    /// Stores the internal runtime policy loaded state used by <see cref="LocalAiRuntimeService"/> while executing its surrounding workflow.
    /// </summary>
    private bool runtimePolicyLoaded;
    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to runtime policy load gate state owned by <see cref="LocalAiRuntimeService"/>.
    /// </summary>
    private readonly SemaphoreSlim runtimePolicyLoadGate = new(1, 1);

    /// <summary>
    /// Discovers python as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The collection produced by the operation.</returns>
    public async Task<IReadOnlyList<PythonRuntimeCandidate>> DiscoverPythonAsync(CancellationToken cancellationToken = default)
    {
    try
    {
            var discovered = await toolchainDiscovery.DiscoverAsync(maximumCandidates: 128, cancellationToken: cancellationToken).ConfigureAwait(false);
            var result = new List<PythonRuntimeCandidate>();
            var seen = new HashSet<string>(platform.PathComparer);
            foreach (var candidate in discovered.Where(item => item.ProfileKey.Equals("python", StringComparison.OrdinalIgnoreCase)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var probed = await ProbePythonCandidateAsync(candidate.ExecutablePath, candidate.DiscoverySource, cancellationToken).ConfigureAwait(false);
                if (probed is not null && seen.Add(probed.ExecutablePath))
                    result.Add(probed);
            }
            return result.OrderByDescending(item => item.RuntimeLibraryDetected)
                .ThenByDescending(item => ParsePythonVersion(item.Version))
                .ThenBy(item => item.ExecutablePath, platform.PathComparer)
                .ToList();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(DiscoverPythonAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(DiscoverPythonAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves status as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime status produced by the operation.</returns>
    public async Task<LocalAiRuntimeStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
    try
    {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            var config = CurrentConfig();
            var environmentPath = ResolveEnvironmentPath(config);
            var modelCount = GetInstalledModels().Count;
            var status = new LocalAiRuntimeStatus
            {
                Configured = !string.IsNullOrWhiteSpace(config.PythonExecutable) && !string.IsNullOrWhiteSpace(config.PythonRuntime),
                PythonExecutableExists = !string.IsNullOrWhiteSpace(config.PythonExecutable) && File.Exists(config.PythonExecutable),
                PythonRuntimeLibraryExists = !string.IsNullOrWhiteSpace(config.PythonRuntime) && File.Exists(config.PythonRuntime),
                VirtualEnvironmentExists = File.Exists(ResolveEnvironmentPython(environmentPath)),
                UseIsolatedWorker = config.UseIsolatedWorker,
                PythonNetAvailable = true,
                InterpreterInitialized = python.IsInitialized,
                RestartRequired = python.RestartRequired || runtimePolicyRestartRequired,
                QueueLength = python.QueueLength,
                InstalledModelCount = modelCount,
                PyTorchProfileKeys = GetPackageProfiles().Where(profile => profile.IncludesTorch).Select(profile => profile.Key).ToArray(),
                Message = python.RestartRequired || runtimePolicyRestartRequired
                    ? "Python runtime binding or queue policy changed after interpreter initialization; restart LocalGPT before relying on the changed startup-only settings."
                    : "Local AI runtime status loaded."
            };
            status.SetupGuidance = GetRuntimeSetupGuidance(status);
            return status;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GetStatusAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GetStatusAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs probe as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime status produced by the operation.</returns>
    public async Task<LocalAiRuntimeStatus> ProbeAsync(CancellationToken cancellationToken = default)
    {
    try
    {
            var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
            if (!status.VirtualEnvironmentExists || status.RestartRequired ||
                (!status.UseIsolatedWorker && (!status.PythonExecutableExists || !status.PythonRuntimeLibraryExists || !status.PythonNetAvailable)))
            {
                status.Message = "Probe unavailable. " + status.SetupGuidance;
                return status;
            }
            var result = await python.ExecuteAsync(new LocalAiRuntimeJobRequest
            {
                IsolatedPython = CurrentConfig().UseIsolatedWorker,
                ManagedWorkerExecutable = CurrentConfig().UseIsolatedWorker ? GetManagedPythonExecutable() : null,
                Operation = "runtime_probe",
                Parameters = new Dictionary<string, object?> { ["device"] = CurrentConfig().DefaultDevice }
            }, cancellationToken).ConfigureAwait(false);
            status.ProbeSucceeded = result.Succeeded;
            status.InterpreterInitialized = python.IsInitialized;
            status.RestartRequired = python.RestartRequired || runtimePolicyRestartRequired;
            status.QueueLength = python.QueueLength;
            status.PythonVersion = result.Metadata.GetValueOrDefault("python_version", string.Empty);
            var device = result.Metadata.GetValueOrDefault("device", string.Empty);
            var backend = result.Metadata.GetValueOrDefault("backend", string.Empty);
            var deviceName = result.Metadata.GetValueOrDefault("device_name", string.Empty);
            var backendLabel = string.IsNullOrWhiteSpace(backend) || backend.Equals(device, StringComparison.OrdinalIgnoreCase) ? device : $"{backend}/{device}";
            status.DeviceSummary = string.IsNullOrWhiteSpace(deviceName) ? backendLabel : $"{backendLabel} · {deviceName}";
            status.Message = result.Message;
            if (result.Succeeded)
                status.Message = result.Metadata.GetValueOrDefault("executionMode") == "managed-python-process"
                    ? "Managed Python worker probe completed. This interpreter runs in its own process."
                    : "Embedded Python.NET runtime probe completed.";
            status.SetupGuidance = status.RestartRequired
                ? GetRuntimeSetupGuidance(status)
                : !result.Succeeded && !status.UseIsolatedWorker && status.VirtualEnvironmentExists
                    ? "Check the selected device and PyTorch installation. If the packages are already present, select Run each media job in a separate process, save the settings and probe again."
                : result.Succeeded && !string.Equals(device, "cpu", StringComparison.OrdinalIgnoreCase)
                    ? "Install the package profile for your task, then select a compatible model under Local AI runtimes."
                    : "In /install → Local AI runtimes, check the Python task monitor and choose the supported PyTorch profile that matches your hardware and driver. Use NVIDIA CUDA, AMD ROCm, Intel XPU, Apple Metal (MPS), or CPU as applicable, then probe again. CPU can take considerably longer for video.";
            return status;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ProbeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ProbeAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves runtime configuration as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime configuration produced by the operation.</returns>
    public async Task<LocalAiRuntimeConfiguration> GetRuntimeConfigurationAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            return BuildRuntimeConfiguration(CurrentConfig());
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Loading the LocalGPT Python execution policy was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Loading the LocalGPT Python execution policy failed; runtime paths and environment values were omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Updates runtime configuration as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime configuration produced by the operation.</returns>
    public async Task<LocalAiRuntimeConfiguration> UpdateRuntimeConfigurationAsync(LocalAiRuntimeConfigurationChangeRequest request, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        try
        {
            RequireConfirmation(userConfirmed, "changing the LocalGPT Python execution policy");
            ArgumentNullException.ThrowIfNull(request);
            cancellationToken.ThrowIfCancellationRequested();

            var device = NormalizeRuntimeDevice(request.DefaultDevice);
            var memoryStrategy = NormalizeMemoryStrategy(request.DefaultMemoryStrategy);
            if (request.MaxParallelProcessJobs is < 1 or > 16) throw new ArgumentOutOfRangeException(nameof(request), "Process worker count must be between 1 and 16.");
            var whisperModel = NormalizeWhisperVariant(request.DefaultWhisperModel);
            var speechTask = NormalizeSpeechTask(request.DefaultSpeechTask);
            if (request.DefaultSpeechLanguage?.Length > 40)
                throw new ArgumentException("Default speech language must not exceed 40 characters.", nameof(request));
            if (request.DefaultSpeechInitialPrompt?.Length > 4000)
                throw new ArgumentException("Default speech initial prompt must not exceed 4000 characters.", nameof(request));
            if (request.QueueCapacity is < 1 or > 1024)
                throw new ArgumentOutOfRangeException(nameof(request), "Python queue capacity must be between 1 and 1024.");
            if (request.MaximumInputMegabytes is < 1 or > 4096)
                throw new ArgumentOutOfRangeException(nameof(request), "Maximum input size must be between 1 and 4096 MiB.");
            if (request.MaximumImagePixels is < 1_000_000 or > 1_000_000_000)
                throw new ArgumentOutOfRangeException(nameof(request), "Maximum image pixels must be between 1,000,000 and 1,000,000,000.");
            if (request.MaximumAudioSeconds is < 1 or > 86_400)
                throw new ArgumentOutOfRangeException(nameof(request), "Maximum audio duration must be between 1 and 86,400 seconds.");
            if (request.MinimumAudioBytesPerSecond is < 1 or > 1_048_576)
                throw new ArgumentOutOfRangeException(nameof(request), "Minimum audio byte density is outside the supported range.");

            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            var previous = CurrentConfig();
            var updated = ClonePythonCore(previous);
            updated.UseIsolatedWorker = request.UseIsolatedWorker;
            updated.DefaultDevice = device;
            updated.DefaultMemoryStrategy = memoryStrategy;
            updated.MaxParallelProcessJobs = request.MaxParallelProcessJobs;
            updated.DefaultWhisperModel = whisperModel;
            updated.DefaultSpeechLanguage = (request.DefaultSpeechLanguage ?? string.Empty).Trim();
            updated.DefaultSpeechTask = speechTask;
            updated.DefaultSpeechInitialPrompt = (request.DefaultSpeechInitialPrompt ?? string.Empty).Trim();
            updated.QueueCapacity = request.QueueCapacity;
            updated.MaximumInputMegabytes = request.MaximumInputMegabytes;
            updated.MaximumImagePixels = request.MaximumImagePixels;
            updated.MaximumAudioSeconds = request.MaximumAudioSeconds;
            updated.MinimumAudioBytesPerSecond = request.MinimumAudioBytesPerSecond;
            updated.CacheModels = request.CacheModels;

            if (python.IsInitialized && previous.QueueCapacity != updated.QueueCapacity)
                runtimePolicyRestartRequired = true;

            var persistedPolicy = new LocalAiRuntimeConfigurationChangeRequest
            {
                UseIsolatedWorker = updated.UseIsolatedWorker,
                DefaultDevice = updated.DefaultDevice,
                DefaultMemoryStrategy = updated.DefaultMemoryStrategy,
                MaxParallelProcessJobs = updated.MaxParallelProcessJobs,
                DefaultWhisperModel = updated.DefaultWhisperModel,
                DefaultSpeechLanguage = updated.DefaultSpeechLanguage,
                DefaultSpeechTask = updated.DefaultSpeechTask,
                DefaultSpeechInitialPrompt = updated.DefaultSpeechInitialPrompt,
                QueueCapacity = updated.QueueCapacity,
                MaximumInputMegabytes = updated.MaximumInputMegabytes,
                MaximumImagePixels = updated.MaximumImagePixels,
                MaximumAudioSeconds = updated.MaximumAudioSeconds,
                MinimumAudioBytesPerSecond = updated.MinimumAudioBytesPerSecond,
                CacheModels = updated.CacheModels
            };
            await toolchainProfiles.SaveProfileAsync(new SaveToolchainExecutionProfileRequest
            {
                UserConfirmed = true,
                Profile = new ToolchainExecutionProfile
                {
                    ProfileKey = RuntimePolicyProfileKey,
                    Name = "Local AI runtime policy",
                    CapabilityKey = "localai.runtime.policy",
                    ExecutionKind = ToolchainExecutionKind.ToolchainExecutable,
                    ConfigurationJson = JsonSerializer.Serialize(persistedPolicy, JsonOptions),
                    IsEnabled = true,
                    IsDefaultForCapability = true,
                    RequiresApproval = false,
                    UpdatedBy = "Local AI runtime service"
                }
            }, cancellationToken).ConfigureAwait(false);
            configuredOverride = updated;
            runtimePolicyLoaded = true;
            logger.LogInformation("Saved LocalGPT local-AI execution policy in the database-backed toolchain profile store; prompt text, paths and environment values were omitted from logs.");
            return BuildRuntimeConfiguration(updated);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Updating the LocalGPT Python execution policy was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Updating the LocalGPT Python execution policy failed; runtime paths, prompts and environment values were omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Performs configure python as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="candidate">Candidate value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task ConfigurePythonAsync(PythonRuntimeCandidate candidate, CancellationToken cancellationToken = default)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(candidate);
            if (!File.Exists(candidate.ExecutablePath))
                throw new FileNotFoundException("The selected Python executable no longer exists.", candidate.ExecutablePath);
            if (string.IsNullOrWhiteSpace(candidate.PythonRuntimeLibrary) || !File.Exists(candidate.PythonRuntimeLibrary))
                throw new InvalidOperationException("The selected Python installation has no resolved shared runtime library. Python.NET cannot bind it safely.");

            if (!platform.IsCompatiblePythonBinary(candidate.ExecutablePath) || !platform.IsCompatiblePythonBinary(candidate.PythonRuntimeLibrary))
                throw new InvalidOperationException("Choose a native arm64 or universal Python executable and matching shared library on Apple silicon.");

            var root = CloneConfiguration(options.CurrentValue);
            root.PythonCore ??= new PythonCoreOptions();
            root.PythonCore.PythonExecutable = Path.GetFullPath(candidate.ExecutablePath);
            root.PythonCore.PythonRuntime = Path.GetFullPath(candidate.PythonRuntimeLibrary);
            root.PythonCore.PythonHome = Path.GetFullPath(candidate.PythonHome);
            root.PythonCore.VirtualEnvironmentPath = ResolveEnvironmentPath(root.PythonCore);
            root.PythonCore.ModelRoot = ResolveModelRoot(root.PythonCore);
            root.PythonCore.ArtifactRoot = ResolveArtifactRoot(root.PythonCore);
            await configurationWriter.SaveAsync(root, cancellationToken).ConfigureAwait(false);
            configuredOverride = ClonePythonCore(root.PythonCore);

            var existingPython = (await projectMaintenance.GetCompilerInstallationsAsync(cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(item => platform.PathComparer.Equals(Path.GetFullPath(item.ExecutablePath), Path.GetFullPath(candidate.ExecutablePath)));
            var installation = await projectMaintenance.SaveCompilerInstallationAsync(new SaveProjectCompilerInstallationRequest
            {
                Id = existingPython?.Id,
                Name = $"Python {candidate.Version}".Trim(),
                Language = "Python",
                ExecutablePath = candidate.ExecutablePath,
                CompilerHomePath = candidate.PythonHome,
                Version = candidate.Version,
                Architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString(),
                DiscoverySource = candidate.DiscoverySource,
                ToolchainKind = "runtime",
                DetectedPlatform = platform.ProviderBootstrapToken,
                ValidationArguments = "--version",
                KnowledgeProfileKey = "python",
                IsEnabled = true,
                IsDefaultForLanguage = true,
                UserConfirmed = true
            }, cancellationToken).ConfigureAwait(false);

            logger.LogInformation("Saved a reviewed Python runtime binding in configuration and the generic toolchain database; executable and shared-library paths were omitted from logs.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ConfigurePythonAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ConfigurePythonAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Creates managed environment as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="progress">Optional reporter for installation phases and package progress.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task CreateManagedEnvironmentAsync(bool userConfirmed, CancellationToken cancellationToken = default, IProgress<string>? progress = null)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            RequireConfirmation(userConfirmed, "creating the LocalGPT-managed Python environment");
            var config = CurrentConfig();
            var pythonExecutable = RequireExistingFile(config.PythonExecutable, "Python executable");
            var environmentPath = ResolveEnvironmentPath(config);
            Directory.CreateDirectory(Path.GetDirectoryName(environmentPath)!);
            if (!Directory.Exists(environmentPath) || !File.Exists(ResolveEnvironmentPython(environmentPath)))
            {
                ReportInstallProgress(progress, "Creating the managed virtual environment…");
                var create = await RunProcessAsync(pythonExecutable, ["-m", "venv", environmentPath], Path.GetDirectoryName(environmentPath), TimeSpan.FromMinutes(5), cancellationToken).ConfigureAwait(false);
                EnsureProcessSuccess(create, "Python virtual-environment creation");
            }
            var environmentPython = RequireExistingFile(ResolveEnvironmentPython(environmentPath), "Managed environment Python executable");
            ReportInstallProgress(progress, "Updating pip, setuptools, and wheel…");
            var packaging = await RunProcessAsync(
                environmentPython,
                ["-u", "-m", "pip", "install", "--disable-pip-version-check", "--progress-bar", "off", "--upgrade", "pip", "setuptools", "wheel"],
                environmentPath,
                TimeSpan.FromMinutes(10),
                cancellationToken, progress, "Python packaging tools").ConfigureAwait(false);
            EnsureProcessSuccess(packaging, "Managed Python packaging-tool bootstrap");
            var profile = GetPackageProfiles().FirstOrDefault(item => item.Key.Equals("core", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The PythonCore package profile is missing the required 'core' profile.");
            await InstallPackagesAsync(profile, cancellationToken, progress).ConfigureAwait(false);
            ReportInstallProgress(progress, "Registering the managed Python toolchain…");
            await EnsureManagedPythonToolchainAsync(config.DefaultWhisperModel, cancellationToken).ConfigureAwait(false);
            logger.LogInformation("LocalGPT-managed Python environment is ready; environment path and package output were omitted from logs.");
            ReportInstallProgress(progress, "Managed Python environment is ready.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(CreateManagedEnvironmentAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(CreateManagedEnvironmentAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs install package profile as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="profileKey">Profile key value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="progress">Optional reporter for installation phases and package progress.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task InstallPackageProfileAsync(string profileKey, bool userConfirmed, CancellationToken cancellationToken = default, IProgress<string>? progress = null)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            RequireConfirmation(userConfirmed, "installing Python packages");
            var profile = GetPackageProfiles().FirstOrDefault(item => item.Key.Equals(profileKey, StringComparison.OrdinalIgnoreCase))
                ?? throw new KeyNotFoundException($"Python package profile '{profileKey}' was not found.");
            if (profile.Key.Equals("vits-linux-x64", StringComparison.OrdinalIgnoreCase))
                await PinInstalledTorchAsync(profile,
                    "Install PyTorch for this machine before preparing VITS speech synthesis.",
                    progress, cancellationToken).ConfigureAwait(false);
            else if (profile.Key.Equals("image-lora", StringComparison.OrdinalIgnoreCase) ||
                profile.Key.Equals("video-lora", StringComparison.OrdinalIgnoreCase) ||
                profile.Key.Equals("whisper-lora", StringComparison.OrdinalIgnoreCase))
                await PinInstalledTorchAsync(profile,
                    "Install the PyTorch build for this machine before preparing managed media LoRA.",
                    progress, cancellationToken).ConfigureAwait(false);
            await InstallPackagesAsync(profile, cancellationToken, progress).ConfigureAwait(false);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(InstallPackageProfileAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(InstallPackageProfileAsync)} failed.");
        throw;
    }
}

    private async Task PinInstalledTorchAsync(LocalAiPackageProfile profile, string guidance, IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        try
        {
        var executable = GetManagedPythonExecutable();
        var environmentPath = ResolveEnvironmentPath(CurrentConfig());
        ReportInstallProgress(progress, "Checking the managed PyTorch installation…");
        var check = await RunProcessAsync(executable,
            ["-c", "import torch; from importlib.metadata import version; print(version('torch'))"],
            environmentPath, TimeSpan.FromMinutes(1), cancellationToken).ConfigureAwait(false);
        var version = check.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.Trim();
        if (check.ExitCode != 0 || version is null || !Regex.IsMatch(version, @"\A[0-9][A-Za-z0-9.+!_-]{0,127}\z", RegexOptions.CultureInvariant))
            throw new InvalidOperationException(guidance);
        profile.Packages.Add($"torch=={version}");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.PinInstalledTorchAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Identifies the next setup step from the current runtime status.</summary>
    private string GetRuntimeSetupGuidance(LocalAiRuntimeStatus status)
    {
        try
        {
            if (status.UseIsolatedWorker)
                return status.RestartRequired ? "Finish active jobs and restart LocalGPT before probing again." :
                    status.VirtualEnvironmentExists ? "Use Probe Python runtime to check the selected device and managed packages." :
                    "Create the managed Python environment in Install → Local AI runtimes, install PyTorch for this device and probe again.";
            if ((!status.PythonExecutableExists || !status.PythonRuntimeLibraryExists) && status.VirtualEnvironmentExists)
                return "For an existing environment, enable Run each media job in a separate process, save the policy and probe again. Otherwise configure the Python shared library.";
            if (!status.PythonExecutableExists || !status.PythonRuntimeLibraryExists)
                return "Open /install → Local AI runtimes and detect and configure a compatible Python installation. The executable and shared runtime library must both be available.";
            if (!status.VirtualEnvironmentExists)
                return "Create the managed Python environment in /install → Local AI runtimes. Install the PyTorch profile for your hardware and the package profile for your task.";
            if (!status.PythonNetAvailable)
                return "Check the LocalGPT installation for its Python.NET runtime component, then probe Python.NET again.";
            if (status.RestartRequired)
                return "Wait for active jobs to finish, then restart LocalGPT and probe Python.NET again to verify the new configuration.";
            return "Run Probe Python.NET in /install → Local AI runtimes to verify the active Python and PyTorch device before using an image, video or speech model.";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.GetRuntimeSetupGuidance failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Returns independent package profiles for this host. The VITS fallback uses the same Linux x64 target as the CPU wheels.</summary>
    /// <returns>Configured profiles in declaration order followed by supported accelerator profiles.</returns>
    public IReadOnlyList<LocalAiPackageProfile> GetPackageProfiles() {
    try
    {
        return CurrentConfig().PackageProfiles
        .Where(item => !string.IsNullOrWhiteSpace(item.Key))
        .Where(item => !item.Key.Trim().Equals("vits-linux-x64", StringComparison.OrdinalIgnoreCase) || platform.SupportsPyTorchBackend("cpu"))
        .Where(item => !acceleratorProfiles.Any(profile => profile.Key.Equals(item.Key.Trim(), StringComparison.OrdinalIgnoreCase)))
        .GroupBy(item => item.Key.Trim(), StringComparer.OrdinalIgnoreCase)
        .Select(group => group.Last())
        .Select(item => new LocalAiPackageProfile
        {
            Key = item.Key,
            DisplayName = item.DisplayName,
            Description = item.Description,
            Packages = [.. item.Packages],
            IncludesTorch = item.IncludesTorch
        }).Concat(acceleratorProfiles.Where(IsAcceleratorPlatformSupported).Select(ToPackageProfile)).ToList();
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GetPackageProfiles)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GetPackageProfiles)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs format package list as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="packages">String dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
    /// <returns>The string produced by the operation.</returns>
    public string FormatPackageList(IEnumerable<string> packages)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(packages);
            return string.Join(" · ", packages);
        }
        catch (Exception __serviceMethodException)
        {
            if (__serviceMethodException is OperationCanceledException)
                logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(FormatPackageList)} was canceled.");
            else
                logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(FormatPackageList)} failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs format capabilities as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="capabilities">Local ai capability dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
    /// <returns>The string produced by the operation.</returns>
    public string FormatCapabilities(IEnumerable<LocalAiCapability> capabilities)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(capabilities);
            var values = capabilities.Where(value => value != LocalAiCapability.Unknown).Select(value => value.ToString()).ToArray();
            return values.Length == 0 ? "unclassified" : string.Join(", ", values);
        }
        catch (Exception __serviceMethodException)
        {
            if (__serviceMethodException is OperationCanceledException)
                logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(FormatCapabilities)} was canceled.");
            else
                logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(FormatCapabilities)} failed.");
            throw;
        }
    }

    /// <summary>
    /// Retrieves installed models as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The collection produced by the operation.</returns>
    public IReadOnlyList<LocalAiModelInstallation> GetInstalledModels()
    {
        try
        {
            var modelRoot = ResolveModelRoot(CurrentConfig());
            var manifests = Path.Combine(modelRoot, ".localgpt", "manifests");
            var result = new List<LocalAiModelInstallation>();
            foreach (var file in Directory.Exists(manifests) ? Directory.EnumerateFiles(manifests, "*.json", SearchOption.TopDirectoryOnly) : Array.Empty<string>())
            {
                try
                {
                    var model = JsonSerializer.Deserialize<LocalAiModelInstallation>(File.ReadAllText(file), JsonOptions);
                    if (model is not null && !string.IsNullOrWhiteSpace(model.InstallationId) && Directory.Exists(model.LocalPath) && platform.IsSameOrDescendantPath(modelRoot, model.LocalPath))
                        result.Add(model);
                }
                catch (Exception exception)
                {
                    logger.LogWarning("Skipped an unreadable local-AI model manifest after {ExceptionType}; exception text, path and model identity were omitted from logs.", exception.GetType().Name);
                }
            }
            AddLinkedModels(modelRoot, result);
            return result.OrderByDescending(item => item.InstalledAtUtc).ToList();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.GetInstalledModels failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs install model as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="progress">Optional reporter for installation phases and package progress.</param>
    /// <returns>The local AI model installation produced by the operation.</returns>
    public async Task<LocalAiModelInstallation> InstallModelAsync(LocalAiModelInstallRequest request, bool userConfirmed, CancellationToken cancellationToken = default, IProgress<string>? progress = null)
    {
        await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
        ArgumentNullException.ThrowIfNull(request);
        RequireConfirmation(userConfirmed, "installing a Hugging Face model snapshot");
        if (string.IsNullOrWhiteSpace(request.ModelId) || request.ModelId.Length > 300)
            throw new ArgumentException("A bounded Hugging Face model id is required.", nameof(request));

        var capabilities = request.Capabilities
            .Where(value => value != LocalAiCapability.Unknown)
            .Distinct()
            .ToList();
        if (request.SnapshotOnly && (capabilities.Count > 0 || request.TrustRemoteCode))
            throw new ArgumentException("A snapshot-only install cannot enable built-in capabilities or repository code.", nameof(request));
        if (!request.SnapshotOnly && capabilities.Count == 0)
            throw new ArgumentException("Choose a built-in capability to verify, or choose a snapshot-only install for a runtime extension.", nameof(request));
        var unsupported = capabilities.Where(value => !SupportsModelCapability(value)).ToArray();
        if (unsupported.Length > 0)
            throw new NotSupportedException($"No built-in adapter for {string.Join(", ", unsupported)}. Install the snapshot only and bind it to a runtime extension in /install → Toolchains.");
        var config = CurrentConfig();
        if (request.RequiresAuthentication)
        {
            var tokenName = config.HuggingFaceTokenEnvironmentVariable?.Trim();
            if (string.IsNullOrWhiteSpace(tokenName) || string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(tokenName)))
                throw new InvalidOperationException("This gated/private model requires the configured Hugging Face token environment variable to be present in the LocalGPT process.");
        }

        var revision = string.IsNullOrWhiteSpace(request.Revision) ? "main" : request.Revision.Trim();
        if (revision.Length > 200)
            throw new ArgumentException("The Hugging Face revision is too long.", nameof(request));
        var modelRoot = ResolveModelRoot(config);
        Directory.CreateDirectory(modelRoot);
        var installationId = BuildInstallationId(request.ModelId.Trim(), revision);
        var localPath = Path.Combine(modelRoot, installationId);
        if (!platform.IsSameOrDescendantPath(modelRoot, localPath))
            throw new InvalidOperationException("Resolved model path escaped the managed model root.");
        if (Directory.Exists(localPath) || File.Exists(ManifestPath(modelRoot, installationId)) ||
            GetInstalledModels().Any(m => m.IsExternal && m.InstallationId.Equals(installationId, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("This model revision is already installed or has an existing managed path. Remove it before reinstalling.");

        var incomingRoot = Path.Combine(modelRoot, ".localgpt", "incoming");
        Directory.CreateDirectory(incomingRoot);
        var incomingPath = Path.Combine(incomingRoot, $"{installationId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(incomingPath);
        var promotedToModelRoot = false;
        try
        {
            ReportInstallProgress(progress, "Downloading the Hugging Face model snapshot…");
            var download = RunBridgeProcessAsync("hf_snapshot_download", new Dictionary<string, object?>
            {
                ["model_id"] = request.ModelId.Trim(),
                ["revision"] = revision,
                ["local_dir"] = incomingPath,
                ["token_environment_variable"] = config.HuggingFaceTokenEnvironmentVariable
            }, TimeSpan.FromHours(12), cancellationToken);
            if (progress is not null)
                await ReportSnapshotDownloadProgressAsync(download, incomingPath, progress, cancellationToken).ConfigureAwait(false);
            var result = await download.ConfigureAwait(false);
            if (!result.Succeeded)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Message) ? "Hugging Face model snapshot installation failed." : result.Message);

            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(incomingPath, localPath);
            promotedToModelRoot = true;
            // A downloaded snapshot is not yet a runnable model. Probe the real offline adapter
            // in a separate managed-Python process, then publish the manifest only after it loads.
            // Every claimed capability must be runnable, not merely the first selected one.
            // Only documented executable kinds reach this managed-Python probe.
            foreach (var capability in capabilities)
            {
                ReportInstallProgress(progress, $"Loading the downloaded weights offline to verify {capability}…");
                var loadProbe = await RunBridgeProcessAsync("model_load_probe", new Dictionary<string, object?>
                {
                    ["model_path"] = localPath,
                    ["kind"] = builtInModelAdapters[capability],
                    ["trust_remote_code"] = request.TrustRemoteCode,
                    ["device"] = config.DefaultDevice,
                    ["memory_strategy"] = config.DefaultMemoryStrategy
                }, TimeSpan.FromMinutes(30), cancellationToken).ConfigureAwait(false);
                if (!loadProbe.Succeeded ||
                    !string.Equals(loadProbe.Metadata.GetValueOrDefault("model_loaded"), "true", StringComparison.OrdinalIgnoreCase))
                {
                    var reason = loadProbe.Status == "WorkerExited"
                        ? loadProbe.Message
                        : loadProbe.Metadata.GetValueOrDefault("error_type") switch
                        {
                            "OutOfMemoryError" or "MemoryError" => "The runtime ran out of memory while loading the model. Free system memory and VRAM, or choose a smaller model.",
                            "ImportError" or "ModuleNotFoundError" => "The model requires a dependency missing from the managed Python environment. Install the package profile for this capability and check the model's documented requirements.",
                            _ => "The downloaded weights could not be loaded by the selected adapter. Check that the revision provides a complete, compatible model for this capability and that the runtime probe passes."
                        };
                    throw new LocalAiModelVerificationException($"{capability} verification failed for '{request.ModelId.Trim()}'. {reason} The model was not registered. See /install → Local AI runtimes.");
                }
            }
            var installation = new LocalAiModelInstallation
            {
                InstallationId = installationId,
                ModelId = request.ModelId.Trim(),
                Revision = revision,
                LocalPath = localPath,
                Adapter = request.SnapshotOnly ? "snapshot" : string.IsNullOrWhiteSpace(request.Adapter) ? InferAdapter(capabilities) : request.Adapter.Trim(),
                Capabilities = capabilities,
                TrustRemoteCode = request.TrustRemoteCode,
                SourceProvider = "Hugging Face Hub",
                SourceReference = request.ModelId.Trim(),
                RuntimeModelName = request.ModelId.Trim(),
                InstalledAtUtc = DateTime.UtcNow
            };
            ReportInstallProgress(progress, request.SnapshotOnly ? "Registering the downloaded model files…" : "Registering the verified model…");
            SaveManifest(modelRoot, installation);
            logger.LogInformation("Installed specialized local-AI model {InstallationId} with {CapabilityCount} capability binding(s); model identity and path were omitted from logs.", installationId, installation.Capabilities.Count);
            return installation;
        }
        catch
        {
            logger.LogError("LocalAiRuntimeService.InstallModelAsync failed.");

            if (promotedToModelRoot)
                TryDeleteDirectory(localPath);
            throw;
        }
        finally
        {
            TryDeleteDirectory(incomingPath);
        }
    }

    /// <summary>
    /// Performs install open AI whisper as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="sourceArchivePath">Source archive path value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="variant">Variant value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="progress">Optional reporter for installation phases and package progress.</param>
    /// <returns>The local AI model installation produced by the operation.</returns>
    public async Task<LocalAiModelInstallation> InstallOpenAiWhisperAsync(string sourceArchivePath, string variant, bool userConfirmed, CancellationToken cancellationToken = default, IProgress<string>? progress = null)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            RequireConfirmation(userConfirmed, "installing OpenAI Whisper from reviewed GitHub source and downloading its selected model weights");
            if (python.IsInitialized)
            {
                runtimePolicyRestartRequired = true;
                logger.LogInformation("OpenAI Whisper installation is continuing through the isolated managed-environment Python process after Python.NET initialization; LocalGPT restart will be required before the embedded runtime can use the changed packages.");
            }
            var sourceRoot = LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "Sources");
            var fullSourcePath = Path.GetFullPath(sourceArchivePath ?? string.Empty);
            if (!File.Exists(fullSourcePath) || !platform.IsSameOrDescendantPath(sourceRoot, fullSourcePath) || !Path.GetExtension(fullSourcePath).Equals(".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("OpenAI Whisper installation accepts only a reviewed source ZIP inside LocalGPT's managed LocalAiRuntime/Sources root.");
            var modelName = (variant ?? string.Empty).Trim().ToLowerInvariant();
            var supportedVariants = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "tiny", "base", "small", "medium", "large-v3", "turbo" };
            if (!supportedVariants.Contains(modelName))
                throw new ArgumentException("The selected OpenAI Whisper model variant is not in LocalGPT's reviewed catalog.", nameof(variant));

            var environmentPath = ResolveEnvironmentPath(CurrentConfig());
            var environmentPython = RequireExistingFile(ResolveEnvironmentPython(environmentPath), "Managed environment Python executable");
            var supportProfile = GetPackageProfiles().FirstOrDefault(item => item.Key.Equals("whisper-runtime", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidOperationException("The PythonCore package profile is missing the required 'whisper-runtime' profile.");
            var linuxX64 = platform.SupportsPyTorchBackend("cpu");
            if (!linuxX64)
                await InstallPackagesAsync(supportProfile, cancellationToken, progress).ConfigureAwait(false);
            ReportInstallProgress(progress, "Checking PyTorch in the managed environment…");
            var torchProbe = await RunProcessAsync(environmentPython, ["-c", "import torch; print(torch.__version__)"], environmentPath, TimeSpan.FromMinutes(3), cancellationToken).ConfigureAwait(false);
            if (torchProbe.ExitCode != 0)
                throw new InvalidOperationException("OpenAI Whisper requires PyTorch. Install the PyTorch backend appropriate for this machine from the Python capability profiles before installing Whisper.");

            // The Linux CPU wheel omits the Triton dependency required by the upstream Whisper archive.
            // Match only the reviewed CPU wheel. GPU builds manage their own compiler stack.
            if (linuxX64)
            {
                if (torchProbe.StdOut.Trim() == "2.11.0+cpu" &&
                    !supportProfile.Packages.Any(package => package.StartsWith("triton", StringComparison.OrdinalIgnoreCase)))
                    supportProfile.Packages.Add("triton==3.6.0");
                await InstallPackagesAsync(supportProfile, cancellationToken, progress).ConfigureAwait(false);
            }

            ReportInstallProgress(progress, "Installing Whisper from the reviewed source archive…");
            var sourceInstall = await RunProcessAsync(
                environmentPython,
                ["-u", "-m", "pip", "install", "--disable-pip-version-check", "--progress-bar", "off", "--no-deps", fullSourcePath],
                environmentPath,
                TimeSpan.FromMinutes(30),
                cancellationToken, progress, "Whisper source").ConfigureAwait(false);
            EnsureProcessSuccess(sourceInstall, "OpenAI Whisper source installation");

            var modelRoot = ResolveModelRoot(CurrentConfig());
            Directory.CreateDirectory(modelRoot);
            var installationId = BuildInstallationId("openai/whisper", modelName);
            var localPath = Path.Combine(modelRoot, installationId);
            if (!platform.IsSameOrDescendantPath(modelRoot, localPath))
                throw new InvalidOperationException("Resolved Whisper model path escaped the managed model root.");
            if (Directory.Exists(localPath) || File.Exists(ManifestPath(modelRoot, installationId)) ||
            GetInstalledModels().Any(m => m.IsExternal && m.InstallationId.Equals(installationId, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("This OpenAI Whisper variant is already installed or has an existing managed path. Remove it before reinstalling.");

            var incomingRoot = Path.Combine(modelRoot, ".localgpt", "incoming");
            Directory.CreateDirectory(incomingRoot);
            var incomingPath = Path.Combine(incomingRoot, $"{installationId}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(incomingPath);
            var promoted = false;
            try
            {
                ReportInstallProgress(progress, $"Downloading Whisper {modelName} weights…");
                var download = await RunBridgeProcessAsync("openai_whisper_download", new Dictionary<string, object?>
                {
                    ["model_name"] = modelName,
                    ["local_dir"] = incomingPath,
                    ["device"] = CurrentConfig().DefaultDevice
                }, TimeSpan.FromHours(12), cancellationToken).ConfigureAwait(false);
                if (!download.Succeeded)
                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(download.Message) ? "OpenAI Whisper model-weight download failed." : download.Message);
                cancellationToken.ThrowIfCancellationRequested();
                Directory.Move(incomingPath, localPath);
                promoted = true;
                var installation = new LocalAiModelInstallation
                {
                    InstallationId = installationId,
                    ModelId = $"openai/whisper:{modelName}",
                    Revision = "upstream-main",
                    LocalPath = localPath,
                    Adapter = "openai-whisper",
                    Capabilities = [LocalAiCapability.SpeechRecognition],
                    TrustRemoteCode = false,
                    SourceProvider = "GitHub + Python",
                    SourceReference = "https://github.com/openai/whisper",
                    RuntimeModelName = modelName,
                    InstalledAtUtc = DateTime.UtcNow
                };
                ReportInstallProgress(progress, "Registering Whisper and its Python toolchain…");
                SaveManifest(modelRoot, installation);
                await EnsureManagedPythonToolchainAsync(modelName, cancellationToken).ConfigureAwait(false);
                logger.LogInformation("Installed OpenAI Whisper variant through the reviewed GitHub/Python path; variant, source path and model path were omitted from logs.");
                return installation;
            }
            catch
            {
                if (promoted)
                    TryDeleteDirectory(localPath);
                throw;
            }
            finally
            {
                TryDeleteDirectory(incomingPath);
            }
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(InstallOpenAiWhisperAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(InstallOpenAiWhisperAsync)} failed; source, model identity and paths were omitted.");
        throw;
    }
}

    /// <summary>
    /// Removes model as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="installationId">Identifier of the installation to use for this operation.</param>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task RemoveModelAsync(string installationId, bool userConfirmed, CancellationToken cancellationToken = default)
    {
        await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
        RequireConfirmation(userConfirmed, "removing a managed local-AI model");
        var model = FindInstallation(installationId);
        var modelRoot = ResolveModelRoot(CurrentConfig());
        if (model.IsExternal || !platform.IsSameOrDescendantPath(modelRoot, model.LocalPath))
            throw new InvalidOperationException("The installed model path is outside the managed model root.");
        try
        {
            await python.ExecuteAsync(new LocalAiRuntimeJobRequest
            {
                Operation = "model_evict",
                Parameters = new Dictionary<string, object?> { ["model_path"] = model.LocalPath }
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            // Model removal must remain available even if Python.NET is not configured or the
            // embedded runtime cannot initialize. An active in-process pipeline may retain native
            // memory until restart, but the managed snapshot and manifest can still be removed.
            logger.LogWarning("Could not evict a model from the embedded Python cache before removal after {ExceptionType}; exception text, model identity and paths were omitted.", exception.GetType().Name);
        }
        if (Directory.Exists(model.LocalPath))
            Directory.Delete(model.LocalPath, recursive: true);
        var manifest = ManifestPath(modelRoot, model.InstallationId);
        if (File.Exists(manifest))
            File.Delete(manifest);
        logger.LogInformation("Removed managed local-AI model {InstallationId}; model identity and path were omitted from logs.", installationId);
    }

    /// <summary>
    /// Performs clear model cache as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task ClearModelCacheAsync(CancellationToken cancellationToken = default)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!python.IsInitialized)
                return;
            var result = await python.ExecuteAsync(new LocalAiRuntimeJobRequest
            {
                Operation = "cache_clear"
            }, cancellationToken).ConfigureAwait(false);
            if (!result.Succeeded)
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(result.Message) ? "The embedded model cache could not be cleared." : result.Message);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ClearModelCacheAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ClearModelCacheAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Generates image as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    public async Task<LocalAiRuntimeJobResult> GenerateImageAsync(LocalAiImageGenerationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(request);
            var model = RequireCapability(request.ModelInstallationId, LocalAiCapability.ImageGeneration);
            if (string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Length > 16000)
                throw new ArgumentException("Image prompt must contain between 1 and 16000 characters.", nameof(request));
            var config = CurrentConfig();
            var parameters = new Dictionary<string, object?>
            {
                ["model_path"] = model.LocalPath,
                ["trust_remote_code"] = model.TrustRemoteCode,
                ["cache_models"] = config.CacheModels,
                ["device"] = config.DefaultDevice,
                ["memory_strategy"] = config.DefaultMemoryStrategy,
                ["prompt"] = request.Prompt,
                ["negative_prompt"] = request.NegativePrompt,
                ["width"] = Math.Clamp(request.Width, Parameters.MinimumImageDimension, Parameters.MaximumImageDimension),
                ["height"] = Math.Clamp(request.Height, Parameters.MinimumImageDimension, Parameters.MaximumImageDimension),
                ["steps"] = Math.Clamp(request.Steps, Parameters.MinimumGenerationSteps, Parameters.MaximumGenerationSteps),
                ["guidance_scale"] = Math.Clamp(request.GuidanceScale, Parameters.MinimumGuidanceScale, Parameters.MaximumGuidanceScale),
                ["seed"] = request.Seed
            };
            LearningExchange.Stack? stack = null;
            var reviewed = request.ReviewedExchangeIds?.ToArray();
            using var layers = reviewed is null ? null : exchange?.HoldLayers(reviewed);
            if (reviewed is not null)
            {
                if (request.GraftImageLoraDeploymentId is not null || exchange is null)
                    throw new InvalidOperationException("Request the reviewed exchange weights separately.");
                stack = await exchange.ResolveAsync(model, reviewed, cancellationToken).ConfigureAwait(false);
                parameters["learning_exchange"] = stack.Parameters();
                parameters["cache_models"] = false;
            }
            var adapter = request.GraftImageLoraDeploymentId is Guid deploymentId
                ? await imageDeployments.ResolveActiveAsync(deploymentId, model, cancellationToken).ConfigureAwait(false)
                : null;
            if (adapter is not null)
            {
                parameters["graft_image_lora"] = new Dictionary<string, string>
                {
                    ["deployment_id"] = adapter.DeploymentId.ToString("N"),
                    ["adapter_path"] = adapter.AdapterPath,
                    ["adapter_sha256"] = adapter.AdapterSha256,
                    ["checkpoint_sha256"] = adapter.CheckpointSha256
                };
            }

            var result = await python.ExecuteAsync(new LocalAiRuntimeJobRequest
            {
                IsolatedPython = CurrentConfig().UseIsolatedWorker,
                ManagedWorkerExecutable = CurrentConfig().UseIsolatedWorker ? GetManagedPythonExecutable() : null,
                Operation = "image_generate",
                ModelInstallationId = model.InstallationId,
                Parameters = parameters
            }, cancellationToken).ConfigureAwait(false);
            var exchangeMismatch = stack is not null &&
                (result.Metadata.GetValueOrDefault("exchange_stack_sha256") != stack.Digest ||
                 result.Metadata.GetValueOrDefault("exchange_checkpoint_sha256") != stack.Checkpoint);
            if (result.Succeeded && (exchangeMismatch || adapter is not null &&
                (!string.Equals(result.Metadata.GetValueOrDefault("graft_adapter_sha256"), adapter.AdapterSha256, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(result.Metadata.GetValueOrDefault("graft_checkpoint_sha256"), adapter.CheckpointSha256, StringComparison.OrdinalIgnoreCase) ||
                 !string.Equals(result.Metadata.GetValueOrDefault("graft_deployment_id"), adapter.DeploymentId.ToString("N"), StringComparison.Ordinal))))
            {
                var stage = LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "Staging", result.JobId.ToString("N"));
                if (result.Metadata.GetValueOrDefault("artifactPath") is { } path && platform.IsSameOrDescendantPath(stage, path))
                    TryDeleteDirectory(stage);
                throw new InvalidOperationException("The generated image did not return the approved adapter and checkpoint identity.");
            }
            return await PublishGeneratedArtifactAsync(result, "localgpt-image.png", cancellationToken).ConfigureAwait(false);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GenerateImageAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GenerateImageAsync)} failed.");
        throw;
    }
}

    /// <inheritdoc />
    public async Task<LocalAiRuntimeJobResult> GenerateAudioAsync(LocalAiAudioGenerationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(request);
            if (string.IsNullOrWhiteSpace(request.Text) || request.Text.Length > 2000)
                throw new ArgumentException("Audio input must contain between 1 and 2000 characters.", nameof(request));

            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            var model = FindInstallation(request.ModelInstallationId);
            if (!model.Capabilities.Contains(LocalAiCapability.SpeechSynthesis) && !model.Capabilities.Contains(LocalAiCapability.AudioGeneration))
                throw new InvalidOperationException("Choose a model verified for speech synthesis or audio generation in /install → Local AI runtimes.");

            var config = CurrentConfig();
            var result = await python.ExecuteAsync(new LocalAiRuntimeJobRequest
            {
                Operation = "audio_generate",
                IsolatedPython = CurrentConfig().UseIsolatedWorker,
                ModelInstallationId = model.InstallationId,
                ManagedWorkerExecutable = GetManagedPythonExecutable(),
                Parameters = new Dictionary<string, object?>
                {
                    ["model_path"] = model.LocalPath,
                    ["trust_remote_code"] = model.TrustRemoteCode,
                    ["device"] = config.DefaultDevice,
                    ["text"] = request.Text
                }
            }, cancellationToken).ConfigureAwait(false);
            return await PublishGeneratedArtifactAsync(result, "localgpt-audio.wav", cancellationToken).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.GenerateAudioAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs edit workspace image as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    public async Task<LocalAiRuntimeJobResult> EditWorkspaceImageAsync(LocalAiImageEditRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(request);
            var model = RequireCapability(request.ModelInstallationId, LocalAiCapability.ImageEditing);
            if (string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Length > 16000)
                throw new ArgumentException("Image edit prompt must contain between 1 and 16000 characters.", nameof(request));
            var sourcePath = ResolveWorkspaceInput(request.WorkspaceName, request.RelativePath);
            var config = CurrentConfig();
            var maximumBytes = (long)Math.Clamp(config.MaximumInputMegabytes, Parameters.MinimumInputMegabytes, Parameters.MaximumInputMegabytes) * 1024 * 1024;
            EnsureInputSize(sourcePath, maximumBytes);
            var editTest = request.GraftImageEditLoraTestDeploymentId is Guid deploymentId
                ? await imageDeployments.ResolveEditTestAsync(deploymentId, model, cancellationToken).ConfigureAwait(false) : null;
            if (editTest is not null)
            {
                var instructionSha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(request.Prompt.Trim())));
                if (instructionSha != editTest.InstructionSha256 || !string.IsNullOrWhiteSpace(request.NegativePrompt))
                    throw new InvalidOperationException("Use the exact approved held-out edit instruction without a negative prompt.");
                maximumBytes = Math.Min(maximumBytes, 64L * 1024 * 1024);
                EnsureInputSize(sourcePath, maximumBytes);
            }
            var userRoot = applicationPaths?.GetLayout().UserDataRoot ?? LocalGptApplicationDataPaths.ResolveUserRoot();
            var inputDirectory = Path.Combine(userRoot, "LocalAiRuntime", "InputScratch", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(inputDirectory);
            var privateCopy = Path.Combine(inputDirectory, Path.GetFileName(sourcePath));
            try
            {
                await CopyPrivateInputAsync(sourcePath, privateCopy, cancellationToken).ConfigureAwait(false);
                var parameters = new Dictionary<string, object?>
                {
                    ["model_path"] = model.LocalPath,
                    ["adapter"] = model.Adapter,
                    ["runtime_model_name"] = model.RuntimeModelName,
                    ["trust_remote_code"] = model.TrustRemoteCode,
                    ["cache_models"] = config.CacheModels,
                    ["device"] = config.DefaultDevice,
                    ["memory_strategy"] = config.DefaultMemoryStrategy,
                    ["input_path"] = privateCopy,
                    ["maximum_input_bytes"] = maximumBytes,
                    ["maximum_image_pixels"] = Math.Clamp(config.MaximumImagePixels, Parameters.MinimumImagePixels, Parameters.MaximumImagePixels),
                    ["prompt"] = request.Prompt,
                    ["negative_prompt"] = request.NegativePrompt,
                    ["width"] = Math.Clamp(request.Width, Parameters.MinimumImageDimension, Parameters.MaximumImageDimension),
                    ["height"] = Math.Clamp(request.Height, Parameters.MinimumImageDimension, Parameters.MaximumImageDimension),
                    ["steps"] = Math.Clamp(request.Steps, Parameters.MinimumGenerationSteps, Parameters.MaximumGenerationSteps),
                    ["guidance_scale"] = Math.Clamp(request.GuidanceScale, Parameters.MinimumGuidanceScale, Parameters.MaximumGuidanceScale),
                    ["seed"] = request.Seed
                };
                if (editTest is not null)
                {
                    var editPolicy = editTest.EditPolicy!;
                    parameters["device"] = "cpu";
                    parameters["memory_strategy"] = "native";
                    parameters["prompt"] = request.Prompt.Trim();
                    parameters["width"] = parameters["height"] = editPolicy.Resolution;
                    parameters["steps"] = editPolicy.Steps;
                    parameters["guidance_scale"] = editPolicy.GuidanceScale;
                    parameters["image_guidance_scale"] = editPolicy.ImageGuidanceScale;
                    parameters["seed"] = editTest.EditSeed;
                    parameters["graft_image_edit_test"] = new Dictionary<string, object?>
                    {
                        ["deployment_id"] = editTest.DeploymentId.ToString("N"), ["adapter_path"] = editTest.AdapterPath,
                        ["adapter_sha256"] = editTest.AdapterSha256, ["checkpoint_sha256"] = editTest.CheckpointSha256,
                        ["source_sha256"] = editTest.SourceSha256, ["instruction_sha256"] = editTest.InstructionSha256,
                        ["approval_file"] = editTest.ApprovalPath, ["approval_sha256"] = editTest.ApprovalSha256,
                        ["checkpoint_files"] = editTest.CheckpointFiles!.Select(file => new { file = file.FileName, sha256 = file.Sha256 }).ToArray()
                    };
                }
                var result = await python.ExecuteAsync(new LocalAiRuntimeJobRequest
                {
                    IsolatedPython = CurrentConfig().UseIsolatedWorker,
                    ManagedWorkerExecutable = CurrentConfig().UseIsolatedWorker ? GetManagedPythonExecutable() : null,
                    Operation = "image_edit", ModelInstallationId = model.InstallationId, Parameters = parameters
                }, cancellationToken).ConfigureAwait(false);
                if (editTest is not null && result.Succeeded)
                {
                    try
                    {
                        if (result.Metadata.GetValueOrDefault("graft_edit_test_deployment_id") != editTest.DeploymentId.ToString("N")
                            || result.Metadata.GetValueOrDefault("graft_edit_test_approval_sha256") != editTest.ApprovalSha256
                            || result.Metadata.GetValueOrDefault("graft_edit_test_adapter_sha256") != editTest.AdapterSha256
                            || result.Metadata.GetValueOrDefault("graft_edit_test_checkpoint_sha256") != editTest.CheckpointSha256)
                            throw new InvalidOperationException("The produced image does not match the authorized edit test.");
                        await imageDeployments.EnsureEditApprovalUnchangedAsync(editTest, cancellationToken).ConfigureAwait(false);
                    }
                    catch
                    {
                        var staging = Path.Combine(userRoot, "LocalAiRuntime", "Staging");
                        if (result.Metadata.GetValueOrDefault("artifactPath") is { } path && platform.IsSameOrDescendantPath(staging, path)
                            && Path.GetDirectoryName(path) is { } directory && !platform.PathsEqual(staging, directory))
                            TryDeleteDirectory(directory);
                        throw;
                    }
                }
                return await PublishGeneratedArtifactAsync(result, "localgpt-image-edit.png", cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                TryDeleteDirectory(inputDirectory);
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(EditWorkspaceImageAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(EditWorkspaceImageAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Generates video as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    public async Task<LocalAiRuntimeJobResult> GenerateVideoAsync(LocalAiVideoGenerationRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(request);
            var model = RequireCapability(request.ModelInstallationId, LocalAiCapability.TextToVideo);
            if (string.IsNullOrWhiteSpace(request.Prompt) || request.Prompt.Length > 16000)
                throw new ArgumentException("Video prompt must contain between 1 and 16000 characters.", nameof(request));
            var config = CurrentConfig();
            var result = await RunVideoGenerationAsync(model, GraftVideoLoraDeploymentStore.Text,
                request.GraftVideoLoraDeploymentId, new LocalAiRuntimeJobRequest
            {
                IsolatedPython = CurrentConfig().UseIsolatedWorker,
                ManagedWorkerExecutable = CurrentConfig().UseIsolatedWorker ? GetManagedPythonExecutable() : null,
                Operation = "video_generate",
                ModelInstallationId = model.InstallationId,
                Parameters = new Dictionary<string, object?>
                {
                    ["model_path"] = model.LocalPath,
                    ["trust_remote_code"] = model.TrustRemoteCode,
                    ["cache_models"] = config.CacheModels,
                    ["device"] = config.DefaultDevice,
                    ["memory_strategy"] = config.DefaultMemoryStrategy,
                    ["prompt"] = request.Prompt,
                    ["width"] = Math.Clamp(request.Width, Parameters.MinimumImageDimension, Parameters.MaximumVideoWidth),
                    ["height"] = Math.Clamp(request.Height, Parameters.MinimumImageDimension, Parameters.MaximumVideoHeight),
                    ["frames"] = Math.Clamp(request.Frames, Parameters.MinimumVideoFrames, Parameters.MaximumVideoFrames),
                    ["steps"] = Math.Clamp(request.Steps, Parameters.MinimumGenerationSteps, Parameters.MaximumGenerationSteps),
                    ["guidance_scale"] = Math.Clamp(request.GuidanceScale, Parameters.MinimumGuidanceScale, Parameters.MaximumGuidanceScale),
                    ["fps"] = Math.Clamp(request.FramesPerSecond, Parameters.MinimumFramesPerSecond, Parameters.MaximumFramesPerSecond),
                    ["seed"] = request.Seed
                }
            }, cancellationToken).ConfigureAwait(false);
            return await PublishGeneratedArtifactAsync(result, "localgpt-video.mp4", cancellationToken).ConfigureAwait(false);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GenerateVideoAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GenerateVideoAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Generates video from workspace image as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    public async Task<LocalAiRuntimeJobResult> GenerateVideoFromWorkspaceImageAsync(LocalAiImageToVideoRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(request);
            var model = RequireCapability(request.ModelInstallationId, LocalAiCapability.ImageToVideo);
            if (request.Prompt.Length > 16000)
                throw new ArgumentException("Image-to-video prompt cannot exceed 16000 characters.", nameof(request));
            var sourcePath = ResolveWorkspaceInput(request.WorkspaceName, request.RelativePath);
            var config = CurrentConfig();
            var maximumBytes = (long)Math.Clamp(config.MaximumInputMegabytes, Parameters.MinimumInputMegabytes, Parameters.MaximumInputMegabytes) * 1024 * 1024;
            EnsureInputSize(sourcePath, maximumBytes);
            var inputDirectory = LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "InputScratch", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(inputDirectory);
            var privateCopy = Path.Combine(inputDirectory, Path.GetFileName(sourcePath));
            try
            {
                await CopyPrivateInputAsync(sourcePath, privateCopy, cancellationToken).ConfigureAwait(false);
                var result = await RunVideoGenerationAsync(model, GraftVideoLoraDeploymentStore.Image,
                request.GraftVideoLoraDeploymentId, new LocalAiRuntimeJobRequest
                {
                    IsolatedPython = CurrentConfig().UseIsolatedWorker,
                    ManagedWorkerExecutable = CurrentConfig().UseIsolatedWorker ? GetManagedPythonExecutable() : null,
                    Operation = "image_to_video",
                    ModelInstallationId = model.InstallationId,
                    Parameters = new Dictionary<string, object?>
                    {
                        ["model_path"] = model.LocalPath,
                        ["trust_remote_code"] = model.TrustRemoteCode,
                        ["cache_models"] = config.CacheModels,
                        ["device"] = config.DefaultDevice,
                    ["memory_strategy"] = config.DefaultMemoryStrategy,
                        ["input_path"] = privateCopy,
                        ["maximum_input_bytes"] = maximumBytes,
                        ["maximum_image_pixels"] = Math.Clamp(config.MaximumImagePixels, Parameters.MinimumImagePixels, Parameters.MaximumImagePixels),
                        ["prompt"] = request.Prompt,
                        ["width"] = Math.Clamp(request.Width, Parameters.MinimumImageDimension, Parameters.MaximumVideoWidth),
                        ["height"] = Math.Clamp(request.Height, Parameters.MinimumImageDimension, Parameters.MaximumVideoHeight),
                        ["frames"] = Math.Clamp(request.Frames, Parameters.MinimumVideoFrames, Parameters.MaximumVideoFrames),
                        ["steps"] = Math.Clamp(request.Steps, Parameters.MinimumGenerationSteps, Parameters.MaximumGenerationSteps),
                        ["guidance_scale"] = Math.Clamp(request.GuidanceScale, Parameters.MinimumGuidanceScale, Parameters.MaximumGuidanceScale),
                        ["fps"] = Math.Clamp(request.FramesPerSecond, Parameters.MinimumFramesPerSecond, Parameters.MaximumFramesPerSecond),
                        ["seed"] = request.Seed
                    }
                }, cancellationToken).ConfigureAwait(false);
                return await PublishGeneratedArtifactAsync(result, "localgpt-image-video.mp4", cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                TryDeleteDirectory(inputDirectory);
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GenerateVideoFromWorkspaceImageAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(GenerateVideoFromWorkspaceImageAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs transcribe workspace audio as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    public async Task<LocalAiRuntimeJobResult> TranscribeWorkspaceAudioAsync(LocalAiSpeechRecognitionRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            await EnsureRuntimePolicyLoadedAsync(cancellationToken).ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(request);
            var model = RequireCapability(request.ModelInstallationId, LocalAiCapability.SpeechRecognition);
            var sourcePath = ResolveWorkspaceInput(request.WorkspaceName, request.RelativePath);
            var config = CurrentConfig();
            var maximumBytes = (long)Math.Clamp(config.MaximumInputMegabytes, Parameters.MinimumInputMegabytes, Parameters.MaximumInputMegabytes) * 1024 * 1024;
            EnsureInputSize(sourcePath, maximumBytes);
            var language = string.IsNullOrWhiteSpace(request.Language) ? config.DefaultSpeechLanguage : request.Language;
            var task = NormalizeSpeechTask(string.IsNullOrWhiteSpace(request.Task) ? config.DefaultSpeechTask : request.Task);
            var initialPrompt = string.IsNullOrWhiteSpace(request.InitialPrompt) ? config.DefaultSpeechInitialPrompt : request.InitialPrompt;
            var device = NormalizeRuntimeDevice(string.IsNullOrWhiteSpace(request.Device) ? config.DefaultDevice : request.Device);
            if (language?.Length > 40) throw new ArgumentException("Speech language must not exceed 40 characters.", nameof(request));
            if (initialPrompt?.Length > 4000) throw new ArgumentException("Speech initial prompt must not exceed 4000 characters.", nameof(request));

            GraftWhisperLoraTestDeploymentStore.ServingTest? speechTest = null;
            if (request.GraftWhisperLoraTestDeploymentId is Guid deploymentId)
            {
                speechTest = await (whisperDeployments ?? throw new InvalidOperationException("The Whisper test store is unavailable."))
                    .ResolveActiveAsync(deploymentId, model, cancellationToken).ConfigureAwait(false);
                if ((!string.IsNullOrWhiteSpace(request.Task) && task != "transcribe") || !string.IsNullOrWhiteSpace(request.InitialPrompt)
                    || (!string.IsNullOrWhiteSpace(request.Device) && device is not ("cpu" or "auto"))
                    || (!string.IsNullOrWhiteSpace(request.Language) && !string.Equals(request.Language.Trim(), speechTest.Language, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("The approved Whisper test uses CPU transcription, its recorded language and no initial prompt.");
                task = "transcribe";
                language = speechTest.Language;
                initialPrompt = string.Empty;
                device = "cpu";
                maximumBytes = Math.Min(maximumBytes, 4L * 1024 * 1024);
                EnsureInputSize(sourcePath, maximumBytes);
            }

            var userRoot = applicationPaths?.GetLayout().UserDataRoot ?? LocalGptApplicationDataPaths.ResolveUserRoot();
            var inputDirectory = Path.Combine(userRoot, "LocalAiRuntime", "InputScratch", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(inputDirectory);
            var privateCopy = Path.Combine(inputDirectory, Path.GetFileName(sourcePath));
            try
            {
                await CopyPrivateInputAsync(sourcePath, privateCopy, cancellationToken).ConfigureAwait(false);
                var parameters = new Dictionary<string, object?>
                {
                    ["model_path"] = model.LocalPath,
                    ["adapter"] = model.Adapter,
                    ["runtime_model_name"] = model.RuntimeModelName,
                    ["trust_remote_code"] = model.TrustRemoteCode,
                    ["cache_models"] = request.CacheModel ?? config.CacheModels,
                    ["device"] = device,
                    ["input_path"] = privateCopy,
                    ["language"] = language,
                    ["task"] = task,
                    ["initial_prompt"] = initialPrompt,
                    ["maximum_input_bytes"] = maximumBytes,
                    ["maximum_audio_seconds"] = Math.Clamp(config.MaximumAudioSeconds, Parameters.MinimumAudioSeconds, Parameters.MaximumAudioSeconds),
                    ["minimum_audio_bytes_per_second"] = Math.Clamp(config.MinimumAudioBytesPerSecond, Parameters.MinimumAudioBytesPerSecond, Parameters.MaximumAudioBytesPerSecond)
                };
                if (speechTest is not null)
                {
                    parameters["graft_whisper_lora_test"] = new Dictionary<string, object>
                    {
                        ["deployment_id"] = speechTest.AttemptId.ToString("N"),
                        ["adapter_directory"] = speechTest.AdapterDirectory,
                        ["adapter_sha256"] = speechTest.AdapterSha256,
                        ["adapter_config_sha256"] = speechTest.AdapterConfigSha256,
                        ["checkpoint_sha256"] = speechTest.CheckpointSha256,
                        ["checkpoint_files"] = speechTest.CheckpointFiles.Select(file => new { file = file.FileName, sha256 = file.Sha256 }).ToArray(),
                        ["held_out_audio_sha256"] = speechTest.HeldOutAudioSha256,
                        ["language"] = speechTest.Language,
                        ["approval_file"] = speechTest.ApprovalFile,
                        ["approval_sha256"] = speechTest.ApprovalSha256
                    };
                }
                var result = await python.ExecuteAsync(new LocalAiRuntimeJobRequest
                {
                    IsolatedPython = CurrentConfig().UseIsolatedWorker,
                    ManagedWorkerExecutable = CurrentConfig().UseIsolatedWorker ? GetManagedPythonExecutable() : null,
                    Operation = "speech_recognize", ModelInstallationId = model.InstallationId, Parameters = parameters
                }, cancellationToken).ConfigureAwait(false);
                if (speechTest is not null && result.Status == "Completed")
                {
                    if (result.Metadata.GetValueOrDefault("graft_whisper_test_deployment_id") != speechTest.AttemptId.ToString("N")
                        || result.Metadata.GetValueOrDefault("graft_whisper_test_approval_sha256") != speechTest.ApprovalSha256
                        || result.Metadata.GetValueOrDefault("graft_whisper_test_adapter_sha256") != speechTest.AdapterSha256
                        || result.Metadata.GetValueOrDefault("graft_whisper_test_checkpoint_sha256") != speechTest.CheckpointSha256)
                        throw new InvalidOperationException("The Whisper result did not match the authorized test identity.");
                    await whisperDeployments!.EnsureUnchangedAsync(speechTest, cancellationToken).ConfigureAwait(false);
                    if (result.Succeeded && result.JobId != Guid.Empty && !string.IsNullOrWhiteSpace(result.Text))
                    {
                        var text = result.Text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                        result.GraftTranscript = new(result.JobId, speechTest.AttemptId, model.ModelId, model.Revision,
                            speechTest.CheckpointSha256, speechTest.AdapterSha256, speechTest.ApprovalSha256,
                            speechTest.HeldOutAudioSha256, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))), speechTest.Language);
                    }
                }
                return result;
            }
            finally
            {
                TryDeleteDirectory(inputDirectory);
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(TranscribeWorkspaceAudioAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(TranscribeWorkspaceAudioAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Resolves workspace input as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="workspaceName">Workspace name value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="relativePath">Relative path value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveWorkspaceInput(string workspaceName, string relativePath)
    {
    try
    {
            var workspace = uploads.ResolveWorkspacePath(workspaceName)
                ?? throw new DirectoryNotFoundException("The selected upload workspace does not exist.");
            var sourcePath = Path.GetFullPath(Path.Combine(workspace, relativePath ?? string.Empty));
            if (!platform.IsSameOrDescendantPath(workspace, sourcePath) || !File.Exists(sourcePath))
                throw new FileNotFoundException("The selected input file is not inside the bounded upload workspace.");
            return sourcePath;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveWorkspaceInput)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveWorkspaceInput)} failed.");
        throw;
    }
}

    /// <summary>
    /// Ensures input size as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="sourcePath">Source path value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="maximumBytes">Maximum bytes value supplied to the local AI runtime operation and used when producing its result.</param>
    private void EnsureInputSize(string sourcePath, long maximumBytes)
    {
    try
    {
            var info = new FileInfo(sourcePath);
            if (info.Length <= 0 || info.Length > maximumBytes)
                throw new InvalidOperationException("The selected input file is empty or exceeds the configured admission limit.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(EnsureInputSize)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(EnsureInputSize)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs copy private input as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="sourcePath">Source path value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="privateCopy">Private copy value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task CopyPrivateInputAsync(string sourcePath, string privateCopy, CancellationToken cancellationToken)
    {
    try
    {
            var source = File.Open(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            await using (source.ConfigureAwait(false))
            {
                var destination = File.Open(privateCopy, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                await using (destination.ConfigureAwait(false))
                    await source.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(CopyPrivateInputAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(CopyPrivateInputAsync)} failed.");
        throw;
    }
}

    private async Task ReportSnapshotDownloadProgressAsync(Task download, string incomingPath, IProgress<string> progress, CancellationToken cancellationToken)
    {
        try
        {
            long previousMebibytes = 0;
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
            try
            {
                while (!download.IsCompleted)
                {
                    var tick = timer.WaitForNextTickAsync(cancellationToken).AsTask();
                    if (await Task.WhenAny(download, tick).ConfigureAwait(false) == download ||
                        !await tick.ConfigureAwait(false))
                        return;

                    try
                    {
                        var bytes = new DirectoryInfo(incomingPath)
                            .EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint })
                            .Sum(file => file.Length);
                        var mebibytes = bytes / (1024 * 1024);
                        if (mebibytes == previousMebibytes)
                            continue;

                        ReportInstallProgress(progress, $"Downloading the Hugging Face model snapshot… {mebibytes:N0} MiB staged.");
                        previousMebibytes = mebibytes;
                    }
                    catch (IOException)
                    {
                        // The downloader may move a staged file while it is being counted.
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Progress is advisory. The bridge reports any installation failure.
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The caller awaits the bridge so it can stop before the staging directory is cleaned up.
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.ReportSnapshotDownloadProgressAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Runs a reviewed bridge operation in the managed Python environment.</summary>
    private async Task<LocalAiRuntimeJobResult> RunBridgeProcessAsync(
        string operation,
        Dictionary<string, object?> parameters,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
    try
    {
            if (!operation.Equals("hf_snapshot_download", StringComparison.Ordinal)
                && !operation.Equals("hf_weight_file", StringComparison.Ordinal)
                && !operation.Equals("model_load_probe", StringComparison.Ordinal)
                && !operation.Equals("web_extract", StringComparison.Ordinal)
                && !operation.Equals("openai_whisper_download", StringComparison.Ordinal))
                throw new InvalidOperationException("Only reviewed non-inference bridge operations may run outside the embedded Python.NET lane.");

            var environmentPath = ResolveEnvironmentPath(CurrentConfig());
            var environmentPython = RequireExistingFile(ResolveEnvironmentPython(environmentPath), "Managed environment Python executable");
            var bridgePath = Path.Combine(environment.ContentRootPath, "Runtime", "Python", "localgpt_runtime_bridge.py");
            if (!File.Exists(bridgePath))
                throw new FileNotFoundException("The packaged LocalGPT Python runtime bridge is missing.", bridgePath);

            var jobId = Guid.NewGuid();
            var scratchDirectory = LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "InstallScratch", jobId.ToString("N"));
            Directory.CreateDirectory(scratchDirectory);
            var requestPath = Path.Combine(scratchDirectory, "request.json");
            var resultPath = Path.Combine(scratchDirectory, "result.json");
            var cancelPath = Path.Combine(scratchDirectory, "cancel");
            File.WriteAllText(requestPath, JsonSerializer.Serialize(new { operation, parameters }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            using var cancellationRegistration = cancellationToken.Register(state =>
            {
                try { File.WriteAllText((string)state!, "cancel"); } catch { }
            }, cancelPath);

            try
            {
                var processResult = await RunProcessAsync(
                    environmentPython,
                    [bridgePath, requestPath, resultPath, cancelPath],
                    environmentPath,
                    timeout,
                    cancellationToken).ConfigureAwait(false);

                if (!File.Exists(resultPath))
                {
                    if (operation == "model_load_probe")
                    {
                        logger.LogWarning("Managed Python exited during model verification with code {ExitCode}; worker output omitted.", processResult.ExitCode);
                        return new LocalAiRuntimeJobResult
                        {
                            JobId = jobId,
                            Status = "WorkerExited",
                            Message = $"The managed Python worker stopped during loading (exit code {processResult.ExitCode}). Run the device probe in Local AI runtimes to verify the PyTorch backend and driver. If the probe passes, close other GPU jobs and retry with a smaller compatible model."
                        };
                    }
                    EnsureProcessSuccess(processResult, $"Local AI bridge operation '{operation}'");
                    throw new InvalidOperationException("The managed Python bridge returned without a result envelope.");
                }

                using var document = JsonDocument.Parse(File.ReadAllText(resultPath));
                var root = document.RootElement;
                var result = new LocalAiRuntimeJobResult
                {
                    JobId = jobId,
                    Succeeded = root.TryGetProperty("succeeded", out var succeeded) && succeeded.ValueKind == JsonValueKind.True,
                    Status = root.TryGetProperty("status", out var status) ? status.GetString() ?? string.Empty : string.Empty,
                    Message = root.TryGetProperty("message", out var message) ? message.GetString() ?? string.Empty : string.Empty,
                    Text = root.TryGetProperty("text", out var text) ? text.GetString() ?? string.Empty : string.Empty
                };
                if (root.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in metadata.EnumerateObject())
                        result.Metadata[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() ?? string.Empty : property.Value.ToString();
                }
                if (operation == "model_load_probe" && root.TryGetProperty("error_type", out var errorType))
                    result.Metadata["error_type"] = errorType.GetString() ?? string.Empty;
                if (processResult.ExitCode != 0 && result.Succeeded)
                    EnsureProcessSuccess(processResult, $"Local AI bridge operation '{operation}'");
                return result;
            }
            finally
            {
                TryDeleteDirectory(scratchDirectory);
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RunBridgeProcessAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RunBridgeProcessAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs install packages as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="profile">Profile value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="progress">Optional reporter for installation phases and package progress.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task InstallPackagesAsync(LocalAiPackageProfile profile, CancellationToken cancellationToken, IProgress<string>? progress = null)
    {
    try
    {
            var environmentPath = ResolveEnvironmentPath(CurrentConfig());
            var environmentPython = RequireExistingFile(ResolveEnvironmentPython(environmentPath), "Managed environment Python executable");
            var accelerator = acceleratorProfiles.FirstOrDefault(item => item.Key.Equals(profile.Key, StringComparison.OrdinalIgnoreCase));
            if (accelerator is not null)
                await ValidateAcceleratorEnvironmentAsync(accelerator, environmentPython, environmentPath, cancellationToken).ConfigureAwait(false);
            if (python.IsInitialized)
            {
                runtimePolicyRestartRequired = true;
                logger.LogInformation("Python package profile {ProfileKey} is being installed through the isolated managed-environment process after Python.NET initialization; restart is required before the embedded runtime can use the changed package set.", profile.Key);
            }
            if (profile.Packages.Count == 0)
                throw new InvalidOperationException($"Python package profile '{profile.Key}' contains no packages.");
            var arguments = new List<string> { "-u", "-m", "pip", "install", "--disable-pip-version-check", "--progress-bar", "off" };
            if (accelerator is not null)
            {
                arguments.AddRange(["--index-url", accelerator.IndexUrl, "--only-binary", ":all:"]);
                // AMD publishes the ROCm metapackage as a source archive. Keep wheel-only resolution for everything else.
                if (accelerator.SourcePackage is { } sourcePackage)
                    arguments.AddRange(["--no-binary", "rocm", sourcePackage]);
            }
            arguments.AddRange(profile.Packages.Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()));
            ReportInstallProgress(progress, $"Resolving packages for {profile.DisplayName}…");
            var result = await RunProcessAsync(environmentPython, arguments, environmentPath, TimeSpan.FromMinutes(45), cancellationToken, progress, profile.DisplayName).ConfigureAwait(false);
            EnsureProcessSuccess(result, $"Python package profile '{profile.Key}' installation");
            if (accelerator is not null)
                await VerifyAcceleratorAsync(accelerator, environmentPython, environmentPath, cancellationToken, progress).ConfigureAwait(false);
            ReportInstallProgress(progress, $"Python package profile {profile.DisplayName} is ready.");
            logger.LogInformation("Installed Python package profile {ProfileKey}; package output and environment path were omitted from logs.", profile.Key);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(InstallPackagesAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(InstallPackagesAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs probe python candidate as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="executablePath">Executable path value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="discoverySource">Discovery source value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The python runtime candidate produced by the operation.</returns>
    private async Task<PythonRuntimeCandidate?> ProbePythonCandidateAsync(string executablePath, string discoverySource, CancellationToken cancellationToken)
    {
        try
        {
            const string script = "import json,sys,sysconfig,os; print(json.dumps({'executable':sys.executable,'base_prefix':sys.base_prefix,'version':'.'.join(map(str,sys.version_info[:3])),'ldlibrary':sysconfig.get_config_var('LDLIBRARY') or '', 'libdir':sysconfig.get_config_var('LIBDIR') or ''}))";
            var result = await RunProcessAsync(executablePath, ["-c", script], Path.GetDirectoryName(executablePath), TimeSpan.FromSeconds(15), cancellationToken).ConfigureAwait(false);
            if (result.ExitCode != 0)
                return null;
            var jsonLine = result.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            if (string.IsNullOrWhiteSpace(jsonLine))
                return null;
            using var document = JsonDocument.Parse(jsonLine);
            var root = document.RootElement;
            var executable = root.GetProperty("executable").GetString() ?? executablePath;
            var home = root.GetProperty("base_prefix").GetString() ?? Path.GetDirectoryName(executable) ?? string.Empty;
            var version = root.GetProperty("version").GetString() ?? string.Empty;
            var libraryName = root.GetProperty("ldlibrary").GetString() ?? string.Empty;
            var libraryDirectory = root.GetProperty("libdir").GetString() ?? string.Empty;
            var runtime = ResolvePythonRuntimeLibrary(home, version, libraryDirectory, libraryName);
            if (!string.IsNullOrEmpty(runtime) && !platform.IsCompatiblePythonBinary(runtime))
                return null;
            return new PythonRuntimeCandidate
            {
                ExecutablePath = Path.GetFullPath(executable),
                PythonHome = Path.GetFullPath(home),
                PythonRuntimeLibrary = runtime,
                Version = version,
                DiscoverySource = discoverySource
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            logger.LogDebug("A discovered Python candidate could not be probed after {ExceptionType}; exception text and executable path were omitted from logs.", exception.GetType().Name);
            return null;
        }
    }

    /// <summary>
    /// Resolves python runtime library as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="home">Home value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="version">Version value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="libDirectory">Lib directory value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="libraryName">Library name value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolvePythonRuntimeLibrary(string home, string version, string libDirectory, string libraryName)
    {
    try
    {
            var direct = string.IsNullOrWhiteSpace(libraryName) ? string.Empty : Path.Combine(string.IsNullOrWhiteSpace(libDirectory) ? home : libDirectory, libraryName);
            if (!string.IsNullOrWhiteSpace(direct) && File.Exists(direct))
                return Path.GetFullPath(direct);
            var versionParts = version.Split('.');
            if (platform.ToolchainPlatform == ToolchainPlatformKind.Windows && versionParts.Length >= 2)
            {
                var windowsDll = Path.Combine(home, $"python{versionParts[0]}{versionParts[1]}.dll");
                if (File.Exists(windowsDll))
                    return Path.GetFullPath(windowsDll);
            }
            try
            {
                var patterns = platform.ToolchainPlatform == ToolchainPlatformKind.Windows ? new[] { "python*.dll" } : platform.ToolchainPlatform == ToolchainPlatformKind.MacOS ? new[] { "libpython*.dylib" } : new[] { "libpython*.so", "libpython*.so.*" };
                foreach (var root in new[] { home, Path.Combine(home, "lib") }.Where(Directory.Exists))
                foreach (var pattern in patterns)
                {
                    var match = Directory.EnumerateFiles(root, pattern, SearchOption.TopDirectoryOnly).OrderBy(path => path.Length).FirstOrDefault();
                    if (!string.IsNullOrWhiteSpace(match))
                        return Path.GetFullPath(match);
                }
            }
            catch { }
            return string.Empty;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolvePythonRuntimeLibrary)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolvePythonRuntimeLibrary)} failed.");
        throw;
    }
}

    /// <summary>
    /// Publishes generated artifact as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="result">Result value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="fileName">File name value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    private async Task<LocalAiRuntimeJobResult> PublishGeneratedArtifactAsync(LocalAiRuntimeJobResult result, string fileName, CancellationToken cancellationToken)
    {
    try
    {
            if (!result.Succeeded)
                return result;
            if (!result.Metadata.TryGetValue("artifactPath", out var stagedPath) || !File.Exists(stagedPath))
                throw new InvalidOperationException("The local AI runtime reported success without a staged artifact.");
            try
            {
                var artifact = await artifacts.PublishAsync(stagedPath, fileName, cancellationToken).ConfigureAwait(false);
                var publishedFile = File.OpenRead(artifact.FullPath);
                await using (publishedFile.ConfigureAwait(false))
                    result.ArtifactSha256 = Convert.ToHexString(await SHA256.HashDataAsync(publishedFile, cancellationToken).ConfigureAwait(false));
                result.ArtifactId = artifact.ArtifactId;
                result.ArtifactFileName = artifact.FileName;
                result.ArtifactUrl = artifact.DownloadUrl;
                result.ArtifactMarkdown = $"[Open generated local AI artifact]({artifact.DownloadUrl})";
                result.Metadata.Remove("artifactPath");
                return result;
            }
            finally
            {
                TryDeleteDirectory(Path.GetDirectoryName(stagedPath)!);
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(PublishGeneratedArtifactAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(PublishGeneratedArtifactAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs require capability as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="installationId">Identifier of the installation to use for this operation.</param>
    /// <param name="capability">Capability value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The local AI model installation produced by the operation.</returns>
    private LocalAiModelInstallation RequireCapability(string installationId, LocalAiCapability capability)
    {
    try
    {
            var installation = FindInstallation(installationId);
            if (!installation.Capabilities.Contains(capability))
                throw new InvalidOperationException($"The selected model installation is not bound to {capability}.");
            return installation;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RequireCapability)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RequireCapability)} failed.");
        throw;
    }
}

    /// <summary>
    /// Finds installation as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="installationId">Identifier of the installation to use for this operation.</param>
    /// <returns>The local AI model installation produced by the operation.</returns>
    private LocalAiModelInstallation FindInstallation(string installationId) {
    try
    {
        return GetInstalledModels().FirstOrDefault(item => item.InstallationId.Equals(installationId, StringComparison.OrdinalIgnoreCase))
        ?? throw new KeyNotFoundException("The selected local-AI model installation was not found.");
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(FindInstallation)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(FindInstallation)} failed.");
        throw;
    }
}

    /// <summary>
    /// Persists manifest as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="modelRoot">Model root value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="installation">Installation value supplied to the local AI runtime operation and used when producing its result.</param>
    private void SaveManifest(string modelRoot, LocalAiModelInstallation installation)
    {
    try
    {
            var manifests = Path.Combine(modelRoot, ".localgpt", "manifests");
            Directory.CreateDirectory(manifests);
            var path = ManifestPath(modelRoot, installation.InstallationId);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(installation, JsonOptions));
            File.Move(temporary, path, overwrite: true);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(SaveManifest)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(SaveManifest)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs manifest path as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="modelRoot">Model root value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="installationId">Identifier of the installation to use for this operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ManifestPath(string modelRoot, string installationId) {
    try
    {
        return Path.Combine(modelRoot, ".localgpt", "manifests", installationId + ".json");
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ManifestPath)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ManifestPath)} failed.");
        throw;
    }
}

    /// <summary>
    /// Builds installation identifier as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="modelId">Identifier of the model to use for this operation.</param>
    /// <param name="revision">Revision value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildInstallationId(string modelId, string revision)
    {
    try
    {
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(modelId + "\n" + revision));
            return Convert.ToHexString(hash)[..20].ToLowerInvariant();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(BuildInstallationId)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(BuildInstallationId)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs infer adapter as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="capabilities">Local ai capability dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
    /// <returns>The string produced by the operation.</returns>
    private string InferAdapter(IReadOnlyCollection<LocalAiCapability> capabilities)
    {
    try
    {
            if (capabilities.Contains(LocalAiCapability.ImageGeneration)) return "diffusers-image";
            if (capabilities.Contains(LocalAiCapability.TextToVideo)) return "diffusers-video";
            if (capabilities.Contains(LocalAiCapability.SpeechRecognition)) return "transformers-asr";
            if (capabilities.Contains(LocalAiCapability.SpeechSynthesis) || capabilities.Contains(LocalAiCapability.AudioGeneration)) return "transformers-audio";
            return "specialized-python";
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(InferAdapter)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(InferAdapter)} failed.");
        throw;
    }
}

    /// <summary>
    /// Parses python version as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The version produced by the operation.</returns>
    private Version ParsePythonVersion(string value) {
    try
    {
        return Version.TryParse(value, out var parsed) ? parsed : new Version(0, 0);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ParsePythonVersion)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ParsePythonVersion)} failed.");
        throw;
    }
}

    /// <summary>
    /// Builds runtime configuration as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="config">Config value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The local AI runtime configuration produced by the operation.</returns>
    private LocalAiRuntimeConfiguration BuildRuntimeConfiguration(PythonCoreOptions config)
    {
        try
        {
            return new LocalAiRuntimeConfiguration
            {
                UseIsolatedWorker = config.UseIsolatedWorker,
                DefaultDevice = NormalizeRuntimeDevice(config.DefaultDevice),
                DefaultMemoryStrategy = NormalizeMemoryStrategy(config.DefaultMemoryStrategy),
                MaxParallelProcessJobs = Math.Clamp(config.MaxParallelProcessJobs, 1, 16),
                DefaultWhisperModel = NormalizeWhisperVariant(config.DefaultWhisperModel),
                DefaultSpeechLanguage = config.DefaultSpeechLanguage ?? string.Empty,
                DefaultSpeechTask = NormalizeSpeechTask(config.DefaultSpeechTask),
                DefaultSpeechInitialPrompt = config.DefaultSpeechInitialPrompt ?? string.Empty,
                QueueCapacity = Math.Clamp(config.QueueCapacity, Parameters.MinimumQueueCapacity, Parameters.MaximumQueueCapacity),
                MaximumInputMegabytes = Math.Clamp(config.MaximumInputMegabytes, Parameters.MinimumInputMegabytes, Parameters.MaximumInputMegabytes),
                MaximumImagePixels = Math.Clamp(config.MaximumImagePixels, Parameters.MinimumImagePixels, Parameters.MaximumImagePixels),
                MaximumAudioSeconds = Math.Clamp(config.MaximumAudioSeconds, Parameters.MinimumAudioSeconds, Parameters.MaximumAudioSeconds),
                MinimumAudioBytesPerSecond = Math.Clamp(config.MinimumAudioBytesPerSecond, Parameters.MinimumAudioBytesPerSecond, Parameters.MaximumAudioBytesPerSecond),
                CacheModels = config.CacheModels,
                InterpreterInitialized = python.IsInitialized,
                QueueLength = python.QueueLength,
                RestartRequired = python.RestartRequired || runtimePolicyRestartRequired,
                RestartReason = python.RestartRequired
                    ? "Python executable/runtime binding changed after interpreter initialization."
                    : runtimePolicyRestartRequired
                        ? "Queue capacity is created with the embedded runtime coordinator and will apply after restart."
                        : string.Empty
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Building the LocalGPT local-AI runtime configuration failed; runtime paths and environment values were omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Normalizes memory strategy as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeMemoryStrategy(string? value)
    {
        try
        {
            var strategy = (value ?? "native").Trim().ToLowerInvariant();
            if (strategy is not ("native" or "model_cpu_offload" or "sequential_cpu_offload" or "balanced"))
                throw new ArgumentException("Memory strategy must be native, model_cpu_offload, sequential_cpu_offload or balanced.");
            return strategy;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Validating the diffusion memory strategy failed; requested value omitted.");
            throw;
        }
    }

    /// <summary>
    /// Normalizes runtime device as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeRuntimeDevice(string? value)
    {
        try
        {
            var normalized = (value ?? "auto").Trim().ToLowerInvariant();
            if (normalized is "auto" or "cpu" or "cuda" or "xpu" or "mps")
                return normalized;
            if (normalized.Split(':') is ["cuda" or "xpu", var indexText]
                && int.TryParse(indexText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index)
                && index is >= 0 and < 32)
                return $"{normalized[..normalized.IndexOf(':')]}:{index}";
            throw new ArgumentException("Device must be auto, cpu, cuda, cuda:N, xpu, xpu:N or mps.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Normalizing the LocalGPT local-AI runtime device failed; the supplied value was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Normalizes speech task as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeSpeechTask(string? value)
    {
        try
        {
            var normalized = (value ?? "transcribe").Trim().ToLowerInvariant();
            return normalized is "transcribe" or "translate" ? normalized : throw new ArgumentException("Speech task must be transcribe or translate.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Normalizing the LocalGPT speech task failed; the supplied value was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Normalizes whisper variant as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeWhisperVariant(string? value)
    {
        try
        {
            var normalized = (value ?? "base").Trim().ToLowerInvariant();
            return normalized is "tiny" or "base" or "small" or "medium" or "large-v3" or "turbo"
                ? normalized
                : throw new ArgumentException("Whisper model must be tiny, base, small, medium, large-v3 or turbo.");
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Normalizing the LocalGPT Whisper model variant failed; the supplied value was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Ensures runtime policy loaded as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task EnsureRuntimePolicyLoadedAsync(CancellationToken cancellationToken)
    {
        var lockTaken = false;
        try
        {
            if (runtimePolicyLoaded)
                return;
            await runtimePolicyLoadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            lockTaken = true;
            if (runtimePolicyLoaded)
                return;

            var profile = await toolchainProfiles.GetProfileAsync(RuntimePolicyProfileKey, cancellationToken).ConfigureAwait(false);
            if (profile is not null && !string.IsNullOrWhiteSpace(profile.ConfigurationJson))
            {
                var persisted = JsonSerializer.Deserialize<LocalAiRuntimeConfigurationChangeRequest>(profile.ConfigurationJson, JsonOptions);
                if (persisted is not null)
                {
                    var config = ClonePythonCore(configuredOverride ?? options.CurrentValue.PythonCore ?? new PythonCoreOptions());
                    config.UseIsolatedWorker = persisted.UseIsolatedWorker;
                    config.DefaultDevice = NormalizeRuntimeDevice(persisted.DefaultDevice);
                    config.DefaultMemoryStrategy = NormalizeMemoryStrategy(persisted.DefaultMemoryStrategy);
                    config.MaxParallelProcessJobs = Math.Clamp(persisted.MaxParallelProcessJobs, 1, 16);
                    config.DefaultWhisperModel = NormalizeWhisperVariant(persisted.DefaultWhisperModel);
                    config.DefaultSpeechLanguage = (persisted.DefaultSpeechLanguage ?? string.Empty).Trim();
                    config.DefaultSpeechTask = NormalizeSpeechTask(persisted.DefaultSpeechTask);
                    config.DefaultSpeechInitialPrompt = persisted.DefaultSpeechInitialPrompt ?? string.Empty;
                    config.QueueCapacity = Math.Clamp(persisted.QueueCapacity, Parameters.MinimumQueueCapacity, Parameters.MaximumQueueCapacity);
                    config.MaximumInputMegabytes = Math.Clamp(persisted.MaximumInputMegabytes, Parameters.MinimumInputMegabytes, Parameters.MaximumInputMegabytes);
                    config.MaximumImagePixels = Math.Clamp(persisted.MaximumImagePixels, Parameters.MinimumImagePixels, Parameters.MaximumImagePixels);
                    config.MaximumAudioSeconds = Math.Clamp(persisted.MaximumAudioSeconds, Parameters.MinimumAudioSeconds, Parameters.MaximumAudioSeconds);
                    config.MinimumAudioBytesPerSecond = Math.Clamp(persisted.MinimumAudioBytesPerSecond, Parameters.MinimumAudioBytesPerSecond, Parameters.MaximumAudioBytesPerSecond);
                    config.CacheModels = persisted.CacheModels;
                    configuredOverride = config;
                }
            }
            runtimePolicyLoaded = true;
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Loading the database-backed LocalGPT local-AI runtime policy was cancelled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Loading the database-backed LocalGPT local-AI runtime policy failed; configuration content was omitted from logs.");
            throw;
        }
        finally
        {
            if (lockTaken)
                runtimePolicyLoadGate.Release();
        }
    }

    /// <summary>
    /// Performs current config as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The python core options produced by the operation.</returns>
    private PythonCoreOptions CurrentConfig() {
    try
    {
        return configuredOverride ?? options.CurrentValue.PythonCore ?? new PythonCoreOptions();
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(CurrentConfig)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(CurrentConfig)} failed.");
        throw;
    }
}
    /// <summary>
    /// Resolves environment path as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="config">Config value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveEnvironmentPath(PythonCoreOptions config) {
    try
    {
        return string.IsNullOrWhiteSpace(config.VirtualEnvironmentPath) ? LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "PythonEnv") : Path.GetFullPath(config.VirtualEnvironmentPath);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveEnvironmentPath)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveEnvironmentPath)} failed.");
        throw;
    }
}
    /// <summary>
    /// Resolves model root as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="config">Config value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveModelRoot(PythonCoreOptions config) {
    try
    {
        return string.IsNullOrWhiteSpace(config.ModelRoot) ? LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "Models") : Path.GetFullPath(config.ModelRoot);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveModelRoot)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveModelRoot)} failed.");
        throw;
    }
}
    /// <summary>
    /// Resolves artifact root as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="config">Config value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveArtifactRoot(PythonCoreOptions config) {
    try
    {
        return string.IsNullOrWhiteSpace(config.ArtifactRoot) ? LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime", "Artifacts") : Path.GetFullPath(config.ArtifactRoot);
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveArtifactRoot)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveArtifactRoot)} failed.");
        throw;
    }
}

    /// <summary>
    /// Resolves environment python as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="environmentPath">Environment path value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveEnvironmentPython(string environmentPath) {
    try
    {
        return platform.ToolchainPlatform == ToolchainPlatformKind.Windows ? Path.Combine(environmentPath, "Scripts", "python.exe") : Path.Combine(environmentPath, "bin", "python");
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveEnvironmentPython)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ResolveEnvironmentPython)} failed.");
        throw;
    }
}

    /// <inheritdoc />
    public string GetManagedPythonExecutable()
    {
        try
        {
            var environmentPath = ResolveEnvironmentPath(CurrentConfig());
            var executable = ResolveEnvironmentPython(environmentPath);
            executable = RequireExistingFile(executable, "Managed environment Python executable. Create the environment in Install → Toolchains");
            if (!platform.IsCompatiblePythonBinary(executable))
                throw new InvalidOperationException("Recreate the managed Python environment with an arm64 or universal interpreter on Apple silicon.");
            return executable;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.GetManagedPythonExecutable failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }


    /// <summary>
    /// Performs require existing file as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="path">Path value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="label">Label value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string RequireExistingFile(string? path, string label)
    {
    try
    {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new InvalidOperationException($"{label} is not configured or no longer exists.");
            return Path.GetFullPath(path);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RequireExistingFile)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RequireExistingFile)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs require confirmation as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="userConfirmed">Value indicating whether user confirmed should apply to this operation.</param>
    /// <param name="operation">Operation value supplied to the local AI runtime operation and used when producing its result.</param>
    private void RequireConfirmation(bool userConfirmed, string operation)
    {
    try
    {
            if (!userConfirmed)
                throw new InvalidOperationException($"Explicit human confirmation is required before {operation}.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RequireConfirmation)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RequireConfirmation)} failed.");
        throw;
    }
}

    /// <summary>
    /// Ensures process success as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="result">Result value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="operation">Operation value supplied to the local AI runtime operation and used when producing its result.</param>
    private void EnsureProcessSuccess(ProcessResult result, string operation)
    {
    try
    {
            if (result.ExitCode == 0)
                return;
            var diagnosticOutput = string.IsNullOrWhiteSpace(result.StdErr) ? result.StdOut : result.StdErr;
            var tail = string.Join(' ', diagnosticOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).TakeLast(4));
            if (tail.Length > 600) tail = tail[^600..];
            throw new InvalidOperationException($"{operation} failed with exit code {result.ExitCode}. {tail}".Trim());
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(EnsureProcessSuccess)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(EnsureProcessSuccess)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs run process as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="executable">Executable value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="arguments">String dependency used by the local AI runtime workflow to provide the corresponding application capability.</param>
    /// <param name="workingDirectory">Working directory value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="timeout">Timeout value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <param name="progress">Optional reporter for installation phases and package progress.</param>
    /// <param name="packageOperation">Display name used for package progress. Null disables package progress reporting.</param>
    /// <returns>The process result produced by the operation.</returns>
    private async Task<ProcessResult> RunProcessAsync(string executable, IEnumerable<string> arguments, string? workingDirectory, TimeSpan timeout, CancellationToken cancellationToken, IProgress<string>? progress = null, string? packageOperation = null)
    {
    try
    {
            if (!platform.IsCompatiblePythonBinary(executable))
                throw new InvalidOperationException("Select an arm64 or universal Python interpreter and recreate the managed environment on Apple silicon.");
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = executable,
                    WorkingDirectory = string.IsNullOrWhiteSpace(workingDirectory) || !Directory.Exists(workingDirectory) ? Environment.CurrentDirectory : workingDirectory,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            foreach (var argument in arguments)
                process.StartInfo.ArgumentList.Add(argument);
            if (!process.Start())
                throw new InvalidOperationException("The reviewed Python process could not be started.");
            var stdoutTask = packageOperation is null
                ? process.StandardOutput.ReadToEndAsync(cancellationToken)
                : ReadPackageOutputAsync(process.StandardOutput, packageOperation, progress, cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutSource.CancelAfter(timeout);
            try
            {
                await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                throw;
            }
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            return new ProcessResult(process.ExitCode, TrimOutput(stdout), TrimOutput(stderr));
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RunProcessAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(RunProcessAsync)} failed.");
        throw;
    }
}

    private async Task<string> ReadPackageOutputAsync(StreamReader output, string operation, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        try
        {
            var text = new StringBuilder();
            string? previousPhase = null;
            while (await output.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
            {
                text.AppendLine(line);
                var phase = line.TrimStart();
                var status = phase switch
                {
                    _ when phase.StartsWith("Downloading ", StringComparison.Ordinal) => "Downloading packages",
                    _ when phase.StartsWith("Building wheel for ", StringComparison.Ordinal) => "Building packages",
                    _ when phase.StartsWith("Installing collected packages", StringComparison.Ordinal) => "Installing packages",
                    _ => null
                };
                if (status is not null && status != previousPhase)
                {
                    ReportInstallProgress(progress, $"{status} for {operation}…");
                    previousPhase = status;
                }
            }
            return text.ToString();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LocalAiRuntimeService.ReadPackageOutputAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs trim output as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string TrimOutput(string value) {
    try
    {
        return value.Length <= 20000 ? value : value[^20000..];
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(TrimOutput)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(TrimOutput)} failed.");
        throw;
    }
}
    /// <summary>
    /// Attempts to delete directory as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="path">Path value supplied to the local AI runtime operation and used when producing its result.</param>
    private void TryDeleteDirectory(string path) {
    try
    {
     try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { } 
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(TryDeleteDirectory)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(TryDeleteDirectory)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs clone configuration as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="source">Source value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The local GPT configuration root produced by the operation.</returns>
    private LocalGptConfigurationRoot CloneConfiguration(LocalGptConfigurationRoot source) {
    try
    {
        return JsonSerializer.Deserialize<LocalGptConfigurationRoot>(JsonSerializer.Serialize(source)) ?? new LocalGptConfigurationRoot();
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(CloneConfiguration)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(CloneConfiguration)} failed.");
        throw;
    }
}
    /// <summary>
    /// Performs clone python core as part of the local AI runtime service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="source">Source value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <returns>The python core options produced by the operation.</returns>
    private PythonCoreOptions ClonePythonCore(PythonCoreOptions source) {
    try
    {
        return JsonSerializer.Deserialize<PythonCoreOptions>(JsonSerializer.Serialize(source)) ?? new PythonCoreOptions();
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ClonePythonCore)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(LocalAiRuntimeService)}.{nameof(ClonePythonCore)} failed.");
        throw;
    }
}
    /// <summary>
    /// Represents the outcome of process, carrying the data and status produced by the corresponding application operation.
    /// </summary>
    /// <param name="ExitCode">Exit code value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="StdOut">Std out value supplied to the local AI runtime operation and used when producing its result.</param>
    /// <param name="StdErr">Std err value supplied to the local AI runtime operation and used when producing its result.</param>
    private sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);
}
