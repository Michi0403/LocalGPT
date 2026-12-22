using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using System.Collections.Concurrent;
using System.Text.Json;

namespace LocalGPT.Services.Council;

/// <summary>
/// Process-lifetime Council spooler. Browser circuits can disconnect and later rejoin the same run.
/// A bounded checkpoint file preserves recent run context across application restarts, while active
/// model calls themselves intentionally remain process-owned and cannot be resurrected after a crash.
/// </summary>
public sealed class CouncilSpoolerService : ICouncilSpoolerService, IDisposable
{
    /// <summary>
    /// Stores the internal JSON options state used by <see cref="CouncilSpoolerService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    /// <summary>
    /// Stores the in-memory runs collection maintained internally by <see cref="CouncilSpoolerService"/> for its current workflow state.
    /// </summary>
    private readonly ConcurrentDictionary<Guid, CouncilSpoolerSnapshot> runs = new();
    /// <summary>
    /// Stores the internal mutation gate state used by <see cref="CouncilSpoolerService"/> while executing its surrounding workflow.
    /// </summary>
    private readonly object mutationGate = new();
    /// <summary>
    /// Stores the synchronization primitive that protects concurrent access to persistence gate state owned by <see cref="CouncilSpoolerService"/>.
    /// </summary>
    private readonly object persistenceGate = new();
    private long checkpointVersion;
    private long persistedVersion;
    /// <summary>
    /// Stores the logger used by <see cref="CouncilSpoolerService"/> to record operational diagnostics without coupling callers to logging details.
    /// </summary>
    private readonly ILogger<CouncilSpoolerService> logger;
    /// <summary>Observes intentionally concurrent persistence work so delayed checkpoints cannot become unobserved tasks.</summary>
    private readonly ISupervisedTaskRunner taskRunner;
    /// <summary>
    /// Stores the LocalGPT vocabulary service dependency used by <see cref="CouncilSpoolerService"/> to delegate that application responsibility to its owning collaborator.
    /// </summary>
    private readonly ILocalGptVocabularyService vocabulary;
    /// <summary>Provides database-backed spooler retention, paging and persistence timing.</summary>
    private readonly ILocalGptRuntimePolicyDataService runtimePolicy;
    /// <summary>
    /// Gets the query parameters value that forms part of the council spooler state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The query parameters value exposed by <see cref="CouncilSpoolerService"/>.</value>
    private ServiceQueryRuntimeParameters QueryParameters => runtimePolicy.GetJson<ServiceQueryRuntimeParameters>("ServiceQueryRuntimeParametersJson");
    /// <summary>
    /// Gets the timing parameters value that forms part of the council spooler state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The timing parameters value exposed by <see cref="CouncilSpoolerService"/>.</value>
    private ServiceTimingRuntimeParameters TimingParameters => runtimePolicy.GetJson<ServiceTimingRuntimeParameters>("ServiceTimingRuntimeParametersJson");
    /// <summary>
    /// Stores the cancellation source used by <see cref="CouncilSpoolerService"/> to stop its current background or asynchronous operation.
    /// </summary>
    private CancellationTokenSource? pendingPersist;
    /// <summary>
    /// Stores the internal disposed state used by <see cref="CouncilSpoolerService"/> while executing its surrounding workflow.
    /// </summary>
    private bool disposed;
    /// <summary>
    /// Gets the checkpoint path used by this council spooler instance to locate the associated file-system resource.
    /// </summary>
    /// <value>The checkpoint path value exposed by <see cref="CouncilSpoolerService"/>.</value>
    private string CheckpointPath { get; } = LocalGptApplicationDataPaths.ResolveUserPath("CouncilSpooler", "recent-runs.json");

    /// <summary>
    /// Initializes a new <see cref="CouncilSpoolerService"/> instance and captures the dependencies or initial state required by its council spooler workflow.
    /// </summary>
    /// <param name="vocabulary">Local gpt vocabulary service dependency used by the council spooler workflow to provide the corresponding application capability.</param>
    /// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
    /// <param name="taskRunner">Supervised task owner used for intentionally concurrent delayed checkpoint persistence.</param>
    /// <param name="runtimePolicy">Database-backed runtime policy used for spooler limits and persistence timing.</param>
    public CouncilSpoolerService(ILocalGptVocabularyService vocabulary, ILogger<CouncilSpoolerService> logger, ISupervisedTaskRunner taskRunner, ILocalGptRuntimePolicyDataService runtimePolicy)
    {
        this.vocabulary = vocabulary;
        this.logger = logger;
        this.taskRunner = taskRunner;
        this.runtimePolicy = runtimePolicy;
        LoadCheckpoint();
    }

    /// <summary>
    /// Occurs when changed changes or completes in <see cref="CouncilSpoolerService"/>, allowing interested callers to react without polling internal state.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Performs begin as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="result">Result value supplied to the council spooler operation and used when producing its result.</param>
    public void Begin(MultiModelCouncilResult result)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(result);
            lock (mutationGate)
            {
                runs[result.RunId] = new CouncilSpoolerSnapshot
                {
                    RunId = result.RunId,
                    ChatRunId = result.ChatRunId,
                    ProjectId = result.ProjectId, ProjectRevisionId = result.ProjectRevisionId,
                    StartedAtUtc = result.StartedAtUtc,
                    UpdatedAtUtc = DateTime.UtcNow,
                    Status = vocabulary.Get().CouncilSpoolerRunning,
                    Prompt = result.Prompt,
                    CouncilTeamKey = result.CouncilTeamKey,
                    ModelNames = [.. result.ModelNames]
                };
            }
            NotifyChanged();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(Begin)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(Begin)} failed.");
        throw;
    }
}

    /// <inheritdoc />
    public void UpdateIdentity(MultiModelCouncilResult result)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(result);
            lock (mutationGate)
            {
                if (!runs.TryGetValue(result.RunId, out var snapshot)) return;
                snapshot.ProjectId = result.ProjectId;
                snapshot.ProjectRevisionId = result.ProjectRevisionId;
                snapshot.CoordinatedSourceWork = result.CoordinatedSourceWork;
                snapshot.DevelopmentArtifactVerified = result.DevelopmentArtifactVerified;
                snapshot.UpdatedAtUtc = DateTime.UtcNow;
            }
            NotifyChanged();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Recording Council project identity failed for {RunId}.", result.RunId);
            throw;
        }
    }

    /// <summary>
    /// Performs update as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    /// <param name="round">Round value supplied to the council spooler operation and used when producing its result.</param>
    /// <param name="phase">Phase value supplied to the council spooler operation and used when producing its result.</param>
    public void Update(Guid runId, int round, string phase)
    {
    try
    {
            lock (mutationGate)
            {
                if (!runs.TryGetValue(runId, out var snapshot)) return;
                snapshot.CurrentRound = Math.Max(0, round);
                snapshot.Phase = string.IsNullOrWhiteSpace(phase) ? snapshot.Phase : phase.Trim();
                snapshot.UpdatedAtUtc = DateTime.UtcNow;
            }
            NotifyChanged();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(Update)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(Update)} failed.");
        throw;
    }
}

    /// <summary>
    /// Adds step as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    /// <param name="step">Step value supplied to the council spooler operation and used when producing its result.</param>
    public void AddStep(Guid runId, MultiModelCouncilStep step)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(step);
            lock (mutationGate)
            {
                if (!runs.TryGetValue(runId, out var snapshot)) return;
                var existing = snapshot.Steps.FindIndex(item => item.SortOrder == step.SortOrder &&
                    string.Equals(item.ModelName, step.ModelName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.Phase, step.Phase, StringComparison.OrdinalIgnoreCase));
                var copy = CloneStep(step);
                if (existing >= 0) snapshot.Steps[existing] = copy;
                else snapshot.Steps.Add(copy);
                snapshot.Steps = snapshot.Steps.OrderBy(item => item.SortOrder).TakeLast(QueryParameters.CouncilSpoolerMaximumSteps).ToList();
                snapshot.CurrentRound = Math.Max(snapshot.CurrentRound, step.Round);
                snapshot.Phase = step.Phase;
                snapshot.UpdatedAtUtc = DateTime.UtcNow;
            }
            NotifyChanged();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(AddStep)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(AddStep)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs complete as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="result">Result value supplied to the council spooler operation and used when producing its result.</param>
    /// <param name="failed">Value indicating whether failed should apply to this operation.</param>
    /// <param name="interrupted">Whether execution was interrupted rather than completed.</param>
    public void Complete(MultiModelCouncilResult result, bool failed = false, bool interrupted = false)
    {
    try
    {
            ArgumentNullException.ThrowIfNull(result);
            lock (mutationGate)
            {
                if (!runs.TryGetValue(result.RunId, out var snapshot))
                {
                    snapshot = new CouncilSpoolerSnapshot { RunId = result.RunId, StartedAtUtc = result.StartedAtUtc };
                    runs[result.RunId] = snapshot;
                }
                snapshot.ChatRunId = result.ChatRunId;
                snapshot.ProjectId = result.ProjectId;
                snapshot.ProjectRevisionId = result.ProjectRevisionId;
                snapshot.CoordinatedSourceWork = result.CoordinatedSourceWork;
                snapshot.DevelopmentArtifactVerified = result.DevelopmentArtifactVerified;
                snapshot.Status = interrupted ? runtimePolicy.GetString("CouncilSpoolerInterrupted") :
                    failed ? vocabulary.Get().CouncilSpoolerFailed : vocabulary.Get().CouncilSpoolerCompleted;
                snapshot.CompletedAtUtc = result.CompletedAtUtc ?? DateTime.UtcNow;
                snapshot.UpdatedAtUtc = DateTime.UtcNow;
                snapshot.FinalAnswer = result.FinalAnswer;
                snapshot.ArtifactLinks = result.Artifacts.Where(item => item.MissingRequirements.Count == 0)
                    .Select(item => item.DownloadUrl).Where(url => url?.StartsWith("/__artifacts/", StringComparison.Ordinal) == true)
                    .Distinct(StringComparer.Ordinal).ToList();
                snapshot.Warnings = [.. result.Warnings];
                snapshot.ModelNames = [.. result.ModelNames];
                snapshot.CouncilTeamKey = result.CouncilTeamKey;
                snapshot.Prompt = result.Prompt;
                snapshot.Steps = result.Steps.OrderBy(item => item.SortOrder).TakeLast(QueryParameters.CouncilSpoolerMaximumSteps).Select(CloneStep).ToList();
            }
            NotifyChanged();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(Complete)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(Complete)} failed.");
        throw;
    }
}

    /// <summary>
    /// Retrieves snapshots as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="includeCompleted">Value indicating whether include completed should apply to this operation.</param>
    /// <param name="take">Take value supplied to the council spooler operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    public IReadOnlyList<CouncilSpoolerSnapshot> GetSnapshots(bool includeCompleted = true, int take = 0)
    {
    try
    {
            lock (mutationGate)
            {
                return runs.Values
                    .Where(item => includeCompleted || item.Status == vocabulary.Get().CouncilSpoolerRunning)
                    .OrderByDescending(item => item.Status == vocabulary.Get().CouncilSpoolerRunning)
                    .ThenByDescending(item => item.UpdatedAtUtc)
                    .Take(Math.Clamp(take <= 0 ? QueryParameters.CouncilSpoolerDefault : take, 1, QueryParameters.CouncilSpoolerMaximum))
                    .Select(CloneSnapshot)
                    .ToList();
            }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(GetSnapshots)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(GetSnapshots)} failed.");
        throw;
    }
}

    /// <summary>Reads bounded Council run headers without cloning transcripts or thinking buffers.</summary>
    /// <param name="take">Maximum number of recent run headers.</param>
    /// <returns>Retained Council headers ordered by status and update time.</returns>
    public IReadOnlyList<CouncilSpoolerRunSummary> GetRecentSummaries(int take = 50)
    {
        try
        {
            lock (mutationGate)
            {
                var running = vocabulary.Get().CouncilSpoolerRunning;
                return runs.Values.OrderByDescending(item => item.Status == running)
                    .ThenByDescending(item => item.UpdatedAtUtc)
                    .Take(Math.Clamp(take, 1, QueryParameters.CouncilSpoolerMaximum))
                    .Select(item => new CouncilSpoolerRunSummary
                    {
                        RunId = item.RunId, ChatRunId = item.ChatRunId, StartedAtUtc = item.StartedAtUtc,
                        ProjectId = item.ProjectId, ProjectRevisionId = item.ProjectRevisionId,
                        CoordinatedSourceWork = item.CoordinatedSourceWork, DevelopmentArtifactVerified = item.DevelopmentArtifactVerified,
                        Status = item.Status, Phase = item.Phase, CouncilTeamKey = item.CouncilTeamKey, RecordedStepCount = item.Steps.Count
                    }).ToList();
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilSpoolerService.GetRecentSummaries failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<CouncilRunStepSummary> GetRunStepSummaries(Guid runId)
    {
        try
        {
            lock (mutationGate)
            {
                if (!runs.TryGetValue(runId, out var snapshot)) return [];
                return snapshot.Steps.OrderBy(step => step.SortOrder).Select(step => new CouncilRunStepSummary(
                    step.SortOrder, step.Round, step.Phase, step.Role, step.ModelName, step.StartedAtUtc,
                    step.CompletedAtUtc, step.DurationSeconds, step.EffectiveMaxContextTokens,
                    step.EffectiveMaxOutputTokens, step.IsInfrastructureFailure, step.Error ?? string.Empty)
                    { FunctionActivity = ReadGatewayActivity(step) }).ToList();
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading recorded Council step metadata failed for {RunId}.", runId);
            throw;
        }
    }

    /// <summary>Projects only the registered gateway receipt identity, never untrusted model-generated function prose.</summary>
    /// <param name="step">Stored coordinator step.</param>
    /// <returns>Exact function name and status, or empty for any other step.</returns>
    private string ReadGatewayActivity(MultiModelCouncilStep step)
    {
        if (step.ModelName != "LocalGPT DXFunction gateway" || string.IsNullOrWhiteSpace(step.FileWorkReceiptJson)) return string.Empty;
        try
        {
            using var json = JsonDocument.Parse(step.FileWorkReceiptJson);
            if (json.RootElement.TryGetProperty("FunctionName", out var name) && name.ValueKind == JsonValueKind.String &&
                json.RootElement.TryGetProperty("Status", out var status) && status.ValueKind == JsonValueKind.String)
                return $"{name.GetString()} · {status.GetString()}";
            return string.Empty;
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Invalid retained coordinator receipt at step {Step}.", step.SortOrder);
            return string.Empty;
        }
    }

    /// <summary>Reads compact member outcomes of recent retained runs without cloning transcripts or thinking buffers.</summary>
    /// <param name="takeRuns">Maximum number of recent runs to read.</param>
    /// <param name="excludeRunId">Run to leave out, normally the run that asks for evidence.</param>
    /// <returns>One outcome per retained member step, newest runs first.</returns>
    public IReadOnlyList<CouncilMemberOutcome> GetMemberOutcomes(int takeRuns, Guid? excludeRunId = null)
    {
        try
        {
            if (takeRuns <= 0)
                return [];

            lock (mutationGate)
            {
                return runs.Values
                    .Where(item => excludeRunId is not Guid excluded || item.RunId != excluded)
                    .OrderByDescending(item => item.UpdatedAtUtc)
                    .Take(Math.Clamp(takeRuns, 1, QueryParameters.CouncilSpoolerMaximum))
                    .SelectMany(item => item.Steps.Where(step => !step.IsInfrastructureFailure).Select(step => new CouncilMemberOutcome
                    {
                        RunId = item.RunId,
                        CouncilTeamKey = item.CouncilTeamKey,
                        ModelName = step.ModelName,
                        Role = step.Role,
                        Round = step.Round,
                        Succeeded = string.IsNullOrWhiteSpace(step.Error) && !string.IsNullOrWhiteSpace(step.VisibleContent),
                        Failed = !string.IsNullOrWhiteSpace(step.Error),
                        HostUnreachable = step.HostUnreachable,
                        AnswerGap = step.RepetitionWatchdogStopped ? GoalMemberFailureKind.RepetitionWatchdog
                            : !step.HostUnreachable && string.IsNullOrWhiteSpace(step.Error) && string.IsNullOrWhiteSpace(step.VisibleContent)
                                ? GoalMemberFailureKind.EmptyAnswer : null,
                        DurationSeconds = step.DurationSeconds
                    }))
                    .ToList();
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading retained Council member outcomes failed.");
            throw;
        }
    }

    /// <summary>
    /// Retrieves a Council run snapshot for the selected run, including retained step evidence.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    /// <returns>The council spooler snapshot produced by the operation.</returns>
    public CouncilSpoolerSnapshot? GetSnapshot(Guid runId)
    {
    try
    {
            lock (mutationGate)
                return runs.TryGetValue(runId, out var snapshot) ? CloneSnapshot(snapshot) : null;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(GetSnapshot)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(GetSnapshot)} failed.");
        throw;
    }
}

    /// <inheritdoc />
    public IReadOnlyList<CouncilSpoolerSnapshot> GetChatSnapshots(Guid chatRunId)
    {
        try
        {
            lock (mutationGate)
                return runs.Values.Where(item => item.RunId == chatRunId || item.ChatRunId == chatRunId)
                    .OrderBy(item => item.StartedAtUtc).ThenBy(item => item.RunId)
                    .Select(CloneSnapshot).ToList();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading correlated Council spool evidence failed for chat {ChatRunId}.", chatRunId);
            throw;
        }
    }

    /// <summary>
    /// Performs notify changed as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    private void NotifyChanged()
    {
        try
        {
            var listeners = Changed?.GetInvocationList().Cast<Action>().ToArray() ?? [];
            foreach (var listener in listeners)
            {
                try { listener(); }
                catch (Exception ex) { logger.LogDebug(ex, "A Council spooler UI listener disconnected."); }
            }
            SchedulePersist();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilSpoolerService.NotifyChanged failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Performs schedule persist as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    private void SchedulePersist()
    {
    try
    {
            CancellationTokenSource? previous;
            CancellationToken token;
            lock (mutationGate)
            {
                if (disposed) return;
                previous = pendingPersist;
                pendingPersist = new CancellationTokenSource();
                token = pendingPersist.Token;
                Interlocked.Increment(ref checkpointVersion);
            }
            previous?.Cancel();
            previous?.Dispose();
            taskRunner.Run(nameof(CouncilSpoolerService), nameof(PersistAfterDelayAsync), PersistAfterDelayAsync, token);
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(SchedulePersist)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(SchedulePersist)} failed.");
        throw;
    }
}

    /// <summary>
    /// Persists after delay as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task PersistAfterDelayAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(TimingParameters.CouncilSpoolerPersistenceDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            PersistCheckpoint(cancellationToken);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { logger.LogWarning(ex, "Could not persist the bounded Council spooler checkpoint."); }
    }

    private void PersistCheckpoint(CancellationToken cancellationToken)
    {
        try
        {
            lock (persistenceGate)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var version = Interlocked.Read(ref checkpointVersion);
                if (version == persistedVersion) return;
                var snapshots = GetSnapshots(includeCompleted: true, take: QueryParameters.CouncilSpoolerCheckpointCount);
                Directory.CreateDirectory(Path.GetDirectoryName(CheckpointPath)!);
                var temporary = CheckpointPath + ".tmp";
                using (var stream = File.Create(temporary))
                    JsonSerializer.Serialize(stream, snapshots, JsonOptions);
                cancellationToken.ThrowIfCancellationRequested();
                File.Move(temporary, CheckpointPath, overwrite: true);
                persistedVersion = version;
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilSpoolerService.PersistCheckpoint failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Loads checkpoint as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    private void LoadCheckpoint()
    {
        try
        {
            if (!File.Exists(CheckpointPath)) return;
            using var stream = File.OpenRead(CheckpointPath);
            var saved = JsonSerializer.Deserialize<List<CouncilSpoolerSnapshot>>(stream, JsonOptions) ?? [];
            foreach (var snapshot in saved.Take(QueryParameters.CouncilSpoolerCheckpointCount))
            {
                // A process restart cannot keep the actual model task alive. Preserve the transcript and
                // mark previously-running checkpoints as failed/recoverable context instead of pretending.
                if (snapshot.Status == vocabulary.Get().CouncilSpoolerRunning)
                {
                    snapshot.Status = runtimePolicy.GetString("CouncilSpoolerInterrupted");
                    snapshot.CompletedAtUtc ??= DateTime.UtcNow;
                    snapshot.Warnings.Add("The LocalGPT process restarted. The saved transcript remains rejoinable, but the former in-flight model call cannot be resumed automatically.");
                }
                runs[snapshot.RunId] = snapshot;
            }
        }
        catch (Exception ex) { logger.LogWarning(ex, "Could not load the previous Council spooler checkpoint; active database and chat memory remain unchanged."); }
    }

    /// <summary>
    /// Performs clone snapshot as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="source">Source value supplied to the council spooler operation and used when producing its result.</param>
    /// <returns>The council spooler snapshot produced by the operation.</returns>
    private CouncilSpoolerSnapshot CloneSnapshot(CouncilSpoolerSnapshot source) {
    try
    {
        return new()
    {
        RunId = source.RunId,
        ChatRunId = source.ChatRunId,
        ProjectId = source.ProjectId, ProjectRevisionId = source.ProjectRevisionId,
        CoordinatedSourceWork = source.CoordinatedSourceWork, DevelopmentArtifactVerified = source.DevelopmentArtifactVerified,
        StartedAtUtc = source.StartedAtUtc,
        UpdatedAtUtc = source.UpdatedAtUtc,
        CompletedAtUtc = source.CompletedAtUtc,
        Status = source.Status,
        CurrentRound = source.CurrentRound,
        Phase = source.Phase,
        Prompt = source.Prompt,
        CouncilTeamKey = source.CouncilTeamKey,
        ModelNames = [.. source.ModelNames],
        Steps = source.Steps.Select(CloneStep).ToList(),
        FinalAnswer = source.FinalAnswer,
        ArtifactLinks = [.. source.ArtifactLinks ?? []],
        Warnings = [.. source.Warnings]
    };
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(CloneSnapshot)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(CloneSnapshot)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs clone step as part of the council spooler service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="source">Source value supplied to the council spooler operation and used when producing its result.</param>
    /// <returns>The multi model council step produced by the operation.</returns>
    private MultiModelCouncilStep CloneStep(MultiModelCouncilStep source) {
    try
    {
        return new()
    {
        SortOrder = source.SortOrder,
        Round = source.Round,
        Phase = source.Phase,
        ModelName = source.ModelName,
        ProviderName = source.ProviderName,
        ProviderEndpoint = source.ProviderEndpoint,
        ProviderModelName = source.ProviderModelName,
        CouncilMembers = [.. source.CouncilMembers],
        Role = source.Role,
        HardwareLane = source.HardwareLane,
        HardwareKind = source.HardwareKind,
        HardwareIndex = source.HardwareIndex,
        EffectiveLoadPercent = source.EffectiveLoadPercent,
        EffectiveMaxOutputTokens = source.EffectiveMaxOutputTokens,
        EffectiveMaxContextTokens = source.EffectiveMaxContextTokens,
        Content = source.Content,
        VisibleContent = source.VisibleContent,
        VisibleContentHtmlEncoded = source.VisibleContentHtmlEncoded,
        FileWorkInstruction = source.FileWorkInstruction,
        FileWorkReceiptJson = source.FileWorkReceiptJson,
        ProjectContext = source.ProjectContext,
        VerifiedWorkspaceReadMetadataJson = source.VerifiedWorkspaceReadMetadataJson,
        WorkflowStepKey = source.WorkflowStepKey,
        WorkflowRevision = source.WorkflowRevision,
        XRoundCause = source.XRoundCause,
        Thinking = source.Thinking,
        StartedAtUtc = source.StartedAtUtc,
        CompletedAtUtc = source.CompletedAtUtc,
        DurationSeconds = source.DurationSeconds,
        Error = source.Error,
        RecoveryTargetModelName = source.RecoveryTargetModelName,
        RepetitionWatchdogStopped = source.RepetitionWatchdogStopped,
        HostUnreachable = source.HostUnreachable
    };
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(CloneStep)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(CloneStep)} failed.");
        throw;
    }
}

    /// <summary>
    /// Releases resources owned by <see cref="CouncilSpoolerService"/> and leaves the council spooler workflow in a safely disposed state.
    /// </summary>
    public void Dispose()
    {
    try
    {
            CancellationTokenSource? pending;
            lock (mutationGate)
            {
                if (disposed) return;
                disposed = true;
                pending = pendingPersist;
                pendingPersist = null;
            }
            pending?.Cancel();
            pending?.Dispose();
            // A completed Council may still have a delayed write when the host stops.
            try { PersistCheckpoint(CancellationToken.None); }
            catch (Exception ex) { logger.LogWarning(ex, "Could not flush the bounded Council spooler checkpoint on shutdown."); }
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(Dispose)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(CouncilSpoolerService)}.{nameof(Dispose)} failed.");
        throw;
    }
}
}
