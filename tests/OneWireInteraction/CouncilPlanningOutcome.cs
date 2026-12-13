using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

// Drive the actual source planner, including phase dispatch and participant failure handling.
// All provider requests end inside the fixture. The planner can never return a valid draft.
internal sealed class CouncilPlanningOutcome
{
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly MultiModelCouncilModelCandidate author = new("Synthetic", "Planning fixture", "http://fixture.invalid",
        true, true, false, null) { RevisionDigest = "fixture-v1", Capabilities = ["tools"] };

    private sealed class Reply(int status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(new HttpResponseMessage((HttpStatusCode)status));
    }

    private int sends;
    private async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(CouncilContextDelivery delivery, int status)
    {
        sends++;
        using var http = new HttpClient(new Reply(status));
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://fixture.invalid/api/chat")
        {
            Content = JsonContent.Create(new { model = author.ModelName, messages = new[] { new { role = "user", content = "fixture" } } })
        };
        var send = typeof(CouncilContextDelivery).GetMethod("SendOllamaAsync", Internal)!;
        using var response = await (Task<HttpResponseMessage>)send.Invoke(delivery, [http, request,
            HttpCompletionOption.ResponseHeadersRead, CancellationToken.None])!;
        response.EnsureSuccessStatusCode();
        yield return new ChatResponseUpdate(ChatRole.Assistant, "Invalid manifest");
    }

    public async Task VerifyAsync(IServiceProvider root)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var runtime = services.GetRequiredService<ILocalGptRuntimePolicyDataService>();
        var policy = runtime.GetJson<CouncilFileWorkRuntimeParameters>("CouncilFileWorkRuntimeParametersJson");
        var team = await services.GetRequiredService<ICouncilTeamConfigurationService>().FindTeamAsync(policy.TeamKey)
            ?? throw new InvalidDataException("Missing compiler team.");
        var steps = team.WorkflowSteps.Where(x => x.IsEnabled).ToList();
        var planner = steps.Single(x => x.Key == policy.PlanStepKey);
        var generator = steps.Single(x => x.Key == policy.GenerationStepKey);
        policy.EnableManifestRecovery = false;
        policy.MaximumPlanAttempts = 2;
        var method = typeof(MultiModelCouncilService).GetMethod("RunCoordinatedFileWorkAsync", Internal)!;
        var roles = method.GetParameters().Single(p => p.Name == "roleAssignments").ParameterType;
        var assignments = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(roles.GetGenericArguments()));
        var config = services.GetRequiredService<ICouncilRunConfigurationService>();
        var route = author.SelectionKey;
        var recovery = GuestTransport.For<IGoalRecoveryHelperService>((m, _) => m.Name switch
        {
            "AdmitHostAsync" => Task.FromResult(new GoalHostAdmission { Kind = GoalHostAdmissionKind.Allowed }),
            "HandleHostFailureAsync" => Task.FromResult(new GoalHostFailureDecision { RetryNow = false }),
            "GetHostStatus" => new GoalHostRunStatus(),
            _ => throw new InvalidOperationException(m.Name)
        });

        foreach (var (status, expected, neutral) in new (int, string?, bool)[]
        {
            (200, "ManifestExhausted", true), (503, "PlannerFailed", true), (504, "PlannerTimedOut", true),
            (200, null, false)
        })
        {
            sends = 0;
            var providers = GuestTransport.For<IProviderModelRuntimeService>((m, args) => m.Name switch
            {
                "ResolveAsync" when (string?)args[0] == route => Task.FromResult(author.ToReference()),
                "CreateChatClient" when args[5] is false && args[9] is CouncilContextDelivery delivery =>
                    GuestTransport.For<IChatClient>((operation, _) => operation.Name switch
                    {
                        "GetStreamingResponseAsync" => StreamAsync(delivery, status),
                        "Dispose" => null,
                        _ => throw new InvalidOperationException(operation.Name)
                    }),
                _ => throw new InvalidOperationException("Unexpected provider operation or scope " + m.Name)
            });
            var council = ActivatorUtilities.CreateInstance<MultiModelCouncilService>(services, providers, recovery);
            var request = new MultiModelCouncilRequest
            {
                CouncilTeamKey = team.Key, Prompt = "Planning fixture", IncludeMemory = false, SaveToMemory = false,
                ModelSelections = [author.ToReference()], MaxOutputTokens = 1024
            };
            var result = new MultiModelCouncilResult
            {
                RunId = request.RunId, CouncilTeamKey = team.Key, Prompt = request.Prompt, CoordinatedSourceWork = true
            };
            if (neutral)
                ((HashSet<string>)typeof(MultiModelCouncilResult).GetProperty("RouteNeutralRoles", Internal)!.GetValue(result)!).Add(planner.Role);
            generator.Role = planner.Role;
            config.Ensure(request, [route]);
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var answer = await (Task<string?>)method.Invoke(council, [result, request, team, steps, policy, author.Endpoint,
                    new[] { route }, new Dictionary<string, CouncilHardwareRoadPlan>(), 1, "0", null, 8192, 20, 1, assignments,
                    false, new { Kind = "CoordinatorTechnicalEvidence" }, deadline.Token])!;
                var stop = typeof(MultiModelCouncilResult).GetProperty("PlanningStop", Internal)!.GetValue(result);
                var actual = stop?.GetType().GetProperty("Failure")!.GetValue(stop)?.ToString();
                if (sends != 2 || actual != expected || stop != null && !Equals(stop.GetType().GetProperty("Attempts")!.GetValue(stop), 2) ||
                    answer != runtime.GetString("CouncilFileWorkNoPlanNotice") || !result.SourceManifestRetrySafe ||
                    result.Steps.Count(x => x.ProjectContext?.OllamaResponses is [var response] && response.Status == status) != 2 ||
                    JsonSerializer.SerializeToElement(result).TryGetProperty("PlanningStop", out _) ||
                    await services.GetRequiredService<ICodeGenerationWorkflowService>().GetCouncilDraftProgressAsync(request.RunId, deadline.Token) != null)
                    throw new InvalidDataException($"Planning result {status}, neutral {neutral}, sends {sends}, outcome {actual}, steps {result.Steps.Count}.");
            }
            finally { config.Complete(request.RunId); }
        }
        Console.WriteLine("Passed coordinated source planning, invalid manifests, 503, 504 and ordinary routing.");
    }
}
