using LocalGPT.BusinessObjects;
using LocalGptConfigurationRoot = LocalGPT.BusinessObjects.ConfigurationRoot;
using LocalGPT.Interfaces;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services;

/// <summary>
/// Owns the single embedded Python.NET interpreter and exposes it through a bounded asynchronous queue.
/// The caller supplies fixed operation keys and structured data, never Python source.
/// </summary>
public sealed class PythonNetRuntimeCoordinator : IPythonNetRuntimeCoordinator, IAsyncDisposable
{
    /// <summary>
    /// Stores the in-memory allowed operations collection maintained internally by <see cref="PythonNetRuntimeCoordinator"/> for its current workflow state.
    /// </summary>
    private readonly HashSet<string> AllowedOperations = new(StringComparer.Ordinal)
    {
        "runtime_probe",
        "hf_snapshot_download",
        "image_generate",
        "image_edit",
        "video_generate",
        "image_to_video",
        "speech_recognize",
        "audio_generate",
        "model_evict",
        "cache_clear"
    };

    /// <summary>
    /// Stores the options monitor dependency used by <see cref="PythonNetRuntimeCoordinator"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IOptionsMonitor<LocalGptConfigurationRoot> options;
    /// <summary>
    /// Stores the web host environment dependency used by <see cref="PythonNetRuntimeCoordinator"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly IWebHostEnvironment environment;
    private readonly IPlatformRuntimeService platform;
    /// <summary>
    /// Stores the logger used by <see cref="PythonNetRuntimeCoordinator"/> to record operational diagnostics without coupling callers to logging details.
    /// </summary>
    private readonly ILogger<PythonNetRuntimeCoordinator> logger;
    /// <summary>
    /// Stores the internal queue state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Channel<QueuedJob> queue;
    /// <summary>
    /// Stores the cancellation source used by <see cref="PythonNetRuntimeCoordinator"/> to stop its current background or asynchronous operation.
    /// </summary>
    private readonly CancellationTokenSource shutdown = new();
    /// <summary>
    /// Stores the internal worker state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private readonly Task worker;
    /// <summary>
    /// Stores the internal python assembly state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private Assembly? pythonAssembly;
    /// <summary>
    /// Stores the internal python engine type state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private Type? pythonEngineType;
    /// <summary>
    /// Stores the internal py type state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private Type? pyType;
    /// <summary>
    /// Stores the internal initialized fingerprint state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private string initializedFingerprint = string.Empty;
    /// <summary>
    /// Stores the internal initialized state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private volatile bool initialized;
    // Set on the serialized queue after macOS rejects loading the configured library.
    private bool useMacManagedWorker;
    /// <summary>
    /// Stores the internal restart required state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private volatile bool restartRequired;
    /// <summary>
    /// Stores the internal bridge module loaded state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private bool bridgeModuleLoaded;
    /// <summary>
    /// Stores the internal queue length state used by <see cref="PythonNetRuntimeCoordinator"/> while executing its surrounding workflow.
    /// </summary>
    private int queueLength;
    private readonly string runtimeDirectory;

    /// <summary>
    /// Initializes a new <see cref="PythonNetRuntimeCoordinator"/> instance and captures the dependencies or initial state required by its python net runtime workflow.
    /// </summary>
    /// <param name="options">Options containing the caller-supplied values that control this operation.</param>
    /// <param name="environment">Web host environment dependency used by the python net runtime workflow to provide the corresponding application capability.</param>
    /// <param name="runtimePolicy">Local gpt runtime policy data service dependency used by the python net runtime workflow to provide the corresponding application capability.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="platform">Checks the native CPython architecture before loading it.</param>
    /// <param name="applicationPaths">Supplies the owned user-data root for private Python runtime files.</param>
    public PythonNetRuntimeCoordinator(
        IOptionsMonitor<LocalGptConfigurationRoot> options,
        IWebHostEnvironment environment,
        IPlatformRuntimeService platform,
        ILocalGptRuntimePolicyDataService runtimePolicy,
        ILogger<PythonNetRuntimeCoordinator> logger, ILocalGptApplicationPathService? applicationPaths = null)
    {
        this.options = options;
        this.environment = environment;
        this.platform = platform;
        this.logger = logger;
        runtimeDirectory = applicationPaths is null ? LocalGptApplicationDataPaths.ResolveUserPath("LocalAiRuntime")
            : Path.Combine(applicationPaths.GetLayout().UserDataRoot, "LocalAiRuntime");
        var parameters = runtimePolicy.GetJson<PythonNetRuntimeParameters>("PythonNetRuntimeParametersJson");
        var capacity = Math.Clamp(options.CurrentValue.PythonCore?.QueueCapacity ?? parameters.DefaultQueueCapacity, parameters.MinimumQueueCapacity, parameters.MaximumQueueCapacity);
        queue = Channel.CreateBounded<QueuedJob>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });

        // No Local-AI job can exist before this singleton is constructed. Anything left in
        // these ephemeral roots therefore belongs to a previous crashed/stopped process.
        // Remove it before accepting new work so request JSON and private media copies do
        // not become accidental long-lived storage. Published artifacts are not touched.
        TryDeleteDirectory(Path.Combine(runtimeDirectory, "Scratch"));
        TryDeleteDirectory(Path.Combine(runtimeDirectory, "Staging"));
        TryDeleteDirectory(Path.Combine(runtimeDirectory, "InputScratch"));
        TryDeleteDirectory(Path.Combine(runtimeDirectory, "InstallScratch"));
        var configuredModelRoot = options.CurrentValue.PythonCore?.ModelRoot;
        var modelRoot = string.IsNullOrWhiteSpace(configuredModelRoot)
            ? Path.Combine(runtimeDirectory, "Models")
            : Path.GetFullPath(configuredModelRoot);
        TryDeleteDirectory(Path.Combine(modelRoot, ".localgpt", "incoming"));

        worker = Task.Run(() => WorkerAsync(shutdown.Token));
    }

    /// <summary>
    /// Gets a value indicating whether initialized applies to the python net runtime state.
    /// </summary>
    /// <value>The is initialized value exposed by <see cref="PythonNetRuntimeCoordinator"/>.</value>
    public bool IsInitialized => initialized;
    /// <summary>
    /// Gets a value indicating whether restart required applies to the python net runtime state.
    /// </summary>
    /// <value>The restart required value exposed by <see cref="PythonNetRuntimeCoordinator"/>.</value>
    public bool RestartRequired => restartRequired;
    /// <summary>
    /// Gets the queue length that quantifies the associated python net runtime data.
    /// </summary>
    /// <value>The queue length value exposed by <see cref="PythonNetRuntimeCoordinator"/>.</value>
    public int QueueLength => Volatile.Read(ref queueLength);

    /// <summary>
    /// Performs execute for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    public async Task<LocalAiRuntimeJobResult> ExecuteAsync(LocalAiRuntimeJobRequest request, CancellationToken cancellationToken = default)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(request);
            if (!AllowedOperations.Contains(request.Operation))
                throw new InvalidOperationException($"LocalGPT Python operation '{request.Operation}' is not registered.");

            var item = new QueuedJob(request, cancellationToken);
            var written = false;
            Interlocked.Increment(ref queueLength);
            try
            {
                await queue.Writer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
                written = true;
                return await item.Completion.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Once written, the single reader owns the queue-length decrement even if the caller
                // cancels while waiting for completion. This avoids a cancelled waiter racing the worker
                // into a negative queue count.
                if (!written)
                    Interlocked.Decrement(ref queueLength);
                throw;
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ExecuteAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ExecuteAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs worker for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task WorkerAsync(CancellationToken cancellationToken)
    {
        try
        {
            try
            {
                await foreach (var item in queue.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
                {
                    Interlocked.Decrement(ref queueLength);
                    if (item.CancellationToken.IsCancellationRequested)
                    {
                        item.Completion.TrySetCanceled(item.CancellationToken);
                        continue;
                    }
                    try
                    {
                        using var linkedCancellation = CancellationTokenSource.CreateLinkedTokenSource(item.CancellationToken, cancellationToken);
                        var result = await Task.Run(() => ExecuteOneAsync(item.Request, linkedCancellation.Token), CancellationToken.None).ConfigureAwait(false);
                        item.Completion.TrySetResult(result);
                    }
                    catch (OperationCanceledException exception)
                    {
                        var cancelledToken = exception.CancellationToken.IsCancellationRequested
                            ? exception.CancellationToken
                            : item.CancellationToken.IsCancellationRequested ? item.CancellationToken : cancellationToken;
                        item.Completion.TrySetCanceled(cancelledToken);
                    }
                    catch (Exception exception)
                    {
                        logger.LogError("Embedded Python job {Operation} failed with {ExceptionType}; prompts, model content, exception text, runtime paths and media were omitted from logs.", item.Request.Operation, exception.GetType().Name);
                        item.Completion.TrySetResult(new LocalAiRuntimeJobResult
                        {
                            JobId = Guid.NewGuid(),
                            Succeeded = false,
                            Status = "Failed",
                            Message = "The embedded Python job failed. Review LocalGPT logs for the exception type."
                        });
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
            }
            finally
            {
                while (queue.Reader.TryRead(out var pending))
                {
                    Interlocked.Decrement(ref queueLength);
                    pending.Completion.TrySetCanceled(cancellationToken);
                }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PythonNetRuntimeCoordinator.WorkerAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Executes one for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    private async Task<LocalAiRuntimeJobResult> ExecuteOneAsync(LocalAiRuntimeJobRequest request, CancellationToken cancellationToken)
    {
    try
    {
            cancellationToken.ThrowIfCancellationRequested();
            var jobId = Guid.NewGuid();
            var scratchRoot = Path.Combine(runtimeDirectory, "Scratch");
            var stagingRoot = Path.Combine(runtimeDirectory, "Staging");
            Directory.CreateDirectory(scratchRoot);
            Directory.CreateDirectory(stagingRoot);
            var jobDirectory = Path.Combine(scratchRoot, jobId.ToString("N"));
            Directory.CreateDirectory(jobDirectory);
            var requestPath = Path.Combine(jobDirectory, "request.json");
            var resultPath = Path.Combine(jobDirectory, "result.json");
            var cancelPath = Path.Combine(jobDirectory, "cancel");
            var parameters = new Dictionary<string, object?>(request.Parameters, StringComparer.OrdinalIgnoreCase);
            if (request.Operation.Equals("image_generate", StringComparison.Ordinal) || request.Operation.Equals("image_edit", StringComparison.Ordinal))
                parameters["output_path"] = Path.Combine(jobDirectory, "generated.png");
            else if (request.Operation.Equals("video_generate", StringComparison.Ordinal) || request.Operation.Equals("image_to_video", StringComparison.Ordinal))
                parameters["output_path"] = Path.Combine(jobDirectory, "generated.mp4");
            else if (request.Operation.Equals("audio_generate", StringComparison.Ordinal))
                parameters["output_path"] = Path.Combine(jobDirectory, "generated.wav");

            var envelope = new { operation = request.Operation, parameters };
            File.WriteAllText(requestPath, JsonSerializer.Serialize(envelope, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            using var cancellationRegistration = cancellationToken.Register(state =>
            {
                try { File.WriteAllText((string)state!, "cancel"); } catch { }
            }, cancelPath);

            try
            {
                var executable = request.ManagedWorkerExecutable;
                if (request.IsolatedPython && executable == null)
                    throw new InvalidOperationException("The selected isolated worker needs a managed Python environment.");
                if (executable is null && !useMacManagedWorker)
                    EnsureInitialized();

                var macManagedWorker = executable is null && useMacManagedWorker;
                if (macManagedWorker)
                {
                    var managedEnvironment = options.CurrentValue.PythonCore?.VirtualEnvironmentPath;
                    var candidate = string.IsNullOrWhiteSpace(managedEnvironment) ? null
                        : Path.GetFullPath(Path.Combine(managedEnvironment, "bin", "python"));
                    if (candidate is null || !File.Exists(candidate) || !platform.IsCompatiblePythonBinary(candidate))
                        return new LocalAiRuntimeJobResult
                        {
                            JobId = jobId,
                            Status = "RuntimeUnavailable",
                            Message = "The isolated Python worker is unavailable. Create a compatible managed Python environment in Install → Toolchains and probe the runtime again."
                        };
                    executable = candidate;
                }

                if (executable is not null)
                {
                    var exitCode = await RunManagedWorkerAsync(executable, requestPath, resultPath, cancelPath, cancellationToken, macManagedWorker || request.IsolatedPython).ConfigureAwait(false);
                    if (!File.Exists(resultPath))
                    {
                        logger.LogWarning("Managed Python inference worker exited with code {ExitCode} without a result.", exitCode);
                        return new LocalAiRuntimeJobResult
                        {
                            JobId = jobId,
                            Status = "WorkerExited",
                            Message = $"The managed Python worker stopped (exit code {exitCode}). In /install, open Local AI runtimes and run the device probe. If it passes, release GPU memory or select another verified model."
                        };
                    }
                }
                else
                {
                    using var gil = AcquireGil();
                    ExecuteBridge(requestPath, resultPath, cancelPath);
                }
                cancellationToken.ThrowIfCancellationRequested();
                var result = ReadResult(jobId, resultPath);
                if (macManagedWorker || request.IsolatedPython)
                    result.Metadata["executionMode"] = "managed-python-process";
                if (!result.Succeeded && result.Message is { } message &&
                    (message.Contains("out of memory", StringComparison.OrdinalIgnoreCase) ||
                     message.Contains("CUDA_ERROR_OUT_OF_MEMORY", StringComparison.OrdinalIgnoreCase)))
                {
                    result.Status = "DeviceMemoryLimit";
                    result.Message = "Device memory exhausted. Reduce the image size or video frame count, close other models, then review the device and memory strategy in Install → Local AI runtimes.";
                }
                if (result.Status.Equals("Cancelled", StringComparison.OrdinalIgnoreCase))
                    throw new OperationCanceledException("The Python job was cancelled.", cancellationToken);

                if (result.Metadata.TryGetValue("artifact_path", out var artifactPath) && File.Exists(artifactPath))
                {
                    var stageDirectory = Path.Combine(stagingRoot, jobId.ToString("N"));
                    Directory.CreateDirectory(stageDirectory);
                    var stagedPath = Path.Combine(stageDirectory, Path.GetFileName(artifactPath));
                    File.Move(artifactPath, stagedPath, overwrite: true);
                    result.Metadata.Remove("artifact_path");
                    result.Metadata["artifactPath"] = stagedPath;
                }
                return result;
            }
            finally
            {
                TryDeleteDirectory(jobDirectory);
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ExecuteOneAsync)} was canceled.");
        else
            logger.LogError("{ExceptionType} in {Method}; worker details omitted.", __serviceMethodException.GetType().Name, nameof(ExecuteOneAsync));
        throw;
    }
}

    /// <summary>Runs a fixed bridge job in the configured managed interpreter and waits for its exit.</summary>
    private async Task<int> RunManagedWorkerAsync(string executable, string requestPath, string resultPath, string cancelPath, CancellationToken cancellationToken, bool useIsolatedPython)
    {
        try
        {
            var bridgePath = Path.Combine(environment.ContentRootPath, "Runtime", "Python", "localgpt_runtime_bridge.py");
            var startInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            if (useIsolatedPython)
                startInfo.ArgumentList.Add("-I");
            foreach (var argument in new[] { bridgePath, requestPath, resultPath, cancelPath })
                startInfo.ArgumentList.Add(argument);

            cancellationToken.ThrowIfCancellationRequested();
            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The managed Python worker could not start.");
            var drain = Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null), process.StandardError.BaseStream.CopyToAsync(Stream.Null));
            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) when (process.HasExited) { }
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            finally
            {
                await drain.ConfigureAwait(false);
            }
            return process.ExitCode;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("PythonNetRuntimeCoordinator.RunManagedWorkerAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Ensures initialized for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    private void EnsureInitialized()
    {
    try
    {
            var config = options.CurrentValue.PythonCore ?? new PythonCoreOptions();
            var fingerprint = string.Join('|', config.PythonRuntime, config.PythonHome, config.VirtualEnvironmentPath);
            if (initialized)
            {
                if (!string.Equals(initializedFingerprint, fingerprint, StringComparison.Ordinal))
                {
                    restartRequired = true;
                    throw new InvalidOperationException("Python runtime binding changed after the embedded interpreter was initialized. Restart LocalGPT before running another Python job.");
                }
                return;
            }
            if (string.IsNullOrWhiteSpace(config.PythonRuntime) || !File.Exists(config.PythonRuntime))
                throw new InvalidOperationException("No valid CPython shared runtime library is configured.");
            if (!platform.IsCompatiblePythonBinary(config.PythonRuntime))
                throw new InvalidOperationException("Configure an arm64 or universal CPython shared library on Apple silicon.");
            if (string.IsNullOrWhiteSpace(config.VirtualEnvironmentPath) || !Directory.Exists(config.VirtualEnvironmentPath))
                throw new InvalidOperationException("No LocalGPT-managed Python environment is configured.");

            // Python.NET is an application dependency (NuGet package), not a pip package that users
            // are expected to install into every managed environment. Only the selected CPython
            // shared library and site-packages belong to the external Python toolchain.
            pythonAssembly = typeof(Python.Runtime.PythonEngine).Assembly;
            var runtimeType = pythonAssembly.GetType("Python.Runtime.Runtime", throwOnError: true)!;
            pythonEngineType = pythonAssembly.GetType("Python.Runtime.PythonEngine", throwOnError: true)!;
            pyType = pythonAssembly.GetType("Python.Runtime.Py", throwOnError: true)!;

            var pythonDll = runtimeType.GetProperty("PythonDLL", BindingFlags.Public | BindingFlags.Static)
                ?? throw new MissingMemberException("Python.Runtime.Runtime.PythonDLL was not found.");
            pythonDll.SetValue(null, Path.GetFullPath(config.PythonRuntime));
            if (!string.IsNullOrWhiteSpace(config.PythonHome) && Directory.Exists(config.PythonHome))
                pythonEngineType.GetProperty("PythonHome", BindingFlags.Public | BindingFlags.Static)?.SetValue(null, Path.GetFullPath(config.PythonHome));

            var sitePackages = FindSitePackages(config.VirtualEnvironmentPath);
            InvokeOptionalStatic(pythonEngineType, "Initialize");
            InvokeOptionalStatic(pythonEngineType, "BeginAllowThreads");
            if (!string.IsNullOrWhiteSpace(sitePackages))
            {
                using var gil = AcquireGil();
                ExecuteFixedPython($"import sys\np={JsonSerializer.Serialize(sitePackages)}\nif p not in sys.path: sys.path.insert(0,p)");
            }
            // Embedded CPython otherwise treats the .NET launcher as the executable for multiprocessing helpers.
            var childPython = platform.ToolchainPlatform == ToolchainPlatformKind.Windows
                ? Path.Combine(config.VirtualEnvironmentPath, "Scripts", "python.exe")
                : Path.Combine(config.VirtualEnvironmentPath, "bin", "python");
            if (File.Exists(childPython) && platform.IsCompatiblePythonBinary(childPython))
            {
                using var gil = AcquireGil();
                ExecuteFixedPython($"import multiprocessing\nmultiprocessing.set_executable({JsonSerializer.Serialize(Path.GetFullPath(childPython))})");
            }
            initializedFingerprint = fingerprint;
            initialized = true;
            restartRequired = false;
            logger.LogInformation("Initialized the serialized LocalGPT Python.NET interpreter lane; runtime and environment paths were omitted from logs.");
    }
    catch (Exception exception) when (platform.ToolchainPlatform == ToolchainPlatformKind.MacOS &&
        exception.GetBaseException() is DllNotFoundException failure &&
        failure.Message.Contains("have different Team IDs", StringComparison.Ordinal))
    {
        // Keep library validation enabled in the host. Future jobs use the configured venv
        // executable and the same packaged and allow-listed bridge.
        useMacManagedWorker = true;
        logger.LogInformation("macOS library validation blocked embedded CPython. Continuing through the managed Python worker.");
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(EnsureInitialized)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(EnsureInitialized)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs acquire gil for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <returns>The i disposable produced by the operation.</returns>
    private IDisposable AcquireGil()
    {
    try
    {
            var method = pyType?.GetMethod("GIL", BindingFlags.Public | BindingFlags.Static, binder: null, types: Type.EmptyTypes, modifiers: null)
                ?? throw new MissingMethodException("Python.Runtime.Py.GIL was not found.");
            return method.Invoke(null, null) as IDisposable
                ?? throw new InvalidOperationException("Python.Runtime.Py.GIL did not return a disposable lock scope.");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(AcquireGil)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(AcquireGil)} failed.");
        throw;
    }
}

    /// <summary>
    /// Executes bridge for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="requestPath">Request path value supplied to the python net runtime operation and used when producing its result.</param>
    /// <param name="resultPath">Result path value supplied to the python net runtime operation and used when producing its result.</param>
    /// <param name="cancelPath">Cancel path value supplied to the python net runtime operation and used when producing its result.</param>
    private void ExecuteBridge(string requestPath, string resultPath, string cancelPath)
    {
    try
    {
            EnsureBridgeModuleLoaded();
            var quotedRequest = JsonSerializer.Serialize(Path.GetFullPath(requestPath));
            var quotedResult = JsonSerializer.Serialize(Path.GetFullPath(resultPath));
            var quotedCancel = JsonSerializer.Serialize(Path.GetFullPath(cancelPath));
            ExecuteFixedPython($"import sys\nsys.modules['_localgpt_runtime_bridge'].run_job({quotedRequest},{quotedResult},{quotedCancel})");
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ExecuteBridge)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ExecuteBridge)} failed.");
        throw;
    }
}

    /// <summary>
    /// Ensures bridge module loaded for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    private void EnsureBridgeModuleLoaded()
    {
    try
    {
            if (bridgeModuleLoaded)
                return;
            var bridgePath = Path.Combine(environment.ContentRootPath, "Runtime", "Python", "localgpt_runtime_bridge.py");
            if (!File.Exists(bridgePath))
                throw new FileNotFoundException("The packaged LocalGPT Python runtime bridge is missing.", bridgePath);
            var quotedBridge = JsonSerializer.Serialize(Path.GetFullPath(bridgePath));
            const string moduleName = "_localgpt_runtime_bridge";
            var code = $"import importlib.util,sys\n_p={quotedBridge}\n_s=importlib.util.spec_from_file_location('{moduleName}',_p)\n_m=importlib.util.module_from_spec(_s)\nsys.modules['{moduleName}']=_m\n_s.loader.exec_module(_m)";
            ExecuteFixedPython(code);
            bridgeModuleLoaded = true;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(EnsureBridgeModuleLoaded)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(EnsureBridgeModuleLoaded)} failed.");
        throw;
    }
}

    /// <summary>
    /// Executes fixed python for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="code">Code value supplied to the python net runtime operation and used when producing its result.</param>
    private void ExecuteFixedPython(string code)
    {
    try
    {
            var exec = pythonEngineType?.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(method => method.Name == "Exec")
                .OrderBy(method => method.GetParameters().Length)
                .FirstOrDefault(method => method.GetParameters().Length > 0 && method.GetParameters()[0].ParameterType == typeof(string))
                ?? throw new MissingMethodException("Python.Runtime.PythonEngine.Exec was not found.");
            var args = BuildInvocationArguments(exec, code);
            try
            {
                exec.Invoke(null, args);
            }
            catch (TargetInvocationException exception) when (exception.InnerException is not null)
            {
                throw exception.InnerException;
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ExecuteFixedPython)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ExecuteFixedPython)} failed.");
        throw;
    }
}

    /// <summary>
    /// Builds invocation arguments for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="method">Method value supplied to the python net runtime operation and used when producing its result.</param>
    /// <param name="firstValue">First value value supplied to the python net runtime operation and used when producing its result.</param>
    /// <returns>The object produced by the operation.</returns>
    private object?[] BuildInvocationArguments(MethodInfo method, string firstValue)
    {
    try
    {
            var parameters = method.GetParameters();
            var args = new object?[parameters.Length];
            args[0] = firstValue;
            for (var index = 1; index < parameters.Length; index++)
                args[index] = parameters[index].HasDefaultValue ? parameters[index].DefaultValue : Type.Missing;
            return args;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(BuildInvocationArguments)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(BuildInvocationArguments)} failed.");
        throw;
    }
}

    /// <summary>
    /// Invokes optional static for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="type">Type value supplied to the python net runtime operation and used when producing its result.</param>
    /// <param name="methodName">Method name value supplied to the python net runtime operation and used when producing its result.</param>
    private void InvokeOptionalStatic(Type type, string methodName)
    {
    try
    {
            var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(candidate => candidate.Name == methodName)
                .OrderBy(candidate => candidate.GetParameters().Length)
                .FirstOrDefault(candidate => candidate.GetParameters().All(parameter => parameter.IsOptional));
            if (method is null)
                method = type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static, binder: null, types: Type.EmptyTypes, modifiers: null);
            if (method is null)
                throw new MissingMethodException(type.FullName, methodName);
            var args = method.GetParameters().Select(parameter => parameter.HasDefaultValue ? parameter.DefaultValue : Type.Missing).ToArray();
            method.Invoke(null, args);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(InvokeOptionalStatic)} was canceled.");
        else
            logger.LogError("{ExceptionType} in {Method}; runtime paths omitted.", __serviceMethodException.GetType().Name, nameof(InvokeOptionalStatic));
        throw;
    }
}

    /// <summary>
    /// Reads result for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="jobId">Identifier of the job to use for this operation.</param>
    /// <param name="resultPath">Result path value supplied to the python net runtime operation and used when producing its result.</param>
    /// <returns>The local AI runtime job result produced by the operation.</returns>
    private LocalAiRuntimeJobResult ReadResult(Guid jobId, string resultPath)
    {
    try
    {
            if (!File.Exists(resultPath))
                throw new InvalidOperationException("The Python bridge returned without a result envelope.");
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
            if (root.TryGetProperty("artifact_path", out var artifactPath) && artifactPath.ValueKind == JsonValueKind.String)
                result.Metadata["artifact_path"] = artifactPath.GetString() ?? string.Empty;
            if (root.TryGetProperty("metadata", out var metadata) && metadata.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in metadata.EnumerateObject())
                    result.Metadata[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() ?? string.Empty : property.Value.ToString();
            }
            return result;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ReadResult)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(ReadResult)} failed.");
        throw;
    }
}


    /// <summary>
    /// Finds site packages for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="environmentPath">Environment path value supplied to the python net runtime operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string? FindSitePackages(string environmentPath)
    {
    try
    {
            try
            {
                return Directory.EnumerateDirectories(environmentPath, "site-packages", SearchOption.AllDirectories)
                    .OrderBy(path => path.Length)
                    .FirstOrDefault();
            }
            catch { return null; }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(FindSitePackages)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(FindSitePackages)} failed.");
        throw;
    }
}

    /// <summary>
    /// Attempts to delete directory for <see cref="PythonNetRuntimeCoordinator"/>, keeping the operation consistent with the state and invariants of the surrounding python net runtime workflow.
    /// </summary>
    /// <param name="path">Path value supplied to the python net runtime operation and used when producing its result.</param>
    private void TryDeleteDirectory(string path)
    {
    try
    {
            try { if (Directory.Exists(path)) Directory.Delete(path, recursive: true); } catch { }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(TryDeleteDirectory)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(TryDeleteDirectory)} failed.");
        throw;
    }
}

    /// <summary>
    /// Releases resources owned by <see cref="PythonNetRuntimeCoordinator"/> and leaves the python net runtime workflow in a safely disposed state.
    /// </summary>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async ValueTask DisposeAsync()
    {
    try
    {
            queue.Writer.TryComplete();
            shutdown.Cancel();
            try { await worker.ConfigureAwait(false); } catch (OperationCanceledException) { }
            shutdown.Dispose();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(DisposeAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(PythonNetRuntimeCoordinator)}.{nameof(DisposeAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Represents a queued job helper type nested within <see cref="PythonNetRuntimeCoordinator"/>, grouping the state or behavior used only by that containing workflow.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    private sealed class QueuedJob(LocalAiRuntimeJobRequest request, CancellationToken cancellationToken)
    {
        /// <summary>
        /// Gets the request value that forms part of the queued job state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The request value exposed by <see cref="QueuedJob"/>.</value>
        public LocalAiRuntimeJobRequest Request { get; } = request;
        /// <summary>
        /// Gets the cancellation token value that forms part of the queued job state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The cancellation token value exposed by <see cref="QueuedJob"/>.</value>
        public CancellationToken CancellationToken { get; } = cancellationToken;
        /// <summary>
        /// Gets the completion value that forms part of the queued job state consumed or produced by the surrounding workflow.
        /// </summary>
        /// <value>The completion value exposed by <see cref="QueuedJob"/>.</value>
        public TaskCompletionSource<LocalAiRuntimeJobResult> Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
