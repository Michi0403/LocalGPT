using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using Microsoft.Extensions.Logging.Abstractions;

// Read-only qualification of schema 4 direct Ollama runs. Keep responses, prompts and endpoints out of output.
internal sealed class DirectEvidenceReplay(TextWriter output)
{
    private readonly JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, Converters = { new JsonStringEnumConverter() }
    };

    public void CheckStockRevision(string original, string revised, string ledgerPath)
    {
        const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
        var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        var freeze = typeof(NutsBenchmarkAssessment).GetMethod("Freeze", methods)!;
        var ledger = Read<StockLedger>(ledgerPath);
        if (string.IsNullOrEmpty(ledger.ScenarioSha256)) throw new InvalidDataException("Missing original scenario digest.");
        var source = Read<NutsBenchmarkScenario>(original, ledger.ScenarioSha256);
        var variant = Read<NutsBenchmarkScenario>(revised);
        ProviderModelBenchmarkReport Check(NutsBenchmarkScenario scenario)
        {
            var report = new ProviderModelBenchmarkReport();
            freeze.Invoke(assessment, [scenario, report]);
            var diagnostic = new StockLedgerReplay(ledger, scenario);
            for (var i = 0; i < scenario.Cases.Count; i++)
                diagnostic.Record(i, JsonSerializer.SerializeToElement(scenario.Cases[i].Expected), true);
            return report;
        }
        var before = Check(source);
        var after = Check(variant);
        var first = JsonSerializer.SerializeToNode(source, options)!;
        var second = JsonSerializer.SerializeToNode(variant, options)!;
        second["revision"] = first["revision"]!.DeepClone();
        second["cases"]![0]!["prompt"] = first["cases"]![0]!["prompt"]!.DeepClone();
        if (source.ScenarioId is null || variant.Revision != source.Revision + 1 || !JsonNode.DeepEquals(first, second)
            || before.NutsCalibrationCases![0].PromptSha256 == after.NutsCalibrationCases![0].PromptSha256)
            throw new InvalidDataException("The calibration control must change only the revision and the first prompt.");
        output.WriteLine($"Stock calibration {before.NutsScenarioIdentity!.Sha256} -> {after.NutsScenarioIdentity!.Sha256}. No dispatch.");
    }

    public void Verify(string directory, string scenarioFile, string? planSha256 = null, string? stockLedgerFile = null,
        Action<DirectContinuation>? continuation = null, PublicCouncilResults? publication = null, string? balanceLedgerSha256 = null,
        DirectDifficultyPreview? preview = null)
    {
        if (continuation != null && string.IsNullOrEmpty(planSha256))
            throw new InvalidDataException("A recovery snapshot requires an independently pinned plan.");
        const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
        var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        var policy = new AcornWorkbookPolicy();
        var read = typeof(AcornWorkbookPolicy).GetMethod("TryReadCandidate", methods)!;
        var bind = typeof(AcornWorkbookPolicy).GetMethod("TryBindWorksheetName", methods)!;
        var submit = typeof(AcornWorkbookPolicy).GetMethod("CanSubmitCells", methods)!;
        var context = JsonSerializer.SerializeToElement(new { });
        var score = typeof(NutsBenchmarkAssessment).GetMethod("AssessAnswer", methods)!
            .CreateDelegate<Func<string, IReadOnlyDictionary<string, JsonElement>, (bool Format, bool Correct)>>(assessment);
        if (balanceLedgerSha256 is not null && (stockLedgerFile is null || continuation is not null || publication is not null))
            throw new InvalidDataException("Balance review requires an isolated, pinned calibration ledger.");
        var ledger = stockLedgerFile is null ? null : Read<StockLedger>(stockLedgerFile, balanceLedgerSha256);
        if (ledger is not null && (string.IsNullOrEmpty(ledger.ScenarioSha256) || string.IsNullOrEmpty(planSha256)))
            throw new InvalidDataException("A stock diagnostic needs both the plan and scenario digests.");
        var scenario = Read<NutsBenchmarkScenario>(scenarioFile, ledger?.ScenarioSha256);
        if (preview != null && (string.IsNullOrEmpty(planSha256) || scenario.HeldOut))
            throw new InvalidDataException("A difficulty preview requires a pinned practice assessment.");
        var stock = ledger is null ? null : new StockLedgerReplay(ledger, scenario);
        var frozen = new ProviderModelBenchmarkReport();
        typeof(NutsBenchmarkAssessment).GetMethod("Freeze", methods)!.Invoke(assessment, [scenario, frozen]);
        var tasks = (IReadOnlyList<ProviderModelBenchmarkTaskDefinition>)typeof(NutsBenchmarkAssessment)
            .GetMethod("CreateTasks", methods)!.Invoke(assessment, [scenario])!;
        var plan = Read<ProviderModelBenchmarkEvidenceArchive>(Path.Combine(directory, "plan.json"), planSha256);
        var run = plan.Report;
        if (plan.SchemaVersion != 4 || run.ExecutionKind != "DirectProvider" || run.Disposition != ProviderBenchmarkRunDisposition.Running ||
            run.RunId == Guid.Empty || !Guid.TryParse(Path.GetFileName(Path.TrimEndingDirectorySeparator(directory)), out var id) ||
            run.RunId != id || frozen.NutsScenarioIdentity != run.NutsScenarioIdentity ||
            frozen.NutsScenarioName != run.NutsScenarioName || frozen.NutsHeldOutScenarioSha256 != run.NutsHeldOutScenarioSha256 ||
            run.PlannedTasksPerProfile?.SequenceEqual(tasks.Select(t => t.Name)) != true ||
            run.NutsCalibrationCases?.SequenceEqual(frozen.NutsCalibrationCases!) != true ||
            run.PlannedProfiles is not { Count: > 0 } profiles || profiles.Distinct().Count() != profiles.Count ||
            profiles.Any(p => !p.TargetSelectionKey.StartsWith("Ollama — ", StringComparison.Ordinal)))
            throw new InvalidDataException("This plan does not match the direct Ollama scenario, task order or run directory.");

        var terminalFile = Path.Combine(directory, "report.json");
        var archive = File.Exists(terminalFile) ? Read<ProviderModelBenchmarkEvidenceArchive>(terminalFile) : null;
        var terminal = archive?.Report;
        if (balanceLedgerSha256 is not null && terminal?.Disposition != ProviderBenchmarkRunDisposition.Completed)
            throw new InvalidDataException("Balance review requires a completed calibration report.");
        var balances = balanceLedgerSha256 is null ? null : new StockBalanceReplay(ledger!);
        if (archive is not null && (archive.SchemaVersion != plan.SchemaVersion || terminal is null ||
            terminal.Disposition is not (ProviderBenchmarkRunDisposition.Completed or ProviderBenchmarkRunDisposition.Cancelled
                or ProviderBenchmarkRunDisposition.Failed) ||
            terminal.RunId != id || terminal.ExecutionKind != run.ExecutionKind || terminal.UnlinkedTasks is { Count: > 0 } ||
            terminal.StartedAtUtc != run.StartedAtUtc || terminal.NutsScenarioIdentity != run.NutsScenarioIdentity ||
            terminal.NutsScenarioName != run.NutsScenarioName || terminal.NutsHeldOutScenarioSha256 != run.NutsHeldOutScenarioSha256 ||
            !SameRoutes(terminal.RequestedTargets, run.RequestedTargets) ||
            !SameRoutes(terminal.EffectiveTargets, run.EffectiveTargets) ||
            !SameRoutes(terminal.BlockedTargets, run.BlockedTargets) ||
            terminal.NutsCalibrationCases?.SequenceEqual(run.NutsCalibrationCases!) != true ||
            terminal.PlannedProfiles?.SequenceEqual(profiles) != true ||
            terminal.PlannedTasksPerProfile?.SequenceEqual(run.PlannedTasksPerProfile) != true))
            throw new InvalidDataException("The terminal report does not match the plan.");
        if (publication != null && (scenario.HeldOut || string.IsNullOrEmpty(planSha256)))
            throw new InvalidDataException("Only a pinned calibration may supply public aggregate counts.");
        var planned = profiles.ToHashSet();
        var routes = profiles.Select(p => p.TargetSelectionKey).ToHashSet(StringComparer.Ordinal);
        if (run.EffectiveTargets is not { } effective || !routes.SetEquals(effective) || routes.Count != effective.Count ||
            run.BlockedTargets is { } blocked && routes.Overlaps(blocked))
            throw new InvalidDataException("Planned profiles disagree with the admitted routes.");
        if (terminal is not null)
        {
            var reported = new HashSet<ProviderBenchmarkPlannedProfile>();
            foreach (var target in terminal.Targets)
            {
                if (!routes.Contains(target.Model.SelectionKey))
                    throw new InvalidDataException("The terminal report contains an unplanned route.");
                foreach (var row in target.Profiles)
                {
                    var identity = new ProviderBenchmarkPlannedProfile(target.Model.SelectionKey, row.ProfileName,
                        row.ContextTokens, row.OutputTokens, row.OllamaNumGpu);
                    if (!planned.Contains(identity) || !reported.Add(identity))
                        throw new InvalidDataException("The terminal report contains a duplicate or unplanned profile.");
                }
            }
        }
        // Number endpoints in plan order, independent of receipt enumeration or completion order.
        var endpoints = profiles.GroupBy(p => Endpoint(p.TargetSelectionKey), StringComparer.Ordinal)
            .Select((group, i) => new EndpointCoverage(group.Key is null ? "Unspecified endpoint" : $"Endpoint {i + 1}",
                group.ToArray(), tasks.Count, !scenario.HeldOut)).ToArray();
        var byProfile = endpoints.SelectMany(group => group.Profiles.Select(p => (p, group)))
            .ToDictionary(item => item.p, item => item.group);
        var seen = new HashSet<(ProviderBenchmarkPlannedProfile, int)>();
        var pending = new HashSet<(ProviderBenchmarkPlannedProfile, int)>();
        var transport = new HashSet<(ProviderBenchmarkPlannedProfile, int)>();
        var totals = new SortedDictionary<string, int>();
        var retries = new List<ProviderModelBenchmarkTaskResult>();
        var linked = terminal?.Targets.SelectMany(target => target.Profiles.SelectMany(profile =>
            profile.Tasks.Select((task, i) => (Profile: new ProviderBenchmarkPlannedProfile(target.Model.SelectionKey,
                profile.ProfileName, profile.ContextTokens, profile.OutputTokens, profile.OllamaNumGpu), Ordinal: i + 1, Task: task))))
            .ToDictionary(item => (item.Profile, item.Ordinal), item => item.Task);

        int unfinished = 0, calls = 0, envelopes = 0, typed = 0, ready = 0, exactReady = 0;
        var latest = DateTimeOffset.MinValue;
        foreach (var file in Directory.EnumerateFiles(directory, "task-*.json"))
        {
            var t = Read<ProviderModelBenchmarkTaskEvidenceArchive>(file);
            var i = t.TaskOrdinal - 1;
            if (t.SchemaVersion != 4 || t.RunId != id || t.PlannedProfile is not { } profile || !planned.Contains(profile) ||
                t.TargetSelectionKey != profile.TargetSelectionKey || t.ProfileName != profile.ProfileName ||
                i < 0 || i >= tasks.Count || t.TaskName != tasks[i].Name || t.TaskPrompt != tasks[i].Prompt ||
                !seen.Add((profile, t.TaskOrdinal)))
                throw new InvalidDataException("Duplicate, foreign or mismatched task receipt.");
            if (t.Attempts is not { } attempts || attempts.Count != t.AttemptCount ||
                attempts.Where((a, index) => a.Ordinal != index + 1 || !a.Completed && index < attempts.Count - 1).Any())
                throw new InvalidDataException("Invalid attempt history.");
            if (attempts.Count > 0 && !attempts[^1].Completed)
            {
                preview?.Observe(t, false);
                unfinished++;
                pending.Add((profile, t.TaskOrdinal));
                byProfile[profile].Unfinished++;
                continue;
            }
            if (attempts.Count > 0 && (attempts[^1].Failure != t.Failure || attempts[^1].AnswerCorrect != t.AnswerCorrect))
                throw new InvalidDataException("The last attempt disagrees with the task verdict.");
            if (linked is not null && (!linked.Remove((profile, t.TaskOrdinal), out var saved) ||
                saved.PlannedProfile != profile ||
                saved.EvidenceArtifactId != $"{id:N}/{Path.GetFileName(file)}" || saved.TaskName != t.TaskName ||
                saved.Failure != t.Failure || saved.AttemptCount != t.AttemptCount || saved.ResponseCompleted != t.ResponseCompleted ||
                saved.AnswerCorrect != t.AnswerCorrect || saved.Succeeded != t.Succeeded || saved.NutsAnswerCorrect != t.NutsAnswerCorrect ||
                saved.NutsResponseFormatValid != t.NutsResponseFormatValid || saved.Attempts?.SequenceEqual(attempts) != true))
                throw new InvalidDataException("The terminal report disagrees with a task receipt.");
            latest = latest > t.CapturedAtUtc ? latest : t.CapturedAtUtc;
            calls += t.AttemptCount;
            if (t.AttemptCount > 1)
                retries.Add(new()
                {
                    AttemptCount = t.AttemptCount, Attempts = attempts, Failure = t.Failure,
                    ResponseCompleted = t.ResponseCompleted, Succeeded = t.Succeeded, AnswerCorrect = t.AnswerCorrect,
                    NutsAnswerCorrect = t.NutsAnswerCorrect, NutsResponseFormatValid = t.NutsResponseFormatValid
                });
            string outcome;
            if (t.NutsAnswerCorrect is bool correct)
            {
                var answer = WebUtility.HtmlDecode(t.ResponseText);
                var expected = scenario.Cases[i].Expected;
                var replay = score(answer, expected);
                // Earlier versions stored WrongAnswer for malformed answers as well.
                var consistent = correct ? t.Failure is null : t.Failure == ProviderBenchmarkTaskFailure.WrongAnswer ||
                    !replay.Format && t.Failure == ProviderBenchmarkTaskFailure.InvalidResponseFormat;
                if (!consistent || t.Succeeded != correct || attempts.Count == 0 || t.ResponseCompleted != true || t.AnswerCorrect != correct ||
                    replay.Format != t.NutsResponseFormatValid || replay.Correct != correct)
                    throw new InvalidDataException($"Replay disagrees with ordinal {t.TaskOrdinal}.");
                outcome = correct ? "Correct" : replay.Format ? "WrongContent" : "InvalidFormat";
                if (expected.ContainsKey("sheetName") && expected.ContainsKey("rows"))
                {
                    object?[] parsed = [answer, null];
                    if ((bool)read.Invoke(policy, parsed)!)
                    {
                        envelopes++;
                        var supported = (bool)submit.Invoke(policy, [parsed[1]])!;
                        if (supported) typed++;
                        object?[] bound = [context, parsed[1], null];
                        if (supported && (bool)bind.Invoke(policy, bound)!)
                        {
                            ready++;
                            if (correct) exactReady++;
                            var workbook = (JsonElement)bound[2]!;
                            stock?.Record(i, workbook, correct);
                            balances?.Record(Array.IndexOf(endpoints, byProfile[profile]) + 1, i, workbook);
                        }
                    }
                }
            }
            else if (!t.Succeeded && t.Failure is { } failure && Enum.IsDefined(failure) &&
                failure is not (ProviderBenchmarkTaskFailure.WrongAnswer or ProviderBenchmarkTaskFailure.InvalidResponseFormat) &&
                t.AnswerCorrect is null && t.NutsResponseFormatValid is null)
                outcome = failure.ToString();
            else
                throw new InvalidDataException("Unclassified receipt without a final verdict.");
            totals[outcome] = totals.GetValueOrDefault(outcome) + 1;
            if (t.Failure is ProviderBenchmarkTaskFailure.TimedOut or ProviderBenchmarkTaskFailure.ProviderConnectionFailure
                or ProviderBenchmarkTaskFailure.ProviderHttpFailure or ProviderBenchmarkTaskFailure.ProviderFailure
                or ProviderBenchmarkTaskFailure.Cancelled)
                transport.Add((profile, t.TaskOrdinal));
            byProfile[profile].Record(profile, t, outcome);
            preview?.Observe(t, outcome == "Correct");
            publication?.Record(profile, scenario.Cases[i], Array.IndexOf(endpoints, byProfile[profile]), t);
        }
        if (linked is { Count: > 0 } || terminal is not null && unfinished != 0 ||
            terminal?.Disposition == ProviderBenchmarkRunDisposition.Completed && seen.Count != profiles.Count * tasks.Count)
            throw new InvalidDataException("The terminal report has missing or unfinished receipts.");
        output.WriteLine($"{terminal?.Disposition.ToString() ?? "Snapshot"} through {latest:O}: {totals.Values.Sum()}/{profiles.Count * tasks.Count} final, {unfinished} unfinished, {calls} calls on final cases.");
        output.WriteLine(string.Join(", ", totals.Select(pair => $"{pair.Key} {pair.Value}")));
        output.WriteLine(scenario.HeldOut ? "Held-out scenario" : "Calibration scenario");
        foreach (var endpoint in endpoints) endpoint.Write(output);
        var remaining = profiles.Count * tasks.Count - totals.Values.Sum();
        if (terminal == null && remaining > 0 && latest <= DateTimeOffset.UtcNow &&
            endpoints.All(x => x.Completed.All(t => t >= run.StartedAtUtc)))
        {
            // End both windows at the last final receipt. An in-flight update or a replay tomorrow must not change the rate.
            foreach (var hours in new[] { 3, 24 })
            {
                if (latest - run.StartedAtUtc < TimeSpan.FromHours(hours)) continue;
                var start = latest.AddHours(-hours);
                var counts = endpoints.Select(x => x.Completed.Count(t => t > start)).ToArray();
                var rate = counts.Sum() / (double)hours;
                output.WriteLine(FormattableString.Invariant(
                    $"Last {hours}h through latest final, by endpoint [{string.Join(", ", counts)}]. At {rate:0.0##} finals/h across all endpoints, {remaining} remaining would take {remaining / rate / 24:F2} days if pace holds."));
            }
        }
        var effort = new ProviderBenchmarkRetryEvidence(retries);
        if (effort.RetriedCases > 0)
            output.WriteLine($"Retries: {effort.ComparableCases}/{effort.RetriedCases} comparable, {effort.RecoveredCases} recovered, {effort.LostCases} lost, {effort.ExtraCalls} extra calls, {effort.ExtraMilliseconds} ms summed on comparable cases.");
        if (envelopes > 0)
            output.WriteLine($"ACORN replay: {envelopes} envelopes, {typed} with supported cells, {ready} eligible for review, {exactReady} eligible with correct answers. No dispatch.");
        stock?.Write(output);
        balances?.Write(output);
        preview?.Write(assessment, scenario, output);
        if (continuation != null)
        {
            var groups = profiles.Select((profile, index) =>
            {
                var endpoint = byProfile[profile];
                var host = Endpoint(profile.TargetSelectionKey);
                var kind = Uri.TryCreate(host, UriKind.Absolute, out var address) && address.Scheme is "http" or "https"
                    ? address.IsLoopback ? "Loopback" : "Network" : "Unknown";
                var range = Enumerable.Range(1, tasks.Count);
                return new DirectContinuation.Profile(index + 1, Array.IndexOf(endpoints, endpoint) + 1, kind,
                    range.Where(i => !seen.Contains((profile, i))).ToArray(),
                    range.Where(i => pending.Contains((profile, i))).ToArray(),
                    range.Where(i => transport.Contains((profile, i))).ToArray());
            }).ToArray();
            continuation(new DirectContinuation(1, id, planSha256!.ToLowerInvariant(), frozen.NutsScenarioIdentity!.Sha256,
                terminal?.Disposition?.ToString() ?? "NoTerminalReport", tasks.Count, groups));
        }
    }

    private string? Endpoint(string key)
    {
        const string separator = " @ ";
        var offset = key.LastIndexOf(separator, StringComparison.Ordinal);
        return offset < 0 || offset + separator.Length == key.Length ? null : key[(offset + separator.Length)..];
    }

    private sealed class EndpointCoverage(string label, ProviderBenchmarkPlannedProfile[] profiles, int tasks, bool calibration)
    {
        public ProviderBenchmarkPlannedProfile[] Profiles { get; } = profiles;
        public int Unfinished { get; set; }
        public List<DateTimeOffset> Completed { get; } = [];
        private readonly SortedDictionary<string, int> outcomes = new(StringComparer.Ordinal);
        private readonly DirectProfileComparison? comparison = calibration ? new() : null;

        public void Record(ProviderBenchmarkPlannedProfile profile, ProviderModelBenchmarkTaskEvidenceArchive task, string outcome)
        {
            Completed.Add(task.CapturedAtUtc);
            outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;
            comparison?.Record(profile, task, outcome);
        }

        public void Write(TextWriter writer)
        {
            var planned = Profiles.Length * tasks;
            var final = outcomes.Values.Sum();
            var routes = Profiles.Select(p => p.TargetSelectionKey).Distinct(StringComparer.Ordinal).Count();
            var graded = outcomes.GetValueOrDefault("Correct") + outcomes.GetValueOrDefault("WrongContent") +
                outcomes.GetValueOrDefault("InvalidFormat");
            writer.WriteLine($"{label} ({routes} {(routes == 1 ? "route" : "routes")}) {final}/{planned} final, {Unfinished} unfinished, " +
                $"{planned - final - Unfinished} without receipts, {graded} graded, {final - graded} ungraded.");
            if (final != 0) writer.WriteLine("  " + string.Join(", ", outcomes.Select(pair => $"{pair.Key} {pair.Value}")));
            comparison?.Write(writer, Profiles, tasks);
        }
    }

    private bool SameRoutes(List<string>? actual, List<string>? planned) =>
        planned is null ? actual is null : actual?.SequenceEqual(planned, StringComparer.Ordinal) == true;

    private T Read<T>(string path, string? expectedSha256 = null)
    {
        if (new FileInfo(path).LinkTarget != null)
            throw new InvalidDataException("Expected a regular evidence file.");
        using var stream = File.OpenRead(path);
        if (expectedSha256 is not null)
        {
            // A self-consistent subset of a run could otherwise pass if its plan and terminal report both changed.
            if (!string.Equals(Convert.ToHexString(SHA256.HashData(stream)), expectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(typeof(T) == typeof(NutsBenchmarkScenario)
                    ? "The scenario differs from the pinned SHA-256." : typeof(T) == typeof(StockLedger)
                        ? "The stock ledger differs from the pinned SHA-256." : "The saved benchmark plan differs from the pinned SHA-256.");
            stream.Position = 0;
        }
        return JsonSerializer.Deserialize<T>(stream, options) ?? throw new InvalidDataException("Empty evidence file.");
    }
}
