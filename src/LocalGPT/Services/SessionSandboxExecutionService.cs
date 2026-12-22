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
public sealed partial class SessionSandboxExecutionService : ISessionSandboxExecutionService, IHostedService, IDisposable
{
    private const int MaximumConcurrentRuns = 3;
    private const int MaximumSourceCharacters = 160_000;
    internal const int MaximumCapturedCharactersPerStream = 65_536;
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
        guestProtocol = new(logger);
        this.neuralPolicy = neuralPolicy;
        providers = availableProviders.ToDictionary(item => item.Id, StringComparer.Ordinal);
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

    /// <summary>Reads current host and guest readiness, including runtime repairs made after startup.</summary>
    public IReadOnlyList<SessionSandboxRuntimeReadiness> RuntimeReadiness => providers.Values
        .OfType<HyperlightUnikraftSessionSandboxProvider>()
        .SelectMany(provider => provider.GetRuntimeReadiness()).ToArray();

    /// <summary>Retrieves runs optionally filtered by their owning session.</summary>
    public IReadOnlyList<SessionSandboxRunSnapshot> ListRuns(Guid? sessionId = null)
    {
        try
        {
            return runs.Values
        .Select(Read)
        .Where(item => sessionId is null || item.SessionId == sessionId.Value)
        .OrderByDescending(item => item.StartedUtc)
        .Take(MaximumSavedRuns)
        .Select(item => PublicReceipt(item) with { RepairGuidance = GetRepairGuidance(item) })
        .ToArray();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.ListRuns failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Queues an explicitly submitted isolated guest run.</summary>
    public SessionSandboxRunSnapshot Start(SessionSandboxRunRequest request)
    {
        try
        {
            return Read(Queue(request));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.Start failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<SessionSandboxRunSnapshot> RunWebAssemblyAsync(Guid sessionId, string source,
        bool compiling, CancellationToken cancellationToken, Guid? conversationId = null, Guid? projectId = null)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var state = Queue(new SessionSandboxRunRequest(sessionId, conversationId, projectId, "hyperlight-node", source,
                compiling ? "WebAssembly build" : "WebAssembly plugin", UserConfirmed: true), generated: true);
            using var stop = cancellationToken.Register(() => Stop(Read(state).RunId));
            await state.ExecutionTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            return Read(state);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.RunWebAssemblyAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private RunState Queue(SessionSandboxRunRequest request, bool generated = false)
    {
        try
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
                snapshot = PrepareCheckedGuest(snapshot, request.RepairOfRunId);
                if (request.ReviewedRevision is { } revision)
                {
                    if (revision.OriginalRunId != request.RepairOfRunId || revision.RevisedSourceSha256 != snapshot.SourceSha256)
                        throw new InvalidOperationException("The reviewed source or original run changed.");
                    snapshot = snapshot with { ReviewedRevision = revision, SourceKind = "Council revision" };
                }
                // Reserve a repair on disk before launching. A repeated click or a restart cannot spend it twice.
                if (request.RepairOfRunId.HasValue)
                    Persist(snapshot, reserve: true);
                state = new RunState(snapshot);
                runs[snapshot.RunId] = state;
            }

            if (!request.RepairOfRunId.HasValue)
                Persist(snapshot);
            ObserveSandbox(snapshot);
            SignalChanged();
            // The execution lifetime belongs to this singleton; never await it in a UI event handler.
            state.ExecutionTask = Task.Run(() => ExecuteAsync(state, provider, language, request.Source));
            logger.LogInformation("Queued isolated {Runtime} sandbox {SandboxRunId} for session {SessionId}.", language.Runtime, snapshot.RunId, snapshot.SessionId);
            return state;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.Queue failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Requests cancellation and termination of a guest run.</summary>
    public bool Stop(Guid runId)
    {
        try
        {
            if (!runs.TryGetValue(runId, out var state) || IsTerminal(Read(state).Status))
                return false;
            state.Cancellation.Cancel();
            logger.LogInformation("Requested stop of isolated sandbox {SandboxRunId}.", runId);
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.Stop failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Starts the process-wide hosted service.</summary>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            return Task.CompletedTask;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.StartAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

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
        var failureOutcome = SessionSandboxOutcomeKind.PreparationFailed;
        try
        {
            linked.Token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(workspace);
            var sourceFile = Path.Combine(workspace, "submitted" + language.SourceExtension);
            await File.WriteAllTextAsync(sourceFile, source, linked.Token).ConfigureAwait(false);
            var (start, runtimeIdentity) = provider.PrepareIdentifiedLaunch(language, sourceFile, workspace);
            linked.Token.ThrowIfCancellationRequested();
            if (Read(state).GuestExecution?.Previous is { } prior && runtimeIdentity != prior.RuntimeIdentity)
                throw new InvalidOperationException("The verified guest or launcher changed. Start a new check with the current runtime.");
            failureOutcome = SessionSandboxOutcomeKind.LaunchFailed;
            using var process = new Process { StartInfo = start };
            if (!process.Start())
                throw new InvalidOperationException("The isolated execution provider could not start.");

            failureOutcome = SessionSandboxOutcomeKind.ExecutionFailed;
            Set(state, item => item with { Status = "Running", RuntimeIdentity = runtimeIdentity });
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
            var exitCode = process.ExitCode;
            Set(state, item =>
            {
                var terminal = item with
                {
                    Status = exitCode == 0 ? "Completed" : "Failed",
                    ExitCode = exitCode,
                    OutputTruncated = item.OutputTruncated || !streamsDrained,
                    ObservedOutputSha256 = exitCode == 0 && streamsDrained && !item.OutputTruncated && item.ExpectedOutputSha256 is not null
                        ? OutputDigest(item.StandardOutput) : null,
                    CompletedUtc = DateTimeOffset.UtcNow
                };
                var outcome = ClassifyCompletedProcess(terminal, streamsDrained);
                return terminal with
                {
                    Outcome = outcome,
                    OutcomeEvaluatorRevision = SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision,
                    Diagnostic = outcome switch
                    {
                        SessionSandboxOutcomeKind.NonzeroExitUnclassified =>
                            "The isolated launcher exited unsuccessfully. Its exit code does not distinguish a guest error from an infrastructure error.",
                        SessionSandboxOutcomeKind.OutputCaptureIncomplete =>
                            "The launcher exited successfully, but output streams did not close within the collection deadline.",
                        SessionSandboxOutcomeKind.OutputTruncated =>
                            "The launcher exited successfully, but output exceeded the capture limit.",
                        SessionSandboxOutcomeKind.OutputMismatch =>
                            "The guest exited successfully, but its complete stdout differed from the saved check.",
                        _ => "Guest completed successfully."
                    }
                };
            });
        }
        catch (OperationCanceledException)
        {
            Set(state, item => item with
            {
                Status = budget.IsCancellationRequested ? "Timed out" : "Stopped",
                Outcome = budget.IsCancellationRequested ? SessionSandboxOutcomeKind.TimedOut : SessionSandboxOutcomeKind.Stopped,
                OutcomeEvaluatorRevision = SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision,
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
                Outcome = failureOutcome,
                OutcomeEvaluatorRevision = SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision,
                Diagnostic = exception is System.ComponentModel.Win32Exception
                    ? "The verified Hyperlight launcher could not start. Check the hypervisor and run Install or repair Hyperlight in LocalGPT."
                    : $"Isolated execution provider failed: {exception.Message}"
            });
        }
        finally
        {
            try { if (Directory.Exists(workspace)) Directory.Delete(workspace, recursive: true); }
            catch (Exception exception) { logger.LogWarning(exception, "Unable to clean isolated run workspace {SandboxRunId}.", runId); }
        }
    }

    private SessionSandboxOutcomeKind ClassifyCompletedProcess(SessionSandboxRunSnapshot receipt, bool streamsDrained)
    {
        try
        {
            if (receipt.ExitCode != 0) return SessionSandboxOutcomeKind.NonzeroExitUnclassified;
            if (!streamsDrained) return SessionSandboxOutcomeKind.OutputCaptureIncomplete;
            if (receipt.OutputTruncated) return SessionSandboxOutcomeKind.OutputTruncated;
            return receipt.OutputMatchesExpected switch
            {
                true => SessionSandboxOutcomeKind.Verified,
                false => SessionSandboxOutcomeKind.OutputMismatch,
                null => SessionSandboxOutcomeKind.CompletedUnverified
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.ClassifyCompletedProcess failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task CaptureStreamAsync(StreamReader reader, RunState state, bool isError)
    {
        try
        {
            var buffer = new char[2048];
            int count;
            while ((count = await reader.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) > 0)
            {
                var fragment = new string(buffer, 0, count);
                lock (state.Sync)
                {
                    var snapshot = state.Snapshot;
                    if (IsTerminal(snapshot.Status)) return;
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.CaptureStreamAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private SessionSandboxRunSnapshot Read(RunState state)
    {
        try
        {
            lock (state.Sync) return state.Snapshot;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.Read failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void Set(RunState state, Func<SessionSandboxRunSnapshot, SessionSandboxRunSnapshot> update)
    {
        try
        {
            SessionSandboxRunSnapshot snapshot;
            lock (state.Sync) snapshot = state.Snapshot = UpdateGuestAttempt(update(state.Snapshot));
            Persist(snapshot);
            if (IsTerminal(snapshot.Status))
            {
                ObserveSandbox(snapshot);
                PruneCompletedHistory();
            }
            SignalChanged();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.Set failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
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
        try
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.PruneCompletedHistory failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string OutputDigest(string value)
    {
        try
        {
            var normalized = value.Replace("\r\n", "\n", StringComparison.Ordinal);
            if (normalized.EndsWith('\n')) normalized = normalized[..^1];
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.OutputDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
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
                            Outcome = SessionSandboxOutcomeKind.Interrupted,
                            OutcomeEvaluatorRevision = SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision,
                            Diagnostic = "LocalGPT exited before the run finished. Sandbox processes are not resumed after restart."
                        };
                    if (item.Status == "Interrupted")
                    {
                        item = UpdateGuestAttempt(item);
                        Persist(item);
                    }
                    runs[item.RunId] = new RunState(item);
                }
                catch (Exception exception) { logger.LogWarning(exception, "Ignoring invalid sandbox evidence file {Filename}.", filename); }
            }
        }
        catch (Exception exception) { logger.LogWarning(exception, "Sandbox evidence could not be loaded."); }
    }

    private void Persist(SessionSandboxRunSnapshot snapshot, bool reserve = false)
    {
        try
        {
            Directory.CreateDirectory(evidenceDirectory);
            var filename = Path.Combine(evidenceDirectory, snapshot.RunId.ToString("N") + ".json");
            var temporary = filename + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, JsonSerializer.Serialize(PublicReceipt(snapshot)));
                File.Move(temporary, filename, overwrite: !reserve);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Sandbox {SandboxRunId} evidence could not be persisted.", snapshot.RunId);
            if (reserve)
                throw new InvalidOperationException("The repair was already reserved or the receipt could not be saved. No guest was started.", exception);
        }
    }

    private SessionSandboxRunSnapshot PublicReceipt(SessionSandboxRunSnapshot snapshot)
    {
        try
        {
            return snapshot.SourceKind == "WebAssembly build"
            ? snapshot with { StandardOutput = string.Empty }
            : snapshot;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.PublicReceipt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool IsTerminal(string status)
    {
        try
        {
            return status is "Completed" or "Failed" or "Stopped" or "Timed out" or "Interrupted";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.IsTerminal failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void SignalChanged()
    {
        try { Changed?.Invoke(); }
        catch (Exception exception) { logger.LogDebug(exception, "A sandbox UI subscriber disconnected while the backend kept running."); }
    }

    /// <summary>Requests cancellation when the host disposes the service.</summary>
    public void Dispose()
    {
        try
        {
            lock (stateLock) disposed = true;
            shutdown.Cancel();
            foreach (var state in runs.Values) state.Cancellation.Cancel();
            // Do not dispose cancellation sources while detached executions may still be unwinding.
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("SessionSandboxExecutionService.Dispose failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
