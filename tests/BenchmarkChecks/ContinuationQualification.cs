using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed partial class BenchmarkFaultQualification
{
    private bool routePresent = true;
    private bool interruptAfterFirst;
    private int continuationCalls;
    private int timeoutOnCall;
    private string routeRevision = "fixture-v1";

    private const string PassagePath = "references/stock.txt";
    private const string Passage = "7 8";
    private const string PassageRefusal = "I cannot answer because I cannot verify the source of the stock figures.";

    private static NutsScenarioAttachment StockReference(string text) =>
        new(PassagePath, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))), text);

    // The simulated provider sees only the outbound messages. It cannot read the scenario answer key.
    private static string AnswerFromPassage(IEnumerable<ChatMessage> messages)
    {
        var prompt = messages.Single(message => message.Role == ChatRole.User).Text;
        using var data = JsonDocument.Parse(prompt.Split('\n').Single(line => line.StartsWith("[{", StringComparison.Ordinal)));
        var file = data.RootElement.EnumerateArray().Single();
        var text = file.GetProperty("text").GetString();
        if (file.GetProperty("path").GetString() != PassagePath || text != Passage || prompt.Contains("15", StringComparison.Ordinal))
            throw new InvalidDataException("The resumed request lost its reference or exposed the answer.");
        if (prompt.Contains("Case 3:", StringComparison.Ordinal)) return PassageRefusal;
        return JsonSerializer.Serialize(new { sum = text.Split(' ').Sum(int.Parse) });
    }

    public async Task VerifyContinuationAsync(Guid? reopenedFixture = null)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var api = serviceType.GetMethod("ContinueDirectAsync", flags)!;
        var archive = serviceType.GetMethod("WriteArchiveAsync", flags)!;
        var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        static NutsBenchmarkScenario Scenario(bool withPassage) => new()
        {
            Name = "Resume fixture",
            Attachments = withPassage ? [StockReference(Passage)] : null,
            Cases = Enumerable.Range(1, 4).Select(number => new NutsBenchmarkCase
            {
                TeamKey = "fixture", Role = "fixture", Name = $"Case {number}",
                Prompt = withPassage ? $"Case {number}: add the two quantities in the reference and return the sum." : $"Fixture {number}",
                Expected = new() { ["sum"] = JsonSerializer.SerializeToElement(15) }
            }).ToList()
        };
        var scenario = Scenario(withPassage: reopenedFixture.HasValue);
        var route = model.SelectionKey;
        var parent = new ProviderModelBenchmarkReport
        {
            ExecutionKind = "DirectProvider", EffectiveTargets = [route], RequestedTargets = [route], BlockedTargets = [],
            Disposition = ProviderBenchmarkRunDisposition.Running, DirectRouteRevisions = new() { [route] = routeRevision },
            PlannedTasksPerProfile = scenario.Cases.Select(t => t.Name).ToList(),
            PlannedProfiles = [new(route, "fixture", 512, 64, null)]
        };
        var freeze = typeof(NutsBenchmarkAssessment).GetMethod("Freeze", flags)!;
        freeze.Invoke(assessment, [scenario, parent]);

        Task Save(string name) => (Task)archive.Invoke(Service("continuation"), [parent, name])!;
        async Task<object> Preview(object? approved = null, CancellationToken token = default, bool retry = false, int timeout = 5)
        {
            // A new scoped service for every call. Nothing in memory may substitute for evidence.
            var service = Service(scenario.Attachments == null ? "continuation" : "passage-continuation");
            var task = (Task)api.Invoke(service, [parent.RunId, scenario, route, timeout, retry, approved, token])!;
            await task;
            return task.GetType().GetProperty("Result")!.GetValue(task)!;
        }
        T Field<T>(object value, string name) => (T)value.GetType().GetProperty(name, flags | BindingFlags.Public)!.GetValue(value)!;
        async Task Blocked(Func<Task<object>> action)
        {
            try { await action(); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or OperationCanceledException) { return; }
            throw new InvalidDataException("Unsafe continuation was accepted.");
        }

        if (reopenedFixture is Guid reopened)
        {
            parent.RunId = reopened;
            scenario.Attachments = null;
            await Blocked(() => Preview());
            scenario.Attachments = [StockReference("8 7")];
            await Blocked(() => Preview());
            scenario.Attachments = [StockReference(Passage)];
            scenario.Cases[0].Expected["sum"] = JsonSerializer.SerializeToElement(16);
            await Blocked(() => Preview());
            scenario = Scenario(withPassage: true);
            var readOnly = await Preview(retry: true);
            if (Field<int>(readOnly, "Calls") != 0 || Field<int>(readOnly, "ExhaustedFailures") != 1 ||
                Field<int>(readOnly, "Missing") != 3 || Field<int>(readOnly, "MaximumSubjectAttempts") != 2 ||
                Field<Guid[]>(readOnly, "Children").Length != 2 || continuationCalls != 0)
                throw new InvalidDataException("The child process did not recover the two-attempt boundary.");
            Console.WriteLine("Reopened a two-attempt case with zero eligible retries. Rejected missing and revised passages and a changed scoring key.");
            return;
        }

        await Save("plan.json");
        var planPath = Path.Combine(directory, parent.RunId.ToString("N"), "plan.json");
        var bytes = await File.ReadAllBytesAsync(planPath);
        var preview = await Preview();
        if (Field<int>(preview, "Missing") != 4 || continuationCalls != 0)
            throw new InvalidDataException("Preview dispatched work or lost cases.");
        using (File.Open(Path.Combine(directory, "Continuations", parent.RunId.ToString("N"), "writer.lock"),
            FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            await Blocked(() => Preview(preview));
        routePresent = false;
        await Blocked(() => Preview(preview));
        routePresent = true;
        routeRevision = "fixture-v2";
        await Blocked(() => Preview(preview));
        routeRevision = "fixture-v1";
        await Blocked(() => Preview(preview, new CancellationToken(true)));
        scenario.Cases.Reverse();
        await Blocked(() => Preview(preview));
        scenario.Cases.Reverse();
        interruptAfterFirst = true;
        var stopped = await Preview(preview);
        var firstChild = Field<Guid[]>(stopped, "Children").Single();
        if (continuationCalls != 1) throw new InvalidDataException("Host loss did not stop dispatch.");
        interruptAfterFirst = false;
        await Blocked(() => Preview(preview));
        var afterStop = await Preview();
        if (Field<int>(afterStop, "Missing") != 3 || Field<int>(afterStop, "OperationalFailures") != 1)
            throw new InvalidDataException("Outage lost the remaining queue.");
        var completed = await Preview(afterStop);
        var lastChild = Field<Guid[]>(completed, "Children").Single(x => x != firstChild);
        var restored = await Service("continuation").LoadStoredEvidenceAsync(lastChild);
        if (restored?.DirectParent is not { TaskOrdinals: [2, 3, 4] } binding ||
            binding.RunId != parent.RunId || restored.Targets.Single().Profiles.Single().Tasks.Any(t => t.AnswerCorrect != true))
            throw new InvalidDataException("Unexpected child mapping or results.");
        var final = await Preview();
        if (Field<int>(final, "Missing") != 0 || Field<int>(final, "OperationalFailures") != 1 ||
            continuationCalls != 4 || !File.ReadAllBytes(planPath).SequenceEqual(bytes))
            throw new InvalidDataException("Continuation changed the parent, lost cases or repeated work.");
        await Blocked(() => Preview(afterStop));
        await Blocked(() => Preview(final));
        var ledger = Path.Combine(directory, "Continuations", parent.RunId.ToString("N"));
        var tail = Path.Combine(ledger, $"00000002-{lastChild:N}.json");
        var tailBytes = File.ReadAllBytes(tail);
        File.Move(tail, tail + ".removed");
        var withoutTail = await Preview();
        if (Field<int>(withoutTail, "Missing") != 0 || Field<int>(withoutTail, "OperationalFailures") != 1 ||
            !Field<Guid[]>(withoutTail, "Children").SequenceEqual([firstChild, lastChild]) ||
            Field<int>(withoutTail, "RecoveredLinks") != 1 ||
            continuationCalls != 4 || File.Exists(tail))
            throw new InvalidDataException("A missing final link exposed already completed work for dispatch.");
        await Blocked(() => Preview(afterStop));
        File.Move(tail + ".removed", tail);
        if (!File.ReadAllBytes(tail).SequenceEqual(tailBytes))
            throw new InvalidDataException("Reconciliation rewrote a saved link.");
        var childReceipt = Directory.GetFiles(Path.Combine(directory, lastChild.ToString("N")), "task-*.json").First();
        File.Move(childReceipt, childReceipt + ".removed");
        await Blocked(() => Preview());
        File.Move(childReceipt + ".removed", childReceipt);

        // A damaged summary must not make a completed call eligible for an operational retry.
        var correctReceipt = File.ReadAllBytes(childReceipt);
        var changed = JsonNode.Parse(correctReceipt)!.AsObject();
        changed["failure"] = "TimedOut";
        File.WriteAllText(childReceipt, changed.ToJsonString());
        await Blocked(() => Preview(retry: true));
        changed["succeeded"] = false;
        changed["responseCompleted"] = false;
        foreach (var key in new[] { "answerCorrect", "nutsAnswerCorrect", "nutsResponseFormatValid" })
            changed.Remove(key);
        changed["attempts"]![0]!["failure"] = "TimedOut";
        changed["attempts"]![0]!.AsObject().Remove("answerCorrect");
        File.WriteAllText(childReceipt, changed.ToJsonString());
        await Blocked(() => Preview(retry: true));
        File.WriteAllBytes(childReceipt, correctReceipt);

        var retry = await Preview(retry: true);
        await Blocked(() => Preview(retry));
        var retried = await Preview(retry, retry: true);
        var childIds = Field<Guid[]>(retried, "Children");
        var retryChild = await Service("continuation").LoadStoredEvidenceAsync(childIds[^1]);
        var closed = await Preview();
        if (childIds.Length != 3 || retryChild?.DirectParent is not { TaskOrdinals: [1], RetryOperational: true } ||
            Field<int>(closed, "Missing") != 0 || Field<int>(closed, "OperationalFailures") != 0 || continuationCalls != 5)
            throw new InvalidDataException("Retry repeated graded work or left an open case.");
        await Blocked(() => Preview(retry, retry: true));

        var savedLinks = Directory.GetFiles(ledger, "*.json");
        foreach (var link in savedLinks) File.Move(link, link + ".removed");
        var fromPlans = await Preview(retry: true);
        if (Field<int>(fromPlans, "RecoveredLinks") != 3 || Field<int>(fromPlans, "Missing") != 0 ||
            Field<int>(fromPlans, "OperationalFailures") != 0 || !Field<Guid[]>(fromPlans, "Children").SequenceEqual(childIds) ||
            Directory.EnumerateFiles(ledger, "*.json").Any() || continuationCalls != 5)
            throw new InvalidDataException("Reopening child plans lost the retry order or rewrote the log.");

        var childPlan = Path.Combine(directory, lastChild.ToString("N"), "plan.json");
        var originalChild = File.ReadAllBytes(childPlan);
        var edited = JsonNode.Parse(originalChild)!;
        var bindingNode = edited["report"]!["directParent"]!.AsObject();
        bindingNode["linkOrdinal"] = 1;
        File.WriteAllText(childPlan, edited.ToJsonString());
        await Blocked(() => Preview());
        bindingNode["linkOrdinal"] = 4;
        File.WriteAllText(childPlan, edited.ToJsonString());
        await Blocked(() => Preview());
        bindingNode.Remove("linkOrdinal");
        File.WriteAllText(childPlan, edited.ToJsonString());
        await Blocked(() => Preview());
        foreach (var link in savedLinks) File.Move(link + ".removed", link);
        await Blocked(() => Preview());
        var oldLink = JsonNode.Parse(tailBytes)!;
        oldLink["parent"]!.AsObject().Remove("linkOrdinal");
        File.WriteAllText(tail, oldLink.ToJsonString());
        await Blocked(() => Preview());
        var terminalFile = Path.Combine(directory, lastChild.ToString("N"), "report.json");
        var originalTerminal = File.ReadAllBytes(terminalFile);
        var oldReport = JsonNode.Parse(originalTerminal)!;
        oldReport["report"]!["directParent"]!.AsObject().Remove("linkOrdinal");
        File.WriteAllText(terminalFile, oldReport.ToJsonString());
        var linkedLegacy = await Preview();
        if (Field<int>(linkedLegacy, "Missing") != 0 || Field<int>(linkedLegacy, "RecoveredLinks") != 0 || continuationCalls != 5)
            throw new InvalidDataException("An intact older continuation changed the dispatch decision.");
        File.WriteAllBytes(tail, tailBytes);
        File.WriteAllBytes(childPlan, originalChild);
        File.WriteAllBytes(terminalFile, originalTerminal);
        Console.WriteLine("Passed lost final link, full log recovery, retry order, conflicting and incomplete sequences, and old links.");

        // A timeout must stop dispatch both inside a profile and on its last task.
        var singleProfile = parent.PlannedProfiles;
        foreach (var stopAt in new[] { 2, 4 })
        {
            parent.RunId = Guid.NewGuid();
            parent.PlannedProfiles = [.. singleProfile, new(route, "next", 1024, 64, null)];
            await Save("plan.json");
            continuationCalls = 0;
            timeoutOnCall = stopAt;
            var before = await Preview();
            var interrupted = await Preview(before);
            timeoutOnCall = 0;
            var log = Path.Combine(directory, "Continuations", parent.RunId.ToString("N"));
            var savedLink = Directory.GetFiles(log, "*.json").Single();
            File.Move(savedLink, savedLink + ".removed");
            var remaining = await Preview();
            if (continuationCalls != stopAt || Field<Guid[]>(interrupted, "Children").Length != 1 ||
                Field<int>(remaining, "RecoveredLinks") != 1 ||
                Field<int>(remaining, "Missing") != 8 - stopAt || Field<int>(remaining, "OperationalFailures") != 1)
                throw new InvalidDataException($"Dispatch continued past a timeout on call {stopAt}.");
            await Blocked(() => Preview(before));
            await Preview(remaining);
            var resumed = await Preview();
            if (continuationCalls != 8 || Field<int>(resumed, "Missing") != 0 ||
                Field<int>(resumed, "OperationalFailures") != 1 || Field<int>(resumed, "RecoveredLinks") != 1 ||
                File.Exists(savedLink) || !Directory.EnumerateFiles(log, "00000002-*.json").Any())
                throw new InvalidDataException("A fresh continuation lost work or repeated a timed-out case.");
        }
        parent.PlannedProfiles = singleProfile;
        Console.WriteLine("Passed continuation timeouts within and between profiles, fresh preview and exact remaining sends.");

        parent.RunId = Guid.NewGuid();
        parent.MaximumSubjectAttempts = 2;
        scenario = Scenario(withPassage: true);
        freeze.Invoke(assessment, [scenario, parent]);
        await Save("plan.json");
        continuationCalls = 0;
        var reviewed = await Preview();
        var stockPlan = Path.Combine(directory, parent.RunId.ToString("N"), "plan.json");
        var originalPlan = await File.ReadAllBytesAsync(stockPlan);
        if (Field<string>(reviewed, "PlanSha256") != Convert.ToHexString(SHA256.HashData(originalPlan)) ||
            !Field<bool>(reviewed, "OriginalRevisionKnown") || Field<string>(reviewed, "Revision") != routeRevision ||
            Field<int>(reviewed, "Calls") != 4 || Field<int>(reviewed, "MaximumSubjectAttempts") != 2)
            throw new InvalidDataException("The stock preview lost the frozen plan, model revision or call allowance.");
        await Blocked(() => Preview(reviewed, timeout: 6));
        routeRevision = "fixture-v2";
        await Blocked(() => Preview(reviewed));
        routeRevision = "fixture-v1";
        scenario.Cases[0].Expected["sum"] = JsonSerializer.SerializeToElement(16);
        await Blocked(() => Preview(reviewed));
        scenario = Scenario(withPassage: true);

        // Change just one valid setting in the disposable plan. A new preview must work,
        // but the previously reviewed one cannot dispatch against the altered plan.
        foreach (var (setting, initial, changedValue) in new[] { ("maximumSubjectAttempts", 2, 3), ("outputTokens", 64, 128) })
        {
            var modified = JsonNode.Parse(originalPlan)!;
            var report = modified["report"]!;
            var owner = setting == "maximumSubjectAttempts" ? report : report["plannedProfiles"]![0]!;
            if (owner[setting]?.GetValue<int>() != initial)
                throw new InvalidDataException($"Missing original stock setting {setting}.");
            owner[setting] = changedValue;
            await File.WriteAllTextAsync(stockPlan, modified.ToJsonString());
            if (Field<int>(await Preview(), "Calls") != 4)
                throw new InvalidDataException("The modified stock plan was not independently eligible.");
            await Blocked(() => Preview(reviewed));
        }
        await File.WriteAllBytesAsync(stockPlan, originalPlan);
        if (continuationCalls != 0) throw new InvalidDataException("A stale stock preview reached the provider.");
        interruptAfterFirst = true;
        await Preview(reviewed);
        var firstFailure = await Preview(retry: true);
        if (Field<int>(firstFailure, "Calls") != 1 || Field<int>(firstFailure, "MaximumSubjectAttempts") != 2)
            throw new InvalidDataException("A fresh service lost the original retry allowance.");
        // A valid digest and identical sum for a different source must not authorize dispatch.
        scenario.Attachments = [StockReference("8 7")];
        await Blocked(() => Preview(firstFailure, retry: true));
        if (continuationCalls != 1) throw new InvalidDataException("A revised reference reached the provider.");
        scenario.Attachments = [StockReference(Passage)];
        await Preview(firstFailure, retry: true);
        var exhausted = await Preview(retry: true);
        if (Field<int>(exhausted, "Calls") != 0 || Field<int>(exhausted, "ExhaustedFailures") != 1)
            throw new InvalidDataException("Another restart reset the two-call allowance.");
        await Blocked(() => Preview(exhausted, retry: true));
        await Blocked(() => Preview(firstFailure, retry: true));
        if (continuationCalls != 2) throw new InvalidDataException("The exhausted case was dispatched again.");
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        foreach (var argument in new[] { Assembly.GetExecutingAssembly().Location, "--verify-benchmark", "--reopen-limit-fixture", directory, parent.RunId.ToString() })
            start.ArgumentList.Add(argument);
        using (var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the fixture reader."))
        using (var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
        {
            try { await process.WaitForExitAsync(deadline.Token); }
            finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            if (process.ExitCode != 0) throw new InvalidDataException("Attempt limit was not retained across processes.");
        }

        // A separate task on the same host still owns its own allowance.
        await Preview(await Preview());
        interruptAfterFirst = false;
        var mixed = await Preview(retry: true);
        if (Field<int>(mixed, "OperationalFailures") != 2 || Field<int>(mixed, "Calls") != 1 ||
            Field<int>(mixed, "ExhaustedFailures") != 1 || Field<int>(mixed, "Missing") != 2)
            throw new InvalidDataException("The preview did not separate exhausted and eligible cases.");
        var mixedRetry = await Preview(mixed, retry: true);
        var eligibleChild = await Service("continuation").LoadStoredEvidenceAsync(Field<Guid[]>(mixedRetry, "Children").Last());
        if (eligibleChild?.DirectParent is not { TaskOrdinals: [2], RetryOperational: true } || continuationCalls != 4)
            throw new InvalidDataException("The approved retry did not select only the eligible task.");
        if (eligibleChild.Targets.Single().Profiles.Single().Tasks.Single().AnswerCorrect != true)
            throw new InvalidDataException("The simulated provider did not answer from the original passage.");
        var finish = await Preview(await Preview());
        var reader = Service("passage-continuation");
        var finalChild = await reader.LoadStoredEvidenceAsync(Field<Guid[]>(finish, "Children").Last());
        if (finalChild?.DirectParent is not { TaskOrdinals: [3, 4] } finalMapping ||
            finalMapping.PlanSha256 != Field<string>(reviewed, "PlanSha256") || finalMapping.Revision != routeRevision ||
            finalChild.Targets.Single().Profiles.Single().Tasks is not [var declined, { AnswerCorrect: true }])
            throw new InvalidDataException("The final child lost the reviewed identity or skipped the task following a refusal.");
        var refusal = await reader.LoadTaskEvidenceAsync(declined.EvidenceArtifactId);
        if (refusal is not { ResponseText: PassageRefusal, ResponseCompleted: true, AttemptCount: 1,
                NutsResponseFormatValid: false, NutsAnswerCorrect: false, Attempts: [{ Completed: true }] })
            throw new InvalidDataException("The original refusal or its single attempt was lost.");
        var complete = await Preview(retry: true);
        if (Field<int>(complete, "Calls") != 0 || Field<int>(complete, "Missing") != 0 ||
            Field<int>(complete, "OperationalFailures") != 1 || Field<int>(complete, "ExhaustedFailures") != 1 || continuationCalls != 6)
            throw new InvalidDataException("Completing the remaining tasks lost the exhausted case or repeated work.");
        parent.RunId = Guid.NewGuid();
        parent.MaximumSubjectAttempts = 0;
        await Save("plan.json");
        await Blocked(() => Preview());
        parent.MaximumSubjectAttempts = null;
        Console.WriteLine("Passed per-case attempt limits, repeated outages, mixed eligibility, frozen stock approvals and single-attempt refusal recovery.");

        scenario = Scenario(withPassage: false);
        freeze.Invoke(assessment, [scenario, parent]);
        parent.RunId = Guid.NewGuid();
        parent.DirectRouteRevisions = null;
        await Save("plan.json");
        await Blocked(() => Preview());
        parent.Disposition = ProviderBenchmarkRunDisposition.Cancelled;
        parent.CompletedAtUtc = DateTimeOffset.UtcNow;
        await Save("report.json");
        var legacy = await Preview();
        if (Field<bool>(legacy, "OriginalRevisionKnown") || Field<int>(legacy, "Missing") != 4 ||
            Field<int?>(legacy, "MaximumSubjectAttempts") is not null)
            throw new InvalidDataException("Legacy revision attribution was invented.");
        Console.WriteLine("Passed direct continuation preview, writer exclusion, cancellation, route and scenario changes, host loss, partial recovery, duplicate and stale rejection, child mapping, lost receipt, explicit operational retry, eventual closure and legacy active-run protection.");
    }
}
