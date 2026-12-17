using System.Reflection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Validation.Neural;

internal sealed class PlanningStopFixture(TestFactory factory)
{
    private readonly LocalGptVocabularySnapshot vocabulary = new()
    {
        HumanStatusAnswered = "Answered", HumanStatusApproved = "Approved", HumanStatusConsumed = "Consumed",
        DeferredCompleted = "Completed", DeferredCompletedElsewhere = "Completed elsewhere"
    };

    private readonly MethodInfo observe = typeof(NutsNeuralPolicyService).GetMethod("ObserveCouncilTerminal",
        BindingFlags.Instance | BindingFlags.NonPublic)!;
    private readonly PropertyInfo marker = typeof(MultiModelCouncilResult).GetProperty("PlanningStop",
        BindingFlags.Instance | BindingFlags.NonPublic)!;

    private sealed class FixtureHttp(int status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage((HttpStatusCode)status));
    }

    internal async Task<MultiModelCouncilStep> PlannerAsync(NutsRouteRevision route, int status)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var context = new CouncilContextDelivery("test");
        var transmit = typeof(CouncilContextDelivery).GetMethod("SendOllamaAsync", flags)!;
        var failure = typeof(CouncilContextDelivery).GetMethod("TransportFailure", flags)!;
        using var client = new HttpClient(new FixtureHttp(status));
        async Task Send(string content = "fixture")
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "http://fixture.invalid/api/chat")
            {
                Content = JsonContent.Create(new { model = route.RouteKey, messages = new[] { new { role = "user", content } } })
            };
            using var response = await (Task<HttpResponseMessage>)transmit.Invoke(context, [client, request,
                HttpCompletionOption.ResponseHeadersRead, CancellationToken.None])!;
            Require((int)response.StatusCode == status, "Unexpected fixture HTTP outcome.");
        }
        Require(failure.Invoke(context, [route, true]) == null, "A skipped request was measured.");
        await Send();
        var firstFailure = failure.Invoke(context, [route, false]);
        if (status == 503)
        {
            // Only this arm retries. Pairing has to use its original request, not the recovery instruction.
            context = new CouncilContextDelivery("retry");
            await Send("changed for recovery");
        }
        var step = new MultiModelCouncilStep
        {
            ProjectContext = context.Receipt with { OllamaResponses = [.. context.Receipt.OllamaResponses] },
            Error = status == 200 ? null : "fixture"
        };
        if (status == 200)
            typeof(MultiModelCouncilStep).GetProperty("ExecutionRoute", flags)!.SetValue(step, route);
        else
            typeof(MultiModelCouncilStep).GetProperty("PlanningTransportFailure", flags)!
                .SetValue(step, failure.Invoke(context, [route, false]));
        if (status != 200)
        {
            if (status == 503)
            {
                var retry = typeof(MultiModelCouncilStep).GetProperty("PlanningRetry", flags)!;
                retry.SetValue(step, Activator.CreateInstance(retry.PropertyType, [firstFailure]));
                Require(!JsonSerializer.SerializeToElement(step).TryGetProperty("PlanningRetry", out _), "Retry metadata was serialized.");
            }
            await Send();
            Require(failure.Invoke(context, [route, false]) == null, "Multiple transmissions collapsed into one failure.");
        }
        return step;
    }

    internal void Exercise(NutsNeuralPolicyService policies, MultiModelCouncilRequest request, MultiModelCouncilResult result,
        NutsPolicyScope scope, string arm, bool legacy, MultiModelCouncilStep step)
    {
        var run = result.RunId;
        request.RunId = run;
        result.CoordinatedSourceWork = true;
        result.CouncilTeamKey = scope.TeamKey;
        result.Prompt = request.Prompt;
        result.CompletedAtUtc = DateTime.UtcNow;
        var kind = arm switch { "Ordinary" => "ManifestExhausted", "Fixed" => "PlannerFailed", _ => "PlannerTimedOut" };
        void Issue(bool cancelled = false) => observe.Invoke(policies, [request, result, vocabulary, new CancellationToken(cancelled)]);
        void Missing()
        {
            using var db = factory.CreateDbContext();
            Require(!db.NutsNeuralRecords.Any(x => x.Key == "council-terminal:" + run), "An ineligible planning failure was issued.");
        }

        // Text and a missing source cannot produce a failure. Only the internal coordinator signal can.
        result.FinalAnswer = kind;
        Issue();
        Missing();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var collector = typeof(NutsNeuralPolicyService).Assembly.GetType("LocalGPT.Services.SourcePlanningAttempts")!;
        var history = Activator.CreateInstance(collector, [scope.TeamKey, scope.Role]);
        var begin = collector.GetMethod("Begin", flags)!;
        var reject = collector.GetMethod("Reject", flags)!;
        var finish = collector.GetMethod("Finish", flags)!;
        begin.Invoke(history, null);
        reject.Invoke(history, [step, arm == "Ordinary"]);
        Require(finish.Invoke(history, [2]) == null, "Incomplete plan budget counted as exhausted.");
        begin.Invoke(history, null);
        Require(finish.Invoke(history, [2]) == null, "Unknown second attempt was counted.");
        reject.Invoke(history, [step, arm == "Ordinary"]);
        var stop = finish.Invoke(history, [2]);
        Require(stop?.GetType().GetProperty("Failure")!.GetValue(stop)?.ToString() == kind, "Incorrect live planner disposition.");
        marker.SetValue(result, stop);
        if (arm == "Fixed")
        {
            var retry = typeof(MultiModelCouncilStep).GetProperty("PlanningRetry", flags)!;
            var original = retry.GetValue(step);
            retry.SetValue(step, Activator.CreateInstance(retry.PropertyType, new object?[] { null }));
            begin.Invoke(history, null);
            reject.Invoke(history, [step, false]);
            Require(finish.Invoke(history, [2]) == null, "A retry with an unknown first failure received credit.");
            retry.SetValue(step, original);
        }
        begin.Invoke(history, null);
        reject.Invoke(history, [new MultiModelCouncilStep { Error = "Timeout" }, false]);
        Require(finish.Invoke(history, [2]) == null, "A plain error string became a transport failure.");
        Require(!JsonSerializer.SerializeToElement(result).TryGetProperty("PlanningStop", out _), "Private marker was serialized.");
        if (legacy)
        {
            Issue();
            Missing();
            return;
        }
        Issue(cancelled: true);
        request.IncludeMemory = false;
        Issue();
        request.IncludeMemory = true;
        request.SaveToMemory = false;
        Issue();
        request.SaveToMemory = true;
        result.Prompt = "changed";
        Issue();
        result.Prompt = request.Prompt;
        result.CompletedAtUtc = DateTime.UnixEpoch;
        Issue();
        result.CompletedAtUtc = DateTime.UtcNow;
        Missing();

        using (var db = factory.CreateDbContext())
        {
            var pending = new HumanCollaborationRequest { CouncilRunId = run, Status = "Pending" };
            db.HumanCollaborationRequests.Add(pending);
            db.SaveChanges();
            Issue();
            Missing();
            pending.Status = vocabulary.HumanStatusAnswered;
            var deferred = new DeferredDxAiInvocation { CouncilRunId = run, ApprovalRequestId = pending.Id,
                OperationId = Guid.NewGuid(), Status = "Pending approval" };
            db.DeferredDxAiInvocations.Add(deferred);
            db.SaveChanges();
            Issue();
            Missing();
            deferred.Status = "Executing";
            db.SaveChanges();
            Issue();
            Missing();
            deferred.Status = vocabulary.DeferredCompleted;
            db.SaveChanges();
        }
        Issue();
        Issue();
        using var check = factory.CreateDbContext();
        Require(check.NutsNeuralRecords.Count(x => x.Key == "council-terminal:" + run ||
            x.Key == "guest-proof:council-terminal:" + run) == 2, "The original terminal claim must be sealed once.");
        Require(!check.CouncilLearningEvidence.Any(x => x.RunId == run && x.Passed != null), "A stop became a training label.");
    }

    internal void CheckAssessment(JsonElement assessment, JsonElement detail)
    {
        var paths = detail.GetProperty("Paths").EnumerateArray().Where(x =>
            x.TryGetProperty("CouncilTerminalId", out var id) && id.ValueKind == JsonValueKind.String).ToArray();
        Require(assessment.GetProperty("FirstMeasurements").GetInt32() == 456 &&
            assessment.GetProperty("CouncilFailures").GetInt32() == 3 &&
            assessment.GetProperty("RecordedActions").GetInt64() == 915 &&
            paths.Length == 3 && paths.All(x => x.GetProperty("Actions").GetInt32() == 1 &&
                x.GetProperty("PlanningAttempts").GetInt32() == (x.GetProperty("Delivery").GetString() == "Failed" ? 4 : 2) &&
                x.GetProperty("Milliseconds").GetInt64() > 0 &&
                (!x.TryGetProperty("OriginalId", out var guest) || guest.ValueKind == JsonValueKind.Null)) &&
            paths.Select(x => x.GetProperty("Delivery").GetString()).ToHashSet().SetEquals(["Exhausted", "Failed", "TimedOut"]),
            "Wrong terminal disposition, time, action or guest count.");
    }

    internal async Task CheckConflictsAsync(Func<Task<JsonElement>> assess)
    {
        using var db = factory.CreateDbContext();
        var terminal = db.NutsNeuralRecords.First(x => x.Kind == "council-terminal");
        var run = Guid.Parse(terminal.Key.Split(':')[1]);
        var proof = db.NutsNeuralRecords.Single(x => x.Key == "guest-proof:" + terminal.Key);
        var input = db.NutsNeuralRecords.Single(x => x.Key == "planning-input:" + run);
        foreach (var row in new[] { proof, input })
        {
            var saved = row.Payload;
            row.Payload = row == proof ? "invalid" : saved + " ";
            db.SaveChanges();
            Require(!(await assess()).GetProperty("StrategyEvaluation").GetProperty("MeetsThresholds").GetBoolean(),
                "Changed proof or planning receipt was accepted.");
            row.Payload = saved;
            db.SaveChanges();
        }
        var source = new CouncilLearningEvidence { Id = "conflicting-source", RunId = run, EvidenceKind = "CommittedSource" };
        db.CouncilLearningEvidence.Add(source);
        db.SaveChanges();
        Require(!(await assess()).GetProperty("StrategyEvaluation").GetProperty("MeetsThresholds").GetBoolean(),
            "A later source displaced a terminal failure.");
        db.CouncilLearningEvidence.Remove(source);
        db.SaveChanges();
        Require((await assess()).GetProperty("StrategyEvaluation").GetProperty("MeetsThresholds").GetBoolean(),
            "Restored fixture did not reproduce its original report.");
    }

    private static void Require(bool good, string description)
    {
        if (!good) throw new InvalidOperationException(description);
    }
}
