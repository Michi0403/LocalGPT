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
// All provider requests end inside the fixture. No author can return executable source.
internal sealed partial class CouncilPlanningOutcome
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
    private async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(CouncilContextDelivery delivery, int status, bool draft,
        IEnumerable<ChatMessage> messages, string? modelName = null, string? followup = null)
    {
        sends++;
        using var http = new HttpClient(new Reply(status));
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://fixture.invalid/api/chat")
        {
            Content = JsonContent.Create(new
            {
                model = modelName ?? author.ModelName,
                messages = messages.Select(x => new { role = x.Role.Value, content = x.Text }).ToArray()
            })
        };
        var send = typeof(CouncilContextDelivery).GetMethod("SendOllamaAsync", Internal)!;
        using var response = await (Task<HttpResponseMessage>)send.Invoke(delivery, [http, request,
            HttpCompletionOption.ResponseHeadersRead, CancellationToken.None])!;
        response.EnsureSuccessStatusCode();
        var answer = draft && sends == 1 ? JsonSerializer.Serialize(new
        {
            draftWorkspaceMode = "ReviewedSourceDraft", title = "Planning fixture",
            draftManifest = new Dictionary<string, string> { ["app.py"] = "Create the requested file." },
            outputs = new[] { new { kind = "SourceFiles", name = "Fixture", relativeDirectory = "." } }
        }) : followup ?? "Invalid manifest";
        yield return new ChatResponseUpdate(ChatRole.Assistant, answer);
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
        policy.MaximumFileAttempts = 2;
        policy.MaximumDraftRecoveryPasses = 0;
        var create = services.GetServices<IDxAiFunctionHandler>().Single(h => h.Descriptor.Name == "codegen.review.create");
        if (create.Descriptor is not { IsCoordinationOnly: true, SupportsAutomaticInvocation: true, RequiresHumanConfirmation: false })
            throw new InvalidOperationException("The draft gateway is not available for automatic coordination.");
        var method = typeof(MultiModelCouncilService).GetMethod("RunCoordinatedFileWorkAsync", Internal)!;
        var roles = method.GetParameters().Single(p => p.Name == "roleAssignments").ParameterType;
        var assignments = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(roles.GetGenericArguments()));
        var config = services.GetRequiredService<ICouncilRunConfigurationService>();
        var route = author.SelectionKey;
        var retry = false;
        var recovery = GuestTransport.For<IGoalRecoveryHelperService>((m, _) => m.Name switch
        {
            "AdmitHostAsync" => Task.FromResult(new GoalHostAdmission { Kind = GoalHostAdmissionKind.Allowed }),
            "HandleHostFailureAsync" => Task.FromResult(new GoalHostFailureDecision { RetryNow = retry }),
            "GetHostStatus" => new GoalHostRunStatus(),
            _ => throw new InvalidOperationException(m.Name)
        });

        foreach (var (status, expected, neutral, attempts) in new (int, string?, bool, int)[]
        {
            (200, "ManifestExhausted", true, 2), (503, "PlannerFailed", true, 2), (504, "PlannerTimedOut", true, 2),
            (200, null, false, 2), (503, "PlannerFailed", true, 4), (504, "PlannerTimedOut", true, 4),
            (200, "AuthorExhausted", true, 3), (503, null, true, 3)
        })
        {
            sends = 0;
            var draft = attempts == 3;
            retry = attempts == 4;
            var unexpectedTools = 0;
            var limited = false;
            string[] permitted = ["fixture.read"];
            var exposedIdentity = false;
            IChatClient Client(object?[] args, CouncilContextDelivery delivery)
            {
                if (!Equals(args[5], limited) || limited &&
                    (args[7] is not IReadOnlyCollection<string> names || !names.SequenceEqual(permitted))) unexpectedTools++;
                return GuestTransport.For<IChatClient>((operation, call) =>
                {
                    if (operation.Name == "Dispose") return null;
                    if (operation.Name != "GetStreamingResponseAsync") throw new InvalidOperationException(operation.Name);
                    var messages = ((IEnumerable<ChatMessage>)call[0]!).ToArray();
                    exposedIdentity |= neutral && messages.Any(x =>
                        x.Role == ChatRole.System && x.Text.Contains(route, StringComparison.Ordinal));
                    return StreamAsync(delivery, draft && sends == 0 ? 200 : status, draft, messages);
                });
            }
            var providers = GuestTransport.For<IProviderModelRuntimeService>((m, args) => m.Name switch
            {
                "ResolveAsync" when (string?)args[0] == route => Task.FromResult(author.ToReference()),
                "CreateChatClient" when args[9] is CouncilContextDelivery delivery => Client(args, delivery),
                _ => throw new InvalidOperationException("Unexpected provider operation or scope " + m.Name)
            });
            var council = ActivatorUtilities.CreateInstance<MultiModelCouncilService>(services, providers, recovery);
            var request = new MultiModelCouncilRequest
            {
                CouncilTeamKey = team.Key, Prompt = "Planning fixture", IncludeMemory = draft, SaveToMemory = draft,
                ModelSelections = [author.ToReference()], MaxOutputTokens = 1024
            };
            var result = new MultiModelCouncilResult
            {
                RunId = request.RunId, CouncilTeamKey = team.Key, Prompt = request.Prompt, CoordinatedSourceWork = true,
                ModelSelections = request.ModelSelections
            };
            if (neutral)
                ((HashSet<string>)typeof(MultiModelCouncilResult).GetProperty("RouteNeutralRoles", Internal)!.GetValue(result)!).Add(planner.Role);
            generator.Role = planner.Role;
            config.Ensure(request, [route]);
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                Task<string?> Execute() => (Task<string?>)method.Invoke(council, [result, request, team, steps, policy, author.Endpoint,
                    new[] { route }, new Dictionary<string, CouncilHardwareRoadPlan>(), 1, "0", null, 8192, 20, 1, assignments,
                    false, new { Kind = "CoordinatorTechnicalEvidence" }, deadline.Token])!;
                var answer = await Execute();
                var marker = typeof(MultiModelCouncilResult).GetProperty("PlanningStop", Internal)!;
                var stop = marker.GetValue(result);
                var actual = stop?.GetType().GetProperty("Failure")!.GetValue(stop)?.ToString();
                var measured = stop?.GetType().GetProperty("Attempts")!.GetValue(stop);
                if (draft)
                {
                    var workflow = services.GetRequiredService<ICodeGenerationWorkflowService>();
                    var saved = await workflow.GetCouncilDraftProgressAsync(request.RunId, deadline.Token, true);
                    if (sends != attempts || unexpectedTools != 0 || exposedIdentity || actual != expected ||
                        (expected == null ? stop != null : !Equals(measured, 1)) ||
                        saved is not { IsDraft: true, MissingPaths: ["app.py"], CompletedFiles.Count: 0,
                            Paths: [{ Assignments: [{ Attempt: 1 }, { Attempt: 2 }] }] } ||
                        saved.Paths[0].Assignments.Any(x => !string.IsNullOrEmpty(x.Sha256) || string.IsNullOrEmpty(x.Diagnostic)))
                        throw new InvalidDataException($"Draft sends {sends}, outcome {actual}, saved {saved != null}, tools {unexpectedTools}.");
                    await Execute();
                    var reopened = await workflow.GetCouncilDraftProgressAsync(request.RunId, deadline.Token, true);
                    if (sends != attempts || marker.GetValue(result) != null || reopened?.ReviewId != saved.ReviewId ||
                        !saved.Paths[0].Assignments.Select(x => x.Id).SequenceEqual(reopened.Paths[0].Assignments.Select(x => x.Id)))
                        throw new InvalidDataException("A resumed draft repeated its assignments or issued a terminal marker.");
                    Console.WriteLine(expected == null
                        ? "Passed author transport failure with no draft score or replay."
                        : "Passed coordinated begin, two persisted parser rejections, exhausted draft and resume without replay.");
                    continue;
                }
                if (sends != attempts || unexpectedTools != 0 || exposedIdentity || actual != expected || stop != null && !Equals(measured, attempts) ||
                    answer != runtime.GetString("CouncilFileWorkNoPlanNotice") || !result.SourceManifestRetrySafe ||
                    result.Steps.Count(x => x.ProjectContext?.OllamaResponses is [var response] && response.Status == status) != 2 ||
                    JsonSerializer.SerializeToElement(result).TryGetProperty("PlanningStop", out _) ||
                    await services.GetRequiredService<ICodeGenerationWorkflowService>().GetCouncilDraftProgressAsync(request.RunId, deadline.Token) != null)
                    throw new InvalidDataException($"Planning result {status}, neutral {neutral}, sends {sends}, measured {measured}, tools {unexpectedTools}, outcome {actual}.");
                if (retry && status == 503)
                {
                    // A separate tool-enabled phase must keep its exact list on the second request.
                    limited = true;
                    var phase = typeof(MultiModelCouncilService).GetMethod("RunPhaseAsync", Internal)!;
                    object?[] required = [result, author.Endpoint, new[] { route }, 3, "Limited", planner.Role,
                        (Func<string, string>)(_ => "fixture"), "", 1024, 1, "0", null, 8192, 20, null, null, null,
                        new Dictionary<string, CouncilHardwareRoadPlan>(), false, deadline.Token];
                    var optional = phase.GetParameters().Skip(required.Length).Select(p => p.Name switch
                    {
                        "automaticFunctionAllowList" => (object)permitted,
                        "strictAutomaticFunctions" => true,
                        _ => Type.Missing
                    });
                    await (Task)phase.Invoke(council, [.. required, .. optional])!;
                    if (sends != attempts + 2 || unexpectedTools != 0 || exposedIdentity)
                        throw new InvalidDataException("A limited phase changed its permissions or route visibility on retry.");
                }
            }
            finally { config.Complete(request.RunId); }
        }
        Console.WriteLine("Passed source planning, invalid manifests, 503, 504, ordinary routing, retry counts and tool restrictions.");
    }
}
