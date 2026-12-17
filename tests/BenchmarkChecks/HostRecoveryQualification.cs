using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Net;
using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;

internal sealed partial class BenchmarkFaultQualification
{
    private int hostSends;
    private Exception hostInterruption = new HttpRequestException("Temporary fixture outage.");
    private readonly List<TimeSpan> availabilityWaits = [];
    private CancellationTokenSource? cancelProbe;

    private Task<bool> SimulateReturn(ProviderModelReference candidate, TimeSpan wait, CancellationToken token)
    {
        if (candidate.StableId != model.StableId) throw new InvalidDataException("A recovery changed the host.");
        availabilityWaits.Add(wait);
        cancelProbe?.Cancel();
        token.ThrowIfCancellationRequested();
        return Task.FromResult(routePresent);
    }

    private async Task VerifyHostRecoveryAsync()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var local2 = new ProviderModelReference { ModelName = "next" };
        var other = new ProviderModelReference { ModelName = "remote", Endpoint = "http://example.invalid:11434" };
        ProviderModelReference[] models = [model, local2, other];
        var order = (List<ProviderModelReference>)serviceType.GetMethod("AlternateHosts", flags)!
            .Invoke(Service("host-return"), [models])!;
        if (!order.SequenceEqual([model, other, local2])) throw new InvalidDataException("The second host is starved.");

        var profileType = serviceType.GetNestedType("BenchmarkProfile", BindingFlags.NonPublic)!;
        var hostType = serviceType.GetNestedType("DirectHost", BindingFlags.NonPublic)!;
        var taskType = serviceType.GetNestedType("BenchmarkTask", BindingFlags.NonPublic)!;
        var answerCheck = taskType.GetConstructors().Single().GetParameters()[^1].ParameterType;
        var input = Array.CreateInstance(taskType, 3);
        for (int i = 0; i < input.Length; i++)
            input.SetValue(Activator.CreateInstance(taskType, [$"task-{i}", "controlled", Array.Empty<string>(), true, 0, false, false,
                new Dictionary<string, JsonElement> { ["sum"] = JsonSerializer.SerializeToElement(15) }, Enum.ToObject(answerCheck, 0)]), i);

        foreach (var mode in new[] { "online", "absent", "changed", "cancel", "unpinned",
            "gateway", "service", "gateway-timeout", "request-timeout", "bad-request", "broken-stream",
            "live-return", "live-changed" })
        {
            HttpStatusCode? status = mode switch
            {
                "gateway" => HttpStatusCode.BadGateway,
                "service" or "live-return" or "live-changed" => HttpStatusCode.ServiceUnavailable,
                "gateway-timeout" => HttpStatusCode.GatewayTimeout,
                "request-timeout" => HttpStatusCode.RequestTimeout,
                "bad-request" => HttpStatusCode.BadRequest,
                _ => null
            };
            hostInterruption = mode == "broken-stream"
                ? new HttpIOException(HttpRequestError.ResponseEnded, "Interrupted response.")
                : new HttpRequestException("Temporary fixture outage.", null, status);
            var expectedFailure = mode == "broken-stream" ? ProviderBenchmarkTaskFailure.ProviderFailure :
                status.HasValue ? ProviderBenchmarkTaskFailure.ProviderHttpFailure : ProviderBenchmarkTaskFailure.ProviderConnectionFailure;
            var service = Service(mode is "live-return" or "live-changed" ? "host-http-return" : "host-return");
            var id = Guid.NewGuid();
            var host = Activator.CreateInstance(hostType)!;
            var profile = Activator.CreateInstance(profileType, ["test", 512, 64, null])!;
            profileType.GetProperty("Host", flags)!.SetValue(profile, host);
            profileType.GetProperty("PinnedRevision", flags)!.SetValue(profile, mode == "unpinned" ? null : "fixture-v1");
            var result = new ProviderModelBenchmarkProfileResult { ProfileName = "test", ContextTokens = 512, OutputTokens = 64 };
            var plan = new ProviderModelBenchmarkReport
            {
                RunId = id, PlannedProfiles = [new(model.SelectionKey, "test", 512, 64, null)],
                PlannedTasksPerProfile = ["task-0", "task-1", "task-2"]
            };
            await (Task)serviceType.GetMethod("WriteArchiveAsync", flags)!.Invoke(service, [plan, "plan.json"])!;
            using var stop = new CancellationTokenSource();
            hostSends = 0;
            availabilityWaits.Clear();
            routePresent = mode is not ("absent" or "gateway" or "service" or "gateway-timeout" or "request-timeout" or "broken-stream");
            routeRevision = mode is "changed" or "live-changed" ? "fixture-v2" : "fixture-v1";
            cancelProbe = mode == "cancel" ? stop : null;
            Action<string> quiet = _ => { };
            try
            {
                await (Task)serviceType.GetMethod("RunProfileAsync", flags)!
                    .Invoke(service, [id, model, profile, result, input, 60, 0, 1, quiet, quiet, null, null, stop.Token])!;
                if (mode == "cancel") throw new InvalidDataException("Probe cancellation was swallowed.");
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
            finally { cancelProbe = null; }
            var expected = mode is "online" or "bad-request" or "live-return" ? 3 : 1;
            var receipts = Directory.GetFiles(Path.Combine(directory, id.ToString("N")), "task-*.json");
            if (hostSends != expected || result.Tasks.Count != expected || receipts.Length != expected ||
                result.Tasks[0].Failure != expectedFailure ||
                !result.Tasks.Select(t => t.TaskName).SequenceEqual(plan.PlannedTasksPerProfile.Take(expected)) ||
                result.Tasks.Skip(1).Any(t => t.AnswerCorrect != true) ||
                !availabilityWaits.SequenceEqual(mode is "unpinned" or "bad-request" ? [] : new[] { TimeSpan.FromSeconds(7) }))
                throw new InvalidDataException($"Host recovery changed a case or call budget ({mode}, {hostSends}, {receipts.Length}).");

            if (mode != "absent") continue;
            var check = serviceType.GetMethod("CheckDirectHostAsync", flags)!;
            async Task<bool> NextTarget() => await (Task<bool>)check.Invoke(service, [host, model, "fixture-v1", 60, quiet, stop.Token])!;
            if (await NextTarget()) throw new InvalidDataException("An offline host accepted a model.");
            routePresent = true;
            if (!await NextTarget() || !availabilityWaits.Skip(1).SequenceEqual([TimeSpan.Zero, TimeSpan.Zero]))
                throw new InvalidDataException("A later target could not pick up a returning host.");
        }
        routePresent = true;
        routeRevision = "fixture-v1";
        Console.WriteLine("Passed direct NUTS rotation, reconnect, gateway and stream outages, request error, revision change, missing pin and cancellation.");
    }
}
