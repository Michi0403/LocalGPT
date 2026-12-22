using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Reconciles postponed direct provider cases without editing the original evidence.</summary>
public sealed partial class ProviderModelBenchmarkService
{
    private enum DirectState { Missing, Measured, Uncertain, OperationalFailure }
    private sealed record DirectLink(Guid Child, DirectBenchmarkParent Parent);

    private bool IsOperationalFailure(ProviderBenchmarkTaskFailure? failure)
    {
        try
        {
            return failure is ProviderBenchmarkTaskFailure.Cancelled or ProviderBenchmarkTaskFailure.TimedOut or
            ProviderBenchmarkTaskFailure.ProviderConnectionFailure or ProviderBenchmarkTaskFailure.ProviderFailure or
            ProviderBenchmarkTaskFailure.ProviderHttpFailure;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.IsOperationalFailure failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ContinuationDirectory(Guid parent)
    {
        try
        {
            return Path.Combine(BenchmarkEvidenceRoot, "Continuations", parent.ToString("N"));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.ContinuationDirectory failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private FileStream OpenDirectWriter(Guid parent, bool creating)
    {
        try
        {
            if (parent == Guid.Empty || (creating && Directory.Exists(GetRunEvidenceDirectory(parent))))
                throw new InvalidOperationException("The selected run already has evidence.");
            var directory = Directory.CreateDirectory(ContinuationDirectory(parent));
            if (directory.LinkTarget is not null || directory.Parent!.LinkTarget is not null)
                throw new InvalidDataException("Linked continuation directory.");
            var path = Path.Combine(directory.FullName, "writer.lock");
            if (new FileInfo(path).LinkTarget is not null) throw new InvalidDataException("Invalid lease.");
            try
            {
                return File.Open(path, creating ? FileMode.CreateNew : FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException)
            {
                throw new InvalidOperationException("The benchmark or another continuation still owns this run.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.OpenDirectWriter failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ProviderModelReference> RequireRouteAsync(string key, string? revision, CancellationToken token)
    {
        try
        {
            var candidates = await providerModels.GetCandidatesAsync(token).ConfigureAwait(false);
            var matches = candidates.Where(c => c.SelectionKey == key && c.IsInstalled &&
                c.ProviderKind == ProviderModelKinds.Ollama).ToArray();
            if (matches.Length != 1 || string.IsNullOrWhiteSpace(matches[0].RevisionDigest) ||
                (!string.IsNullOrEmpty(revision) && matches[0].RevisionDigest != revision))
                throw new InvalidOperationException("The exact installed route and revision are unavailable. The remaining cases are still saved.");
            var model = matches[0].ToReference();
            await providerModels.InspectSelectedModelCapabilitiesAsync([model], token).ConfigureAwait(false);
            if (!model.SupportsBenchmark || !model.IsReachable || model.SelectionKey != key)
                throw new InvalidOperationException("The original route cannot currently run a direct benchmark.");
            return model;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.RequireRouteAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Only the interactive Benchmark Council panel supplies a reviewed preview. There is no automatic tool route.
    internal async Task<DirectBenchmarkPreview> ContinueDirectAsync(Guid parentId, NutsBenchmarkScenario scenario,
        string route, int timeout, bool retryOperational, DirectBenchmarkPreview? approved, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var directory = new DirectoryInfo(GetRunEvidenceDirectory(parentId));
            if (!directory.Exists || directory.LinkTarget is not null || liveSessions.GetSummary(parentId)?.IsRunning == true)
                throw new InvalidOperationException("Choose a saved, inactive direct NUTS run.");
            using var writer = OpenDirectWriter(parentId, creating: false);
            var planPath = Path.Combine(directory.FullName, BenchmarkEvidencePlanFileName);
            if (new FileInfo(planPath) is not { Exists: true, LinkTarget: null, Length: <= 33554432 })
                throw new InvalidDataException("A regular original plan is required.");
            var bytes = await File.ReadAllBytesAsync(planPath, token).ConfigureAwait(false);
            var sha = Convert.ToHexString(SHA256.HashData(bytes));
            var archive = JsonSerializer.Deserialize<ProviderModelBenchmarkEvidenceArchive>(bytes, BenchmarkEvidenceJsonOptions);
            var frozen = new ProviderModelBenchmarkReport();
            var definition = nutsAssessment.Freeze(scenario, frozen);
            var tasks = BuildTasks(new() { TaskDefinitions = nutsAssessment.CreateTasks(definition).ToList() }).ToList();
            if (archive is not { SchemaVersion: BenchmarkEvidenceSchemaVersion, Report: { } plan } ||
                plan.RunId != parentId || plan.ExecutionKind != "DirectProvider" || plan.OwningCouncilRunId is not null ||
                plan.Disposition != ProviderBenchmarkRunDisposition.Running || plan.DirectParent is not null ||
                plan.NutsScenarioIdentity != frozen.NutsScenarioIdentity || plan.NutsHeldOutScenarioSha256 != frozen.NutsHeldOutScenarioSha256 ||
                plan.NutsCalibrationCases?.SequenceEqual(frozen.NutsCalibrationCases!) != true ||
                plan.PlannedTasksPerProfile?.SequenceEqual(tasks.Select(t => t.Name)) != true ||
                plan.PlannedProfiles is not { Count: > 0 } profiles || profiles.Distinct().Count() != profiles.Count ||
                !profiles.Any(p => p.TargetSelectionKey == route) || plan.EffectiveTargets?.Contains(route) != true ||
                plan.BlockedTargets?.Contains(route) == true)
                throw new InvalidOperationException("The saved plan, original scenario and selected provider must match exactly.");

            var terminalFile = new FileInfo(Path.Combine(directory.FullName, BenchmarkEvidenceReportFileName));
            var terminal = await ReadStoredReportForContinuationAsync(parentId, terminalFile, token).ConfigureAwait(false);
            // Old versions predate the cross-process lease. An absent in-memory session alone cannot prove inactivity.
            if (terminal is null && plan.DirectRouteRevisions is null)
                throw new InvalidOperationException("This older run needs its terminal report before continuation. No cases were sent.");
            if (plan.MaximumSubjectAttempts is <= 0)
                throw new InvalidDataException("Invalid attempt limit in the original plan.");
            if (terminal is not null && (terminal.StartedAtUtc != plan.StartedAtUtc || terminal.ExecutionKind != plan.ExecutionKind ||
                terminal.MaximumSubjectAttempts != plan.MaximumSubjectAttempts ||
                terminal.NutsScenarioIdentity != plan.NutsScenarioIdentity || terminal.PlannedProfiles?.SequenceEqual(profiles) != true ||
                terminal.PlannedTasksPerProfile?.SequenceEqual(plan.PlannedTasksPerProfile) != true))
                throw new InvalidDataException("The terminal report does not match the saved plan.");

            var originalRevision = plan.DirectRouteRevisions?.GetValueOrDefault(route);
            var model = await RequireRouteAsync(route, originalRevision, token).ConfigureAwait(false);
            var selected = profiles.Select((p, index) => (Profile: p, Ordinal: index + 1))
                .Where(item => item.Profile.TargetSelectionKey == route).ToArray();
            var states = selected.ToDictionary(x => x.Ordinal, _ => new DirectState[tasks.Count]);
            // The parent and all linked children share one allowance for each original profile and task.
            // Legacy plans did not save this limit. Do not infer one from today's settings.
            var sends = selected.ToDictionary(x => x.Ordinal, _ => new int[tasks.Count]);
            bool Exhausted(int ordinal, int position) =>
                plan.MaximumSubjectAttempts is int limit && sends[ordinal][position] >= limit;
            var profileOrdinals = selected.ToDictionary(x => x.Profile, x => x.Ordinal);
            var children = new List<Guid>();
            var parameters = BenchmarkParameters;
            timeout = Math.Clamp(timeout, parameters.MinimumSecondsPerCall, parameters.MaximumSecondsPerCall);
            foreach (var (profile, ordinal) in selected)
            {
                if (profile.ContextTokens < catalog.MinContextTokens || profile.ContextTokens > catalog.MaxContextTokens ||
                    profile.OutputTokens < catalog.MinOutputTokens || profile.OutputTokens > catalog.MaxOutputTokens)
                    throw new InvalidOperationException("The saved profile exceeds current token limits.");
            }

            async Task ReadReceipts(Guid runId, DirectBenchmarkParent? mapping, ProviderModelBenchmarkReport? report)
            {
                var run = new DirectoryInfo(GetRunEvidenceDirectory(runId));
                if (!run.Exists || run.LinkTarget is not null) throw new InvalidDataException("Missing linked evidence.");
                var seen = new HashSet<(int Profile, int Position)>();
                var failures = new Dictionary<(int Profile, int Position),
                    (string Id, ProviderBenchmarkTaskFailure? Reason, List<ProviderBenchmarkAttempt> Attempts)>();
                foreach (var file in run.EnumerateFiles($"task-{model.StableId}-*.json"))
                {
                    token.ThrowIfCancellationRequested();
                    if (file.LinkTarget is not null) throw new InvalidDataException("Linked receipt.");
                    var artifact = $"{runId:N}/{file.Name}";
                    var receipt = await LoadTaskEvidenceAsync(artifact, token).ConfigureAwait(false);
                    if (receipt is not { SchemaVersion: BenchmarkEvidenceSchemaVersion, PlannedProfile: { } profile, Attempts: { } attempts } ||
                        receipt.RunId != runId || receipt.TargetStableId != model.StableId || receipt.TargetSelectionKey != route ||
                        !profileOrdinals.TryGetValue(profile, out var ordinal) || receipt.ProfileName != profile.ProfileName ||
                        (mapping is not null && mapping.ProfileOrdinal != ordinal) || receipt.TaskOrdinal < 1 ||
                        receipt.TaskOrdinal > (mapping?.TaskOrdinals.Length ?? tasks.Count) ||
                        attempts.Count != receipt.AttemptCount || attempts.Where((a, i) => a.Ordinal != i + 1 ||
                            !a.Completed && i < attempts.Count - 1).Any())
                        throw new InvalidDataException("Invalid task identity or attempt history.");
                    var position = (mapping is null ? receipt.TaskOrdinal : mapping.TaskOrdinals[receipt.TaskOrdinal - 1]) - 1;
                    if (position < 0 || position >= tasks.Count || !seen.Add((ordinal, position)) ||
                        states[ordinal][position] != (mapping?.RetryOperational == true ? DirectState.OperationalFailure : DirectState.Missing) ||
                        tasks[position].Name != receipt.TaskName ||
                        tasks[position].Prompt != receipt.TaskPrompt)
                        throw new InvalidDataException("Duplicate, changed or conflicting case.");
                    if (Exhausted(ordinal, position) || (mapping is not null && attempts.Count > 1) ||
                        (plan.MaximumSubjectAttempts is int limit && attempts.Count > limit - sends[ordinal][position]))
                        throw new InvalidDataException("A linked receipt exceeds the original attempt budget.");
                    sends[ordinal][position] = checked(sends[ordinal][position] + attempts.Count);
                    if (attempts.Count > 0 && !attempts[^1].Completed)
                        states[ordinal][position] = DirectState.Uncertain;
                    else if (IsOperationalFailure(receipt.Failure))
                    {
                        if (receipt.Succeeded || receipt.ResponseCompleted != false || receipt.AnswerCorrect.HasValue ||
                            receipt.NutsAnswerCorrect.HasValue || receipt.NutsResponseFormatValid.HasValue ||
                            attempts.Count > 0 && (attempts[^1].Failure != receipt.Failure || attempts[^1].AnswerCorrect.HasValue))
                            throw new InvalidDataException("The attempted call does not support an operational retry.");
                        failures.Add((ordinal, position), (artifact, receipt.Failure, attempts));
                        states[ordinal][position] = DirectState.OperationalFailure;
                    }
                    else states[ordinal][position] = DirectState.Measured;
                }
                // A terminal report can outlive a removed receipt. Never interpret the missing file as permission to repeat it.
                if (report is null) return;
                foreach (var target in report.Targets.Where(t => t.Model.SelectionKey == route))
                foreach (var row in target.Profiles)
                {
                    if (!profileOrdinals.TryGetValue(new(route, row.ProfileName, row.ContextTokens, row.OutputTokens, row.OllamaNumGpu), out var ordinal) ||
                        (mapping is not null && mapping.ProfileOrdinal != ordinal) || row.Tasks.Count > (mapping?.TaskOrdinals.Length ?? tasks.Count))
                        throw new InvalidDataException("Unexpected terminal profile.");
                    for (var index = 0; index < row.Tasks.Count; index++)
                    {
                        var position = mapping is null ? index : mapping.TaskOrdinals[index] - 1;
                        var task = row.Tasks[index];
                        if (task.TaskName != tasks[position].Name || !seen.Remove((ordinal, position)))
                            throw new InvalidDataException("A reported case has missing or inconsistent evidence.");
                        if (failures.Remove((ordinal, position), out var failed) &&
                            (task.EvidenceArtifactId != failed.Id || task.Failure != failed.Reason || task.Succeeded ||
                             task.ResponseCompleted != false || task.AnswerCorrect.HasValue || task.NutsAnswerCorrect.HasValue ||
                             task.NutsResponseFormatValid.HasValue || task.AttemptCount != failed.Attempts.Count ||
                             task.Attempts?.SequenceEqual(failed.Attempts) != true))
                            throw new InvalidDataException("The terminal report does not support an operational retry.");
                    }
                }
                if (failures.Count != 0)
                    throw new InvalidDataException("An operational failure is missing from the terminal report.");
            }

            await ReadReceipts(parentId, null, terminal).ConfigureAwait(false);
            var ledger = ContinuationDirectory(parentId);
            var (links, recovered) = await ReadContinuationLinksAsync(parentId, ledger, token).ConfigureAwait(false);
            var sequence = 0;
            var recoveredLinks = 0;
            foreach (var (number, link) in links)
            {
                token.ThrowIfCancellationRequested();
                if (link is not { Parent: { } binding } || link.Child == Guid.Empty || binding.RunId != parentId ||
                    binding.PlanSha256 != sha || number != ++sequence ||
                    binding.ProfileOrdinal < 1 || binding.ProfileOrdinal > profiles.Count ||
                    binding.TaskOrdinals is not { Length: > 0 } ordinals || ordinals.Any(i => i < 1 || i > tasks.Count) ||
                    !ordinals.SequenceEqual(ordinals.Distinct().Order()))
                    throw new InvalidDataException("Corrupt continuation map.");
                var childFolder = new DirectoryInfo(GetRunEvidenceDirectory(link.Child));
                if (!childFolder.Exists || childFolder.LinkTarget is not null ||
                    new FileInfo(Path.Combine(childFolder.FullName, BenchmarkEvidencePlanFileName)) is not
                        { Exists: true, LinkTarget: null, Length: <= 33554432 })
                    throw new InvalidDataException("Missing or linked child plan.");
                bool MatchesLink(ProviderModelBenchmarkReport? saved) =>
                    saved is { ExecutionKind: "DirectContinuation", DirectParent: { } parent,
                        PlannedProfiles: [var profile], Targets: [var target] } &&
                    parent.RunId == parentId && parent.PlanSha256 == sha && parent.ProfileOrdinal == binding.ProfileOrdinal &&
                    parent.Revision == binding.Revision && parent.RetryOperational == binding.RetryOperational &&
                    parent.LinkOrdinal == binding.LinkOrdinal && parent.TaskOrdinals?.SequenceEqual(ordinals) == true &&
                    profile == profiles[binding.ProfileOrdinal - 1] && target.Model.SelectionKey == profile.TargetSelectionKey &&
                    target.Model.RevisionDigest == binding.Revision &&
                    saved.PlannedTasksPerProfile?.SequenceEqual(ordinals.Select(i => tasks[i - 1].Name)) == true;

                var child = await ReadArchiveAsync(link.Child, BenchmarkEvidencePlanFileName, token).ConfigureAwait(false);
                if (!MatchesLink(child))
                    throw new InvalidDataException("Child plan and continuation map disagree.");
                if (!states.ContainsKey(binding.ProfileOrdinal)) continue;
                if (recovered.Contains(link.Child)) recoveredLinks++;
                if (binding.Revision != model.RevisionDigest)
                    throw new InvalidOperationException("A previous continuation used another model revision. Restore it to resume.");
                var childReport = await ReadStoredReportForContinuationAsync(link.Child,
                    new FileInfo(Path.Combine(GetRunEvidenceDirectory(link.Child), BenchmarkEvidenceReportFileName)), token).ConfigureAwait(false);
                if (childReport is not null && !MatchesLink(childReport))
                    throw new InvalidDataException("Child report and continuation map disagree.");
                await ReadReceipts(link.Child, binding, childReport).ConfigureAwait(false);
                children.Add(link.Child);
            }

            var flattened = states.Values.SelectMany(row => row).ToArray();
            var fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
                new { parentId, sha, route, model.RevisionDigest, timeout, retryOperational, states, sends, children })));
            var preview = new DirectBenchmarkPreview(parentId, sha, route, model.RevisionDigest, !string.IsNullOrEmpty(originalRevision),
                flattened.Count(x => x == DirectState.Missing), flattened.Count(x => x == DirectState.Uncertain),
                flattened.Count(x => x == DirectState.OperationalFailure), timeout, fingerprint, children.ToArray(), retryOperational)
            {
                RecoveredLinks = recoveredLinks,
                MaximumSubjectAttempts = plan.MaximumSubjectAttempts,
                ExhaustedFailures = states.Sum(row => row.Value.Where((state, index) =>
                    state == DirectState.OperationalFailure && Exhausted(row.Key, index)).Count())
            };
            if (approved is null) return preview;
            if (approved.Fingerprint != fingerprint || preview.Calls == 0)
                throw new InvalidOperationException("The approved work changed or is already complete. Refresh the preview.");

            foreach (var (profile, ordinal) in selected)
            {
                var eligible = retryOperational ? DirectState.OperationalFailure : DirectState.Missing;
                var missing = Enumerable.Range(1, tasks.Count)
                    .Where(i => states[ordinal][i - 1] == eligible && !Exhausted(ordinal, i - 1)).ToArray();
                if (missing.Length == 0) continue;
                token.ThrowIfCancellationRequested();
                var subject = await RequireRouteAsync(route, model.RevisionDigest, token).ConfigureAwait(false);
                var binding = new DirectBenchmarkParent(parentId, sha, ordinal, missing, model.RevisionDigest)
                    { RetryOperational = retryOperational, LinkOrdinal = ++sequence };
                var child = new ProviderModelBenchmarkReport
                {
                    ExecutionKind = "DirectContinuation", DirectParent = binding, Disposition = ProviderBenchmarkRunDisposition.Running,
                    RequestedTargets = [route], EffectiveTargets = [route], BlockedTargets = [],
                    PlannedProfiles = [profile], PlannedTasksPerProfile = missing.Select(i => tasks[i - 1].Name).ToList()
                };
                child.Warnings.Add("Separate recovery measurements. Do not pool these results into original scores or training.");
                var row = new ProviderModelBenchmarkProfileResult { ProfileName = profile.ProfileName, ContextTokens = profile.ContextTokens,
                    OutputTokens = profile.OutputTokens, OllamaNumGpu = profile.OllamaNumGpu };
                child.Targets.Add(new() { Model = subject, Profiles = [row] });
                await WriteArchiveAsync(child, BenchmarkEvidencePlanFileName).ConfigureAwait(false);
                var mapPath = Path.Combine(ledger, $"{sequence:D8}-{child.RunId:N}.json");
                await WriteJsonAtomicallyAsync(mapPath + ".tmp", mapPath, new DirectLink(child.RunId, binding)).ConfigureAwait(false);
                children.Add(child.RunId);
                try
                {
                    var settings = new BenchmarkProfile(profile.ProfileName, profile.ContextTokens, profile.OutputTokens, profile.OllamaNumGpu)
                        { IsContinuation = true };
                    await RunProfileAsync(child.RunId, subject, settings, row, missing.Select(i => tasks[i - 1]).ToList(),
                        timeout, 0, 1, _ => { }, _ => { }, null, null, token).ConfigureAwait(false);
                    child.Disposition = row.Tasks.Count == missing.Length && row.Tasks.All(t => !string.IsNullOrEmpty(t.EvidenceArtifactId))
                        ? ProviderBenchmarkRunDisposition.Completed : ProviderBenchmarkRunDisposition.Failed;
                    if (child.Disposition == ProviderBenchmarkRunDisposition.Failed || row.Tasks.Any(t => IsOperationalFailure(t.Failure)))
                        break;
                }
                catch (OperationCanceledException) { child.Disposition = ProviderBenchmarkRunDisposition.Cancelled; throw; }
                catch { child.Disposition = ProviderBenchmarkRunDisposition.Failed; throw; }
                finally
                {
                    child.CompletedAtUtc = DateTimeOffset.UtcNow;
                    await WriteArchiveAsync(child, BenchmarkEvidenceReportFileName).ConfigureAwait(false);
                }
            }
            return preview with { Children = children.ToArray() };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.ContinueDirectAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ProviderModelBenchmarkReport?> ReadStoredReportForContinuationAsync(Guid runId, FileInfo file, CancellationToken token)
    {
        try
        {
            if (file.LinkTarget is not null) throw new InvalidDataException("Linked report.");
            if (!file.Exists) return null;
            var report = await ReadArchiveAsync(runId, BenchmarkEvidenceReportFileName, token).ConfigureAwait(false);
            return report?.Disposition is ProviderBenchmarkRunDisposition.Completed or ProviderBenchmarkRunDisposition.Cancelled or
                ProviderBenchmarkRunDisposition.Failed ? report : throw new InvalidDataException("An incomplete report needs inspection.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ProviderModelBenchmarkService.ReadStoredReportForContinuationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
