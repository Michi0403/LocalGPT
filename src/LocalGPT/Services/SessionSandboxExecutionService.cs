using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text;
using System.Security.Cryptography;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>
/// Runs explicitly approved snippets in isolated provider processes, independently of Blazor circuits.
/// Each invocation is a separate disposable micro-VM, not a host-side Python/.NET process.
/// </summary>
public sealed class SessionSandboxExecutionService : ISessionSandboxExecutionService, IHostedService, IDisposable
{
    private const int MaximumConcurrentRuns = 3;
    private const int MaximumSourceCharacters = 160_000;
    private const int MaximumCapturedCharactersPerStream = 65_536;
    private const int ExecutionSeconds = 120;
    private const int MaximumSavedRuns = 200;

    private readonly ILogger<SessionSandboxExecutionService> logger;
    private readonly NutsNeuralPolicyService? neuralPolicy;
    private readonly Dictionary<string, ISessionSandboxExecutionProvider> providers;
    private readonly ConcurrentDictionary<Guid, RunState> runs = new();
    private readonly CancellationTokenSource shutdown = new();
    private readonly string evidenceDirectory;
    private readonly string temporaryDirectory;
    private readonly object stateLock = new();
    private bool disposed;

    private sealed class RunState(SessionSandboxRunSnapshot initial)
    {
        public readonly object Sync = new();
        public SessionSandboxRunSnapshot Snapshot = initial;
        public readonly CancellationTokenSource Cancellation = new();
        public Task ExecutionTask = Task.CompletedTask;
    }

    /// <summary>Initializes the backend and reloads bounded persistent evidence.</summary>
    public SessionSandboxExecutionService(
        IEnumerable<ISessionSandboxExecutionProvider> availableProviders,
        ILogger<SessionSandboxExecutionService> logger,
        IPlatformRuntimeService platformRuntime,
        NutsNeuralPolicyService? neuralPolicy = null)
        : this(availableProviders, logger, platformRuntime, neuralPolicy, LocalGptApplicationDataPaths.ResolveUserPath("sandbox-sessions"))
    {
    }

    internal SessionSandboxExecutionService(
        IEnumerable<ISessionSandboxExecutionProvider> availableProviders,
        ILogger<SessionSandboxExecutionService> logger,
        IPlatformRuntimeService platformRuntime,
        NutsNeuralPolicyService? neuralPolicy,
        string sessionDirectory)
    {
        this.logger = logger;
        this.neuralPolicy = neuralPolicy;
        providers = availableProviders.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var bundleRoot = Path.Combine(AppContext.BaseDirectory, "hyperlight");
        var cli = Path.Combine(bundleRoot, "bin", platformRuntime.GetNativeExecutableName("hluk"));
        var manifest = Path.Combine(bundleRoot, "runtimes", "manifest.json");
        var launcherPresent = File.Exists(cli);
        var manifestPresent = File.Exists(manifest);
        RuntimeReadiness = providers.Values.SelectMany(provider => provider.Languages)
            .Select(language =>
            {
                var image = Path.Combine(bundleRoot, "runtimes", language.Runtime + ".cpio");
                var missing = !launcherPresent ? "launcher" : !manifestPresent ? "verification manifest" :
                    !File.Exists(image) ? $"{language.Runtime} guest image" : null;
                return new SessionSandboxRuntimeReadiness(language.DisplayName, language.Runtime, missing is null,
                    missing is null ? "Provisioned. SHA-256 is checked before each run." :
                        $"Missing Hyperlight {missing} from this application bundle.");
            }).ToArray();
        evidenceDirectory = Path.Combine(sessionDirectory, "runs");
        temporaryDirectory = Path.Combine(sessionDirectory, "workspace");
        LoadEvidence();
    }

    /// <summary>Notifies connected observers without requiring them for execution.</summary>
    public event Action? Changed;

    /// <summary>Returns registered runtime capabilities.</summary>
    public IReadOnlyList<SessionSandboxLanguage> Languages => providers.Values
        .SelectMany(provider => provider.Languages)
        .OrderBy(language => language.DisplayName, StringComparer.Ordinal)
        .ToArray();

    /// <summary>Returns the guest provisioning state prepared at service startup without UI-side filesystem access.</summary>
    public IReadOnlyList<SessionSandboxRuntimeReadiness> RuntimeReadiness { get; }

    /// <summary>Retrieves runs optionally filtered by their owning session.</summary>
    public IReadOnlyList<SessionSandboxRunSnapshot> ListRuns(Guid? sessionId = null) => runs.Values
        .Select(state => PublicReceipt(Read(state)))
        .Where(item => sessionId is null || item.SessionId == sessionId.Value)
        .OrderByDescending(item => item.StartedUtc)
        .Take(MaximumSavedRuns)
        .ToArray();

    /// <summary>Queues an explicitly submitted isolated guest run.</summary>
    public SessionSandboxRunSnapshot Start(SessionSandboxRunRequest request) => Read(Queue(request));

    internal async Task<SessionSandboxRunSnapshot> RunWebAssemblyAsync(Guid sessionId, string source,
        bool compiling, CancellationToken cancellationToken, Guid? conversationId = null, Guid? projectId = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var state = Queue(new SessionSandboxRunRequest(sessionId, conversationId, projectId, "hyperlight-node", source,
            compiling ? "WebAssembly build" : "WebAssembly plugin", UserConfirmed: true), generated: true);
        using var stop = cancellationToken.Register(() => Stop(Read(state).RunId));
        await state.ExecutionTask.WaitAsync(cancellationToken).ConfigureAwait(false);
        return Read(state);
    }

    private RunState Queue(SessionSandboxRunRequest request, bool generated = false)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!request.UserConfirmed)
            throw new InvalidOperationException("Fresh human confirmation is required to launch an isolated execution.");
        if (request.SessionId == Guid.Empty)
            throw new ArgumentException("An owning Chat or Council session is required.", nameof(request));
        if (string.IsNullOrWhiteSpace(request.Source))
            throw new ArgumentException("Enter source before requesting execution.", nameof(request));
        if (request.Source.Length > (generated ? 900_000 : MaximumSourceCharacters))
            throw new ArgumentException("The submitted source exceeds the isolated execution size limit.", nameof(request));
        if (request.ExpectedStandardOutput?.Length > MaximumCapturedCharactersPerStream)
            throw new ArgumentException("Expected stdout exceeds the sandbox capture limit.", nameof(request));
        var language = Languages.FirstOrDefault(item => item.Key == request.LanguageKey)
            ?? throw new InvalidOperationException("No registered sandbox provider supports the selected language.");
        var provider = providers[language.ProviderId];

        SessionSandboxRunSnapshot snapshot;
        RunState state;
        lock (stateLock)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (shutdown.IsCancellationRequested) throw new InvalidOperationException("The sandbox execution host is shutting down.");
            if (runs.Values.Count(item => !IsTerminal(Read(item).Status)) >= MaximumConcurrentRuns)
                throw new InvalidOperationException("All isolated execution slots are occupied. Stop or finish a running sandbox first.");
            snapshot = new SessionSandboxRunSnapshot
            {
                RunId = Guid.NewGuid(), SessionId = request.SessionId,
                ConversationId = request.ConversationId, ProjectId = request.ProjectId,
                ProviderId = provider.Id, LanguageKey = language.Key, Runtime = language.Runtime,
                StartedUtc = DateTimeOffset.UtcNow, Status = "Queued",
                SourceKind = generated || request.SourceKind == "CodeDOM-derived" ? request.SourceKind : "Manual",
                SourceSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request.Source))),
                OutputEvaluatorRevision = request.ExpectedStandardOutput is null ? null : SessionSandboxRunSnapshot.StdoutEvaluatorRevision,
                ExpectedOutputSha256 = request.ExpectedStandardOutput is { } expected ? OutputDigest(expected) : null
            };
            state = new RunState(snapshot);
            runs[snapshot.RunId] = state;
        }

        Persist(snapshot);
        ObserveSandbox(snapshot);
        SignalChanged();
        // The execution lifetime belongs to this singleton; never await it in a UI event handler.
        state.ExecutionTask = Task.Run(() => ExecuteAsync(state, provider, language, request.Source));
        logger.LogInformation("Queued isolated {Runtime} sandbox {SandboxRunId} for session {SessionId}.", language.Runtime, snapshot.RunId, snapshot.SessionId);
        return state;
    }

    /// <summary>Requests cancellation and termination of a guest run.</summary>
    public bool Stop(Guid runId)
    {
        if (!runs.TryGetValue(runId, out var state) || IsTerminal(Read(state).Status))
            return false;
        state.Cancellation.Cancel();
        logger.LogInformation("Requested stop of isolated sandbox {SandboxRunId}.", runId);
        return true;
    }

    /// <summary>Starts the process-wide hosted service.</summary>
    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>Terminates guest processes before host shutdown.</summary>
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        shutdown.Cancel();
        foreach (var state in runs.Values)
            if (!IsTerminal(Read(state).Status)) state.Cancellation.Cancel();
        // Wait for guest processes to terminate; do not treat navigation or a closed browser as cancellation.
        var executing = runs.Values.Select(state => state.ExecutionTask).ToArray();
        try { await Task.WhenAll(executing).WaitAsync(cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) { logger.LogWarning("Host shutdown stopped awaiting guest cleanup; process cancellation was requested."); }

    }

    private async Task ExecuteAsync(RunState state, ISessionSandboxExecutionProvider provider,
        SessionSandboxLanguage language, string source)
    {
        var runId = Read(state).RunId;
        var workspace = Path.Combine(temporaryDirectory, runId.ToString("N"));
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(ExecutionSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            budget.Token, state.Cancellation.Token, shutdown.Token);
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(workspace);
            var sourceFile = Path.Combine(workspace, "submitted" + language.SourceExtension);
            await File.WriteAllTextAsync(sourceFile, source, linked.Token).ConfigureAwait(false);
            var start = provider.PrepareLaunch(language, sourceFile, workspace);
            using var process = new Process { StartInfo = start };
            if (!process.Start())
                throw new InvalidOperationException("The isolated execution provider could not start.");

            Set(state, item => item with { Status = "Running" });
            var stdout = CaptureStreamAsync(process.StandardOutput, state, isError: false);
            var stderr = CaptureStreamAsync(process.StandardError, state, isError: true);
            var streamsDrained = true;
            try
            {
                await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Do not leave an untrusted guest running after cancellation or deadline.
                if (!process.HasExited)
                {
                    try { process.Kill(entireProcessTree: true); }
                    catch (Exception exception)
                    {
                        logger.LogWarning(exception, "Could not terminate the complete sandbox process tree for {RunId}; attempting direct kill.", runId);
                        try { process.Kill(); }
                        catch (Exception directKillFailure)
                        {
                            logger.LogError(directKillFailure, "Could not stop sandbox provider process {RunId}.", runId);
                            throw new InvalidOperationException("The sandbox provider process could not be terminated safely.", directKillFailure);
                        }
                    }
                }
                using var stopGracePeriod = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                try { await process.WaitForExitAsync(stopGracePeriod.Token).ConfigureAwait(false); }
                catch (OperationCanceledException)
                {
                    throw new InvalidOperationException("The sandbox provider did not terminate within the shutdown grace period.");
                }
                throw;
            }
            finally
            {
                // Draining must not prevent the host shutdown from completing if the provider is stuck.
                try { await Task.WhenAll(stdout, stderr).WaitAsync(TimeSpan.FromSeconds(10)).ConfigureAwait(false); }
                catch (TimeoutException)
                {
                    streamsDrained = false;
                    logger.LogWarning("Sandbox output streams did not close within the bounded grace period for {RunId}.", runId);
                }
            }
            Set(state, item => item with
            {
                Status = process.ExitCode == 0 ? "Completed" : "Failed",
                ExitCode = process.ExitCode,
                ObservedOutputSha256 = process.ExitCode == 0 && streamsDrained && !item.OutputTruncated && item.ExpectedOutputSha256 is not null
                    ? OutputDigest(item.StandardOutput) : null,
                CompletedUtc = DateTimeOffset.UtcNow,
                Diagnostic = process.ExitCode == 0 ? "Guest completed successfully." :
                    "Isolated runtime returned a nonzero exit code; inspect the captured stderr."
            });
        }
        catch (OperationCanceledException)
        {
            Set(state, item => item with
            {
                Status = budget.IsCancellationRequested ? "Timed out" : "Stopped",
                CompletedUtc = DateTimeOffset.UtcNow,
                Diagnostic = budget.IsCancellationRequested
                    ? "Execution exceeded its deadline; the sandbox process tree was terminated."
                    : "Execution was stopped; the sandbox process tree was terminated."
            });
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Isolated sandbox {SandboxRunId} could not complete.", runId);
            Set(state, item => item with
            {
                Status = "Failed", CompletedUtc = DateTimeOffset.UtcNow,
                Diagnostic = exception is System.ComponentModel.Win32Exception
                    ? "The Hyperlight Unikraft 'hluk' executable was not found or could not launch. Install and configure it; host execution was not attempted."
                    : $"Isolated execution provider failed: {exception.Message}"
            });
        }
        finally
        {
            try { if (Directory.Exists(workspace)) Directory.Delete(workspace, recursive: true); }
            catch (Exception exception) { logger.LogWarning(exception, "Unable to clean isolated run workspace {SandboxRunId}.", runId); }
        }
    }

    private async Task CaptureStreamAsync(StreamReader reader, RunState state, bool isError)
    {
        var buffer = new char[2048];
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
        {
            var fragment = new string(buffer, 0, count);
            lock (state.Sync)
            {
                var snapshot = state.Snapshot;
                var existing = isError ? snapshot.StandardError : snapshot.StandardOutput;
                var room = Math.Max(0, MaximumCapturedCharactersPerStream - existing.Length);
                var next = room > 0 ? existing + fragment[..Math.Min(room, fragment.Length)] : existing;
                state.Snapshot = isError
                    ? snapshot with { StandardError = next, OutputTruncated = snapshot.OutputTruncated || fragment.Length > room }
                    : snapshot with { StandardOutput = next, OutputTruncated = snapshot.OutputTruncated || fragment.Length > room };
            }
            SignalChanged();
        }
    }

    private SessionSandboxRunSnapshot Read(RunState state)
    {
        lock (state.Sync) return state.Snapshot;
    }

    private void Set(RunState state, Func<SessionSandboxRunSnapshot, SessionSandboxRunSnapshot> update)
    {
        SessionSandboxRunSnapshot snapshot;
        lock (state.Sync) snapshot = state.Snapshot = update(state.Snapshot);
        Persist(snapshot);
        if (IsTerminal(snapshot.Status))
        {
            ObserveSandbox(snapshot);
            PruneCompletedHistory();
        }
        SignalChanged();
    }

    private void ObserveSandbox(SessionSandboxRunSnapshot snapshot)
    {
        try { neuralPolicy?.ObserveSandbox(snapshot); }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not record sandbox trial observation for run {RunId}.", snapshot.RunId);
        }
    }

    private void PruneCompletedHistory()
    {
        // Bound both in-memory receipts and per-user evidence; never evict a running VM.
        var expired = runs.Values.Select(Read)
            .Where(item => IsTerminal(item.Status))
            .OrderByDescending(item => item.StartedUtc)
            .Skip(MaximumSavedRuns)
            .ToArray();
        foreach (var item in expired)
        {
            if (!runs.TryRemove(item.RunId, out _)) continue;
            try
            {
                File.Delete(Path.Combine(evidenceDirectory, item.RunId.ToString("N") + ".json"));
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Unable to remove expired sandbox evidence {RunId}.", item.RunId);
            }
        }
    }

    private string OutputDigest(string value)
    {
        var normalized = value.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (normalized.EndsWith('\n')) normalized = normalized[..^1];
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }

    private void LoadEvidence()
    {
        try
        {
            if (!Directory.Exists(evidenceDirectory)) return;
            foreach (var filename in Directory.EnumerateFiles(evidenceDirectory, "*.json")
                         .OrderByDescending(File.GetLastWriteTimeUtc).Take(MaximumSavedRuns))
            {
                try
                {
                    var item = JsonSerializer.Deserialize<SessionSandboxRunSnapshot>(File.ReadAllText(filename));
                    if (item is null || item.RunId == Guid.Empty || item.SessionId == Guid.Empty) continue;
                    if (!IsTerminal(item.Status))
                        item = item with
                        {
                            Status = "Interrupted", CompletedUtc = DateTimeOffset.UtcNow,
                            Diagnostic = "LocalGPT exited before the run finished. Sandbox processes are not resumed after restart."
                        };
                    if (item.Status == "Interrupted") Persist(item);
                    runs[item.RunId] = new RunState(item);
                }
                catch (Exception exception) { logger.LogWarning(exception, "Ignoring invalid sandbox evidence file {Filename}.", filename); }
            }
        }
        catch (Exception exception) { logger.LogWarning(exception, "Sandbox evidence could not be loaded."); }
    }

    private void Persist(SessionSandboxRunSnapshot snapshot)
    {
        try
        {
            Directory.CreateDirectory(evidenceDirectory);
            var filename = Path.Combine(evidenceDirectory, snapshot.RunId.ToString("N") + ".json");
            var temporary = filename + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(PublicReceipt(snapshot)));
            File.Move(temporary, filename, overwrite: true);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Sandbox {SandboxRunId} evidence could not be persisted.", snapshot.RunId);
        }
    }

    private SessionSandboxRunSnapshot PublicReceipt(SessionSandboxRunSnapshot snapshot) =>
        snapshot.SourceKind == "WebAssembly build"
            ? snapshot with { StandardOutput = string.Empty }
            : snapshot;

    private bool IsTerminal(string status) => status is "Completed" or "Failed" or "Stopped" or "Timed out" or "Interrupted";

    private void SignalChanged()
    {
        try { Changed?.Invoke(); }
        catch (Exception exception) { logger.LogDebug(exception, "A sandbox UI subscriber disconnected while the backend kept running."); }
    }

    /// <summary>Requests cancellation when the host disposes the service.</summary>
    public void Dispose()
    {
        lock (stateLock) disposed = true;
        shutdown.Cancel();
        foreach (var state in runs.Values) state.Cancellation.Cancel();
        // Do not dispose cancellation sources while detached executions may still be unwinding.
    }
}
