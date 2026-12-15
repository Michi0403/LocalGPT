using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed partial class BenchmarkFaultQualification
{
    private bool routePresent = true;
    private bool interruptAfterFirst;
    private int continuationCalls;
    private int timeoutOnCall;
    private string routeRevision = "fixture-v1";

    private async Task VerifyContinuationAsync()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var api = serviceType.GetMethod("ContinueDirectAsync", flags)!;
        var archive = serviceType.GetMethod("WriteArchiveAsync", flags)!;
        var assessment = new NutsBenchmarkAssessment(null!, null!, NullLogger<NutsBenchmarkAssessment>.Instance);
        var scenario = new NutsBenchmarkScenario
        {
            Name = "Resume fixture",
            Cases = Enumerable.Range(1, 4).Select(number => new NutsBenchmarkCase
            {
                TeamKey = "fixture", Role = "fixture", Name = $"Case {number}", Prompt = $"Fixture {number}",
                Expected = new() { ["sum"] = JsonSerializer.SerializeToElement(15) }
            }).ToList()
        };
        var route = model.SelectionKey;
        var parent = new ProviderModelBenchmarkReport
        {
            ExecutionKind = "DirectProvider", EffectiveTargets = [route], RequestedTargets = [route], BlockedTargets = [],
            Disposition = ProviderBenchmarkRunDisposition.Running, DirectRouteRevisions = new() { [route] = routeRevision },
            PlannedTasksPerProfile = scenario.Cases.Select(t => t.Name).ToList(),
            PlannedProfiles = [new(route, "fixture", 512, 64, null)]
        };
        typeof(NutsBenchmarkAssessment).GetMethod("Freeze", flags)!.Invoke(assessment, [scenario, parent]);

        Task Save(string name) => (Task)archive.Invoke(Service("continuation"), [parent, name])!;
        async Task<object> Preview(object? approved = null, CancellationToken token = default, bool retry = false)
        {
            // A new scoped service for every call. Nothing in memory may substitute for evidence.
            var task = (Task)api.Invoke(Service("continuation"), [parent.RunId, scenario, route, 5, retry, approved, token])!;
            await task;
            return task.GetType().GetProperty("Result")!.GetValue(task)!;
        }
        T Field<T>(object value, string name) => (T)value.GetType().GetProperty(name)!.GetValue(value)!;
        async Task Blocked(Func<Task<object>> action)
        {
            try { await action(); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or OperationCanceledException) { return; }
            throw new InvalidDataException("Unsafe continuation was accepted.");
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
        var childReceipt = Directory.GetFiles(Path.Combine(directory, lastChild.ToString("N")), "task-*.json").First();
        File.Move(childReceipt, childReceipt + ".removed");
        await Blocked(() => Preview());
        File.Move(childReceipt + ".removed", childReceipt);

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
            var remaining = await Preview();
            if (continuationCalls != stopAt || Field<Guid[]>(interrupted, "Children").Length != 1 ||
                Field<int>(remaining, "Missing") != 8 - stopAt || Field<int>(remaining, "OperationalFailures") != 1)
                throw new InvalidDataException($"Dispatch continued past a timeout on call {stopAt}.");
            await Blocked(() => Preview(before));
            await Preview(remaining);
            var resumed = await Preview();
            if (continuationCalls != 8 || Field<int>(resumed, "Missing") != 0 ||
                Field<int>(resumed, "OperationalFailures") != 1)
                throw new InvalidDataException("A fresh continuation lost work or repeated a timed-out case.");
        }
        parent.PlannedProfiles = singleProfile;
        Console.WriteLine("Passed continuation timeouts within and between profiles, fresh preview and exact remaining sends.");

        parent.RunId = Guid.NewGuid();
        parent.DirectRouteRevisions = null;
        await Save("plan.json");
        await Blocked(() => Preview());
        parent.Disposition = ProviderBenchmarkRunDisposition.Cancelled;
        parent.CompletedAtUtc = DateTimeOffset.UtcNow;
        await Save("report.json");
        var legacy = await Preview();
        if (Field<bool>(legacy, "OriginalRevisionKnown") || Field<int>(legacy, "Missing") != 4)
            throw new InvalidDataException("Legacy revision attribution was invented.");
        Console.WriteLine("Passed direct continuation preview, writer exclusion, cancellation, route and scenario changes, host loss, partial recovery, duplicate and stale rejection, child mapping, lost receipt, explicit operational retry, eventual closure and legacy active-run protection.");
    }
}
