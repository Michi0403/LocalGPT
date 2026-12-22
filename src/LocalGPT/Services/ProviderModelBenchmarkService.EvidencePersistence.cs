using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>
/// Durable local benchmark evidence persistence. The benchmark UI keeps bounded render projections in memory while
/// full task streams are written beneath the LocalGPT user-data directory and loaded only when a developer asks for them.
/// </summary>
public sealed partial class ProviderModelBenchmarkService
{
    /// <summary>
    /// Defines the benchmark evidence schema version constant used by <see cref="ProviderModelBenchmarkService"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const int BenchmarkEvidenceSchemaVersion = 4;
    /// <summary>
    /// Defines the benchmark evidence report file name constant used by <see cref="ProviderModelBenchmarkService"/> so callers and internal logic share the same stable value.
    /// </summary>
    private const string BenchmarkEvidenceReportFileName = "report.json";
    private const string BenchmarkEvidencePlanFileName = "plan.json";

    /// <summary>
    /// Gets the benchmark evidence JSON options value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The benchmark evidence JSON options value exposed by <see cref="ProviderModelBenchmarkService"/>.</value>
    private JsonSerializerOptions BenchmarkEvidenceJsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// Gets the benchmark evidence root value that forms part of the provider model benchmark state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The benchmark evidence root value exposed by <see cref="ProviderModelBenchmarkService"/>.</value>
    private string BenchmarkEvidenceRoot { get; } = LocalGptApplicationDataPaths.ResolveUserPath("BenchmarkEvidence");

    /// <summary>
    /// Retrieves stored evidence as part of the provider model benchmark service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public Task<IReadOnlyList<ProviderModelBenchmarkStoredEvidence>> GetStoredEvidenceAsync(
        int maxCount = 20,
        CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var root = BenchmarkEvidenceRoot;
            if (!Directory.Exists(root))
                return Task.FromResult<IReadOnlyList<ProviderModelBenchmarkStoredEvidence>>([]);

            var boundedCount = Math.Clamp(maxCount, 1, BenchmarkParameters.MaximumPersistedEvidenceItems);
            var results = new List<ProviderModelBenchmarkStoredEvidence>();
            foreach (var directory in new DirectoryInfo(root)
                .EnumerateDirectories()
                .OrderByDescending(item => item.LastWriteTimeUtc))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Guid.TryParseExact(directory.Name, "N", out var runId))
                    continue;

                FileInfo? evidenceFile = new(Path.Combine(directory.FullName, BenchmarkEvidenceReportFileName));
                if (!evidenceFile.Exists)
                    evidenceFile = new FileInfo(Path.Combine(directory.FullName, BenchmarkEvidencePlanFileName));
                if (!evidenceFile.Exists)
                    evidenceFile = directory.EnumerateFiles("task-*.json").MaxBy(file => file.LastWriteTimeUtc);
                if (evidenceFile is null)
                    continue;

                results.Add(new ProviderModelBenchmarkStoredEvidence
                {
                    RunId = runId,
                    StoredAtUtc = new DateTimeOffset(evidenceFile.LastWriteTimeUtc, TimeSpan.Zero),
                    ByteLength = evidenceFile.Length
                });
                if (results.Count >= boundedCount)
                    break;
            }

            return Task.FromResult<IReadOnlyList<ProviderModelBenchmarkStoredEvidence>>(results);
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Enumerating stored provider benchmark evidence was cancelled.");
            else
                logger.LogWarning(exception, "Stored provider benchmark evidence could not be enumerated.");
            throw;
        }
    }

    /// <inheritdoc />
    public Task PersistCalibrationPlanAsync(ProviderModelBenchmarkReport report, ProviderModelBenchmarkRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var parameters = BenchmarkParameters;
            var maximumContext = Math.Clamp(request.MaximumContextTokens, catalog.MinContextTokens, catalog.MaxContextTokens);
            var maximumOutput = Math.Clamp(request.MaximumOutputTokens, catalog.MinOutputTokens, catalog.MaxOutputTokens);
            var taskLimit = Math.Clamp(request.MaxTasks, parameters.MinimumTasks, parameters.MaximumTasks);
            var profiles = request.Targets.Where(target => target.SupportsBenchmark).ToDictionary(
                target => target.SelectionKey,
                target => BuildProfiles(target, request, Math.Max(1, request.MaxProfilesPerModel), maximumContext, maximumOutput),
                StringComparer.OrdinalIgnoreCase);
            return PersistPlanAsync(report, BuildTasks(request).Take(taskLimit), profiles, cancellationToken);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.PersistCalibrationPlanAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private Task PersistPlanAsync(ProviderModelBenchmarkReport report, IEnumerable<BenchmarkTask> tasks,
        IReadOnlyDictionary<string, IReadOnlyList<BenchmarkProfile>> profiles, CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            report.Disposition = ProviderBenchmarkRunDisposition.Running;
            report.PlannedTasksPerProfile = tasks.Select(task => task.Name).ToList();
            report.PlannedProfiles = profiles.SelectMany(target => target.Value.Select(profile =>
                new ProviderBenchmarkPlannedProfile(target.Key, profile.Name, profile.ContextTokens, profile.OutputTokens, profile.OllamaNumGpu)))
                .ToList();
            return WriteArchiveAsync(report, BenchmarkEvidencePlanFileName);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.PersistPlanAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Loads stored evidence as part of the provider model benchmark service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<ProviderModelBenchmarkReport?> LoadStoredEvidenceAsync(
        Guid runId,
        CancellationToken cancellationToken = default)
    {
        if (runId == Guid.Empty)
            return null;

        try
        {
            var runDirectory = GetRunEvidenceDirectory(runId);
            if (!Directory.Exists(runDirectory))
                return null;

            var report = await ReadStoredReportAsync(runId, cancellationToken).ConfigureAwait(false);
            if (report is null)
            {
                var recovered = new ProviderModelBenchmarkReport { RunId = runId, StartedAtUtc = default };
                await RecoverUnlinkedTasksAsync(recovered, cancellationToken).ConfigureAwait(false);
                if (recovered.UnlinkedTasks is not { Count: > 0 })
                    return null;
                recovered.Warnings.Add("Only standalone task files survived. The original plan and terminal outcome are unknown.");
                return recovered;
            }
            await RecoverUnlinkedTasksAsync(report, cancellationToken).ConfigureAwait(false);
            nutsAssessment.AnnotateRoleEvidence(report, !string.IsNullOrEmpty(report.NutsHeldOutScenarioSha256));
            return report;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Loading stored provider benchmark evidence {BenchmarkRunId} was cancelled.", runId);
            else
                logger.LogWarning(exception, "Stored provider benchmark evidence {BenchmarkRunId} could not be loaded.", runId);
            throw;
        }
    }

    private async Task<ProviderModelBenchmarkReport?> ReadStoredReportAsync(Guid runId, CancellationToken cancellationToken)
    {
        try
        {
            var terminal = await ReadArchiveAsync(runId, BenchmarkEvidenceReportFileName, cancellationToken).ConfigureAwait(false);
            if (terminal is not null)
                return terminal;

            var plan = await ReadArchiveAsync(runId, BenchmarkEvidencePlanFileName, cancellationToken).ConfigureAwait(false);
            if (plan is not null && liveSessions.GetSummary(plan.OwningCouncilRunId ?? runId)?.IsRunning != true)
            {
                plan.Disposition = ProviderBenchmarkRunDisposition.Interrupted;
                plan.Warnings.Add("The saved plan has no terminal report. The interruption time and cause are unknown.");
            }
            return plan;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.ReadStoredReportAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<CouncilSpoolerSnapshot?> LoadStoredTranscriptAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (runId == Guid.Empty || !Directory.Exists(GetRunEvidenceDirectory(runId)))
                return null;

            var report = await ReadStoredReportAsync(runId, cancellationToken).ConfigureAwait(false);
            var caseFileCount = 0;
            if (string.IsNullOrWhiteSpace(report?.LiveTranscript))
            {
                foreach (var _ in Directory.EnumerateFiles(GetRunEvidenceDirectory(runId), "task-*.json"))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    caseFileCount++;
                }
            }
            if (report is null && caseFileCount == 0)
                return null;

            var status = report?.Disposition?.ToString() ?? "Unknown";
            var title = string.IsNullOrWhiteSpace(report?.NutsScenarioName) ? "Provider benchmark" : "NUTS benchmark";
            var completed = report is not null && report.CompletedAtUtc != default ? report.CompletedAtUtc.UtcDateTime : (DateTime?)null;
            var started = report?.StartedAtUtc.UtcDateTime ?? default;
            var transcript = report?.LiveTranscript;
            if (string.IsNullOrWhiteSpace(transcript))
            {
                var evidence = new StringBuilder()
                    .AppendLine($"## {title} evidence")
                    .AppendLine()
                    .AppendLine($"Run `{runId:N}` · **{status}**")
                    .AppendLine()
                    .AppendLine($"- {caseFileCount:N0} saved case evidence files");
                if (report is not null)
                    evidence.AppendLine($"- {report.Targets.Count:N0} provider routes in the aggregate report");
                if (report?.EffectiveTargets is { } routes)
                    evidence.AppendLine($"- {routes.Count:N0} planned provider routes");
                if (report?.PlannedProfiles is { } profiles && report.PlannedTasksPerProfile is { } tasks)
                    evidence.AppendLine($"- {(long)profiles.Count * tasks.Count:N0} planned cases across {profiles.Count:N0} profiles");
                if (report is not null)
                {
                    foreach (var warning in report.Warnings.Take(10))
                        evidence.AppendLine($"- {System.Net.WebUtility.HtmlEncode(warning)}");
                }
                evidence.AppendLine().AppendLine("Open saved benchmark audit evidence to inspect provider profiles and individual cases.");
                transcript = evidence.ToString();
            }
            return new CouncilSpoolerSnapshot
            {
                RunId = runId,
                StartedAtUtc = started,
                UpdatedAtUtc = completed ?? started,
                CompletedAtUtc = completed,
                IsProviderBenchmark = true,
                Phase = title,
                Status = status,
                FinalAnswer = transcript
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.LoadStoredTranscriptAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<Stream?> OpenStoredEvidenceExportAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        var report = await LoadStoredEvidenceAsync(runId, cancellationToken).ConfigureAwait(false);
        if (report is null)
            return null;

        var stream = new MemoryStream();
        try
        {
            await JsonSerializer.SerializeAsync(stream, new
            {
                SchemaVersion = BenchmarkEvidenceSchemaVersion,
                ExportedAtUtc = DateTimeOffset.UtcNow,
                Coverage = new ProviderModelBenchmarkCoverageSnapshot(report),
                Report = report
            }, BenchmarkEvidenceJsonOptions, cancellationToken).ConfigureAwait(false);
            stream.Position = 0;
            return stream;
        }
        catch
        {
            logger.LogError("ProviderModelBenchmarkService.OpenStoredEvidenceExportAsync failed.");

            stream.Dispose();
            throw;
        }
    }

    private async Task<ProviderModelBenchmarkReport?> ReadArchiveAsync(
        Guid runId, string fileName, CancellationToken cancellationToken)
    {
        try
        {
            var stream = new FileStream(
                Path.Combine(GetRunEvidenceDirectory(runId), fileName),
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read | FileShare.Delete,
                bufferSize: BenchmarkParameters.EvidenceStreamBufferBytes,
                options: FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var configuredStreamAsyncDisposal = stream.ConfigureAwait(false);
            var archive = await JsonSerializer.DeserializeAsync<ProviderModelBenchmarkEvidenceArchive>(
                stream,
                BenchmarkEvidenceJsonOptions,
                cancellationToken).ConfigureAwait(false);
            return archive is { SchemaVersion: > 0 } && archive.Report?.RunId == runId ? archive.Report : null;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Stored provider benchmark evidence {BenchmarkRunId}/{EvidenceFile} is not valid JSON.", runId, fileName);
            return null;
        }
    }

    /// <summary>Finds finished task writes omitted from the saved aggregate and retains their original evidence IDs.</summary>
    private async Task RecoverUnlinkedTasksAsync(ProviderModelBenchmarkReport report, CancellationToken cancellationToken)
    {
        try
        {
            var linked = report.Targets.SelectMany(target => target.Profiles).SelectMany(profile => profile.Tasks)
                .Select(task => task.EvidenceArtifactId).ToHashSet(StringComparer.Ordinal);
            var recovered = new List<ProviderBenchmarkUnlinkedTask>();
            foreach (var path in Directory.EnumerateFiles(GetRunEvidenceDirectory(report.RunId), "task-*.json").Order(StringComparer.Ordinal))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var artifactId = $"{report.RunId:N}/{Path.GetFileName(path)}";
                if (linked.Contains(artifactId))
                    continue;
                var task = await LoadTaskEvidenceAsync(artifactId, cancellationToken).ConfigureAwait(false);
                if (task is null || task.RunId != report.RunId)
                    continue;
                recovered.Add(new ProviderBenchmarkUnlinkedTask(task.TargetSelectionKey, task.ProfileName, task.TaskOrdinal,
                    new ProviderModelBenchmarkTaskResult
                    {
                        TaskName = task.TaskName,
                        PlannedProfile = task.PlannedProfile,
                        Attempts = task.Attempts,
                        EvidenceArtifactId = artifactId,
                        AttemptCount = task.AttemptCount,
                        Succeeded = task.Succeeded,
                        AnswerCorrect = task.AnswerCorrect,
                        NutsResponseFormatValid = task.NutsResponseFormatValid,
                        NutsAnswerCorrect = task.NutsAnswerCorrect,
                        Failure = task.Failure,
                        ResponseCompleted = task.ResponseCompleted,
                        QualityScore = task.QualityScore,
                        TokensPerSecond = task.TokensPerSecond,
                        TotalMilliseconds = task.TotalMilliseconds,
                        Error = task.Error
                    }));
            }
            report.UnlinkedTasks = recovered;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Could not reconcile unlinked task artifacts for benchmark run {RunId}.", report.RunId);
            report.Warnings.Add("Some task evidence could not be reconciled with this saved report.");
        }
    }

    /// <summary>
    /// Loads task evidence as part of the provider model benchmark service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<ProviderModelBenchmarkTaskEvidenceArchive?> LoadTaskEvidenceAsync(
        string artifactId,
        CancellationToken cancellationToken = default)
    {
        if (!TryResolveTaskEvidencePath(artifactId, out var path))
            return null;

        try
        {
            if (!File.Exists(path))
                return null;
            var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: BenchmarkParameters.EvidenceStreamBufferBytes,
                options: FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var configuredStreamAsyncDisposal = stream.ConfigureAwait(false);
            return await JsonSerializer.DeserializeAsync<ProviderModelBenchmarkTaskEvidenceArchive>(
                stream,
                BenchmarkEvidenceJsonOptions,
                cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException exception)
        {
            logger.LogWarning(exception, "Stored provider benchmark task evidence {ArtifactId} is not valid JSON.", artifactId);
            return null;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Loading stored provider benchmark task evidence {ArtifactId} was cancelled.", artifactId);
            else
                logger.LogWarning(exception, "Stored provider benchmark task evidence {ArtifactId} could not be loaded.", artifactId);
            throw;
        }
    }

    /// <summary>
    /// Attempts to persist full task evidence as part of the provider model benchmark service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    /// <param name="model">Model value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <param name="profileName">Profile name value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <param name="taskOrdinal">Task ordinal value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <param name="taskPrompt">Task prompt value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <param name="providerTrace">Provider trace value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <param name="responseText">Response text value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <param name="taskResult">Task result value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private async Task<string> TryPersistFullTaskEvidenceAsync(
        Guid runId,
        ProviderModelReference model,
        string profileName,
        int taskOrdinal,
        string taskPrompt,
        string providerTrace,
        string responseText,
        ProviderModelBenchmarkTaskResult taskResult)
    {
        try
        {
            var runDirectory = GetRunEvidenceDirectory(runId);
            Directory.CreateDirectory(runDirectory);
            var profileIdentity = taskResult.PlannedProfile is { } planned
                ? JsonSerializer.SerializeToUtf8Bytes(planned)
                : Encoding.UTF8.GetBytes(profileName ?? string.Empty);
            var profileHash = Convert.ToHexStringLower(SHA256.HashData(profileIdentity));
            var fileName = $"task-{model.StableId}-{profileHash}-{Math.Max(1, taskOrdinal):00}.json";
            var finalPath = Path.Combine(runDirectory, fileName);
            var tempPath = finalPath + $".{Guid.NewGuid():N}.tmp";
            var archive = new ProviderModelBenchmarkTaskEvidenceArchive
            {
                SchemaVersion = BenchmarkEvidenceSchemaVersion,
                RunId = runId,
                CapturedAtUtc = DateTimeOffset.UtcNow,
                TargetStableId = model.StableId,
                TargetSelectionKey = model.SelectionKey,
                ProfileName = profileName ?? string.Empty,
                TaskOrdinal = Math.Max(1, taskOrdinal),
                TaskName = taskResult.TaskName,
                PlannedProfile = taskResult.PlannedProfile,
                Attempts = taskResult.Attempts,
                TaskPrompt = taskPrompt ?? string.Empty,
                ProviderTrace = providerTrace ?? string.Empty,
                ResponseText = responseText ?? string.Empty,
                ResponseCompleted = taskResult.ResponseCompleted,
                AnswerCorrect = taskResult.AnswerCorrect,
                Failure = taskResult.Failure,
                Succeeded = taskResult.Succeeded,
                QualityScore = taskResult.QualityScore,
                NutsResponseFormatValid = taskResult.NutsResponseFormatValid,
                NutsAnswerCorrect = taskResult.NutsAnswerCorrect,
                TokensPerSecond = taskResult.TokensPerSecond,
                TotalMilliseconds = taskResult.TotalMilliseconds,
                AttemptCount = taskResult.AttemptCount,
                Error = taskResult.Error
            };

            await WriteJsonAtomicallyAsync(tempPath, finalPath, archive).ConfigureAwait(false);
            return $"{runId:N}/{fileName}";
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Full provider benchmark task evidence could not be stored for run {BenchmarkRunId}, model {ModelIdentity}, profile {ProfileName}, task {TaskOrdinal}.",
                runId,
                model.StableId,
                profileName,
                taskOrdinal);
            return string.Empty;
        }
    }

    /// <summary>
    /// Attempts to persist benchmark evidence as part of the provider model benchmark service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="report">Report value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    public async Task TryPersistBenchmarkEvidenceAsync(ProviderModelBenchmarkReport report)
    {
        try
        {
            if (report.RunId == Guid.Empty)
                return;
            await WriteArchiveAsync(report, BenchmarkEvidenceReportFileName).ConfigureAwait(false);
            logger.LogInformation(
                "Stored provider benchmark audit evidence {BenchmarkRunId} under LocalGPT user data with {TargetCount} target(s).",
                report.RunId,
                report.Targets.Count);
        }
        catch (Exception exception)
        {
            // Evidence persistence must never convert a completed benchmark into a failed benchmark. It is an audit side effect,
            // not a configuration write or provider measurement.
            logger.LogWarning(exception, "Provider benchmark audit evidence {BenchmarkRunId} could not be stored.", report.RunId);
        }
    }

    private Task WriteArchiveAsync(ProviderModelBenchmarkReport report, string fileName)
    {
        try
        {
            var runDirectory = GetRunEvidenceDirectory(report.RunId);
            Directory.CreateDirectory(runDirectory);
            var finalPath = Path.Combine(runDirectory, fileName);
            return WriteJsonAtomicallyAsync(finalPath + $".{Guid.NewGuid():N}.tmp", finalPath, new ProviderModelBenchmarkEvidenceArchive
            {
                SchemaVersion = BenchmarkEvidenceSchemaVersion,
                StoredAtUtc = DateTimeOffset.UtcNow,
                Report = report
            });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.WriteArchiveAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Writes JSON atomically as part of the provider model benchmark service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <typeparam name="T">Type used for t values handled by <see cref="ProviderModelBenchmarkService"/>.</typeparam>
    /// <param name="tempPath">Temp path value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <param name="finalPath">Final path value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <param name="payload">Payload value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task WriteJsonAtomicallyAsync<T>(string tempPath, string finalPath, T payload)
    {
        try
        {
            {
                var stream = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: BenchmarkParameters.EvidenceStreamBufferBytes,
                    options: FileOptions.Asynchronous | FileOptions.SequentialScan);
                await using var configuredStreamAsyncDisposal = stream.ConfigureAwait(false);
                await JsonSerializer.SerializeAsync(
                    stream,
                    payload,
                    BenchmarkEvidenceJsonOptions,
                    CancellationToken.None).ConfigureAwait(false);
                await stream.FlushAsync(CancellationToken.None).ConfigureAwait(false);
            }
            File.Move(tempPath, finalPath, overwrite: true);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Atomic provider benchmark evidence write failed for {EvidencePath}.", finalPath);
            throw;
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception cleanupException)
            {
                logger.LogDebug(cleanupException, "Temporary provider benchmark evidence file cleanup failed for {TemporaryEvidencePath}.", tempPath);
            }
        }
    }

    /// <summary>
    /// Retrieves run evidence directory as part of the provider model benchmark service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="runId">Identifier of the run to use for this operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private string GetRunEvidenceDirectory(Guid runId)
    {
        try
        {
            return Path.Combine(BenchmarkEvidenceRoot, runId.ToString("N"));
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving benchmark evidence directory for run {BenchmarkRunId} failed.", runId);
            throw;
        }
    }

    /// <summary>
    /// Attempts to resolve task evidence path as part of the provider model benchmark service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="artifactId">Identifier of the artifact to use for this operation.</param>
    /// <param name="path">Path value supplied to the provider model benchmark operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool TryResolveTaskEvidencePath(string? artifactId, out string path)
    {
        try
        {
            path = string.Empty;
            if (string.IsNullOrWhiteSpace(artifactId))
                return false;
            var normalized = artifactId.Replace('\\', '/').Trim('/');
            var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !Guid.TryParseExact(parts[0], "N", out var runId))
                return false;
            var fileName = parts[1];
            if (!fileName.StartsWith("task-", StringComparison.Ordinal) ||
                !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
                fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !string.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
                return false;
            path = Path.Combine(GetRunEvidenceDirectory(runId), fileName);
            return true;
        }
        catch (Exception exception)
        {
            path = string.Empty;
            logger.LogWarning(exception, "Resolving provider benchmark task evidence path failed for artifact {ArtifactId}.", artifactId);
            return false;
        }
    }
}
