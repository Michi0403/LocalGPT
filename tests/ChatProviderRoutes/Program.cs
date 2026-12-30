using System.Reflection;
using LocalGPT.BusinessObjects;
using LocalGPT.Components.Pages;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Council;
using LocalGPT.Services.OneWire;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

// No transports, saved conversations, provider credentials or installed profile are used.
var failures = new List<string>();
var checks = 0;
void Check(bool ok, string description)
{
    checks++;
    if (!ok) failures.Add(description);
}

var policy = Stub.For<ILocalGptRuntimePolicyDataService>((method, args) => method.Name switch
{
    "GetString" when args![0] is "CouncilSessionName" => "AI Council",
    "GetString" when args![0] is "DetectedOllamaSessionPrefix" => "Detected ",
    "GetInt" when args![0] is "DefaultContextTokens" or "DefaultMaxPromptCharacters" => 4096,
    "GetInt" when args![0] is "MaxSingleConversationMessageCharacters" => 4096,
    "GetInt" when args![0] is "MaxExcerptCharactersPerFile" => 128,
    "GetInt" => 10,
    "GetString" => string.Empty,
    _ => throw new KeyNotFoundException(method.Name)
});
var catalog = new LocalGptCatalogService(policy, NullLogger<LocalGptCatalogService>.Instance);
var text = new CouncilTextService(null!, catalog, policy, NullLogger<CouncilTextService>.Instance);
var runtime = new CouncilRuntimeService(text, catalog, policy, null!, null!, NullLogger<CouncilRuntimeService>.Instance);
var log = NullLogger.Instance;
// Model adapters consume text. Keep attachment text on its user turn and keep original bytes intact.
var note = System.Text.Encoding.UTF8.GetBytes("# Council results\nNUTS and ACORN");
var upload = new DataContent(note, "application/octet-stream");
var original = new ChatMessage(ChatRole.User, [new TextContent("Read this"), upload]);
var expanded = text.WithChatTextAttachments(original, [new("facts.md", "text/markdown", note.Length, note)], log);
Check(expanded.Text.Contains("Council results") && expanded.Text.Contains("facts.md") &&
    expanded.Role == ChatRole.User && expanded.Contents.All(item => item is TextContent), "read submitted Markdown");
Check(original.Contents[1] == upload && original.Text == "Read this", "retain the original attachment");
Check(ReferenceEquals(original, text.WithChatTextAttachments(original, [new("other.md", "text/markdown", 1, new byte[] { 1 })], log)),
    "unrelated metadata cannot reinterpret binary bytes");
var prior = new ChatMessage(ChatRole.User, [new DataContent(note, "text/markdown") { Name = "old.md" }]);
Check(text.WithChatTextAttachments(prior, [], log).Text.Contains("old.md"), "history retains the file name");
var binary = new ChatMessage(ChatRole.User, [new DataContent(note, "image/png")]);
Check(ReferenceEquals(binary, text.WithChatTextAttachments(binary, [], log)), "retain multimodal inputs");
var invalid = new ChatMessage(ChatRole.User, [new DataContent(new byte[] { 0xff, 0x00 }, "text/plain")]);
Check(text.WithChatTextAttachments(invalid, [], log).Text.Contains("cannot be displayed"), "reject invalid UTF-8");
var longerText = new ChatMessage(ChatRole.User, [new DataContent(System.Text.Encoding.UTF8.GetBytes(new string('a', 127) + "🙂END"), "text/plain")]);
var bounded = text.WithChatTextAttachments(longerText, [], log);
Check(bounded.Text.Contains("\"truncated\":true") && !bounded.Text.Contains("END"), "bounded UTF-8 excerpt");
var system = new ChatMessage(ChatRole.System, [upload]);
Check(ReferenceEquals(system, text.WithChatTextAttachments(system, [], log)), "never promote attachments into system text");

var history = new List<ChatMessage> { prior, new(ChatRole.Assistant, "Acknowledged"), original };
text.PrepareChatTextAttachments(history, [new("facts.md", "text/markdown", note.Length, note)], 230, log, default);
Check(history[2].Text.EndsWith("Read this") && history[2].Text.Contains("facts.md"), "user instruction follows newest evidence");
Check(!history[0].Text.Contains("old.md") && history[0].Text.Length + history[2].Text.Length <= 230, "newest evidence takes precedence within one request budget");
var target = new MultiModelCouncilModelCandidate("fixture:1", "Ollama", "http://127.0.0.1:1143", true, true, false, null);
var adjacent = target with { Endpoint = "http://127.0.0.1:11434" };
var otherTag = target with { ModelName = "fixture:10" };
var absent = target with { Endpoint = "http://127.0.0.1:9876" };
var dispatches = 0;
ChatClientSession Session(MultiModelCouncilModelCandidate candidate, string prefix = "")
{
    var marker = new ProviderMarker();
    var client = Stub.For<IChatClient>((method, _) =>
    {
        if (method.Name == "GetService") return marker;
        if (method.Name == "Dispose") return null;
        dispatches++;
        throw new InvalidOperationException("No inference expected.");
    });
    return new(log, client, prefix + candidate.SelectionKey, candidate.Provider, candidate.ModelName, candidate.Endpoint);
}

var exact = Session(target);
var longer = Session(adjacent);
var composite = new CompositeChatClient(log, null, null, null, null, null, null,
    Stub.For<ISystemVariableDefinitionService>(), runtime, text, Stub.For<IChatAsciiExperienceState>(),
    Stub.For<IChatSessionContext>(), longer, exact, Session(otherTag));
var messages = new ChatMessage[] { new(ChatRole.User, "fixture") };
object? Selected() => composite.GetService(typeof(ProviderMarker));
Check(Selected() == longer.Client.GetService(typeof(ProviderMarker)), "ordinary default");
composite.LockedSessionName = exact.Name;
Check(Selected() == exact.Client.GetService(typeof(ProviderMarker)), "an exact port beats an earlier prefix match");
composite.LockedSessionName = "fixture";
Check(Selected() is null, "partial locks cannot redirect");
composite.LockedSessionName = exact.Name;
var duplicate = Session(target);
composite.AvailableChatClients.Add(duplicate);
Check(Selected() is null, "duplicate locks fail closed");
composite.AvailableChatClients.Remove(duplicate);
composite.AvailableChatClients.Remove(exact);
composite.SelectedSession = longer;
Check(Selected() is null, "a missing lock cannot use another selected session");
Check((await composite.GetResponseAsync(messages)).Text.Contains("No request was sent"), "non-streaming lock failure");
var blockedText = string.Empty;
await foreach (var update in composite.GetStreamingResponseAsync(messages)) blockedText += update.Text;
Check(blockedText.Contains("No request was sent") && dispatches == 0, "streaming lock failure");
composite.LockedSessionName = null;
composite.SelectedSession = exact;
Check(Selected() is null, "a detached transcript cannot dispatch");
composite.AvailableChatClients.Add(exact);

var scopes = 0;
var scopeFactory = Stub.For<IServiceScopeFactory>((_, _) =>
{
    scopes++;
    throw new InvalidOperationException("Preflight should stop before a planning scope.");
});
MultiModelCouncilRequest Unavailable() => new()
{
    Prompt = "fixture", UnavailableModelSelections = [absent.SelectionKey], PreserveSelectedTeam = false
};
var councilChat = new CouncilChatClient(scopeFactory, Unavailable, log, runtime, text, catalog, null!, null!);
Check((await councilChat.GetResponseAsync(messages)).Text.Contains("did not start") && scopes == 0, "ordinary preflight");
try
{
    var notice = string.Empty;
    await foreach (var update in councilChat.GetStreamingResponseAsync(messages)) notice += update.Text;
    Check(notice.Contains("did not start") && scopes == 0, "no discovery preview when selected hosts are unavailable");
}
catch (InvalidOperationException) when (scopes > 0) { Check(false, "discovery ran before preflight"); }

var discoveryCalls = 0;
var inspected = new List<string>();
IReadOnlyList<MultiModelCouncilModelCandidate> inventory = [adjacent, target];
var provider = Stub.For<IProviderModelRuntimeService>((method, args) =>
{
    if (method.Name == "GetCandidatesAsync") return Task.FromResult(inventory);
    if (method.Name == "InspectSelectedModelCapabilitiesAsync")
    {
        inspected.AddRange(((IEnumerable<ProviderModelReference>)args![0]!).Select(model => model.SelectionKey));
        // Stop at the provider boundary. The planner must handle an unavailable capability probe.
        throw new InvalidOperationException("End of the synthetic provider.");
    }
    dispatches++;
    throw new InvalidOperationException(method.Name);
});
var council = Stub.For<IMultiModelCouncilService>((method, _) =>
{
    if (method.Name != "GetCandidatesAsync") throw new InvalidOperationException(method.Name);
    discoveryCalls++;
    return Task.FromResult(inventory);
});
var team = new OrganicCouncilTeamDefinition { Key = "fixture", DisplayName = "Fixture" };
var teams = Stub.For<ICouncilTeamConfigurationService>((_, _) =>
    Task.FromResult<IReadOnlyList<OrganicCouncilTeamDefinition>>([team]));
var directory = Stub.For<IRuntimeCapabilityDirectoryService>((_, _) => Task.FromResult(new RuntimeCapabilityDirectorySnapshot()));
var config = Stub.For<IOptionsMonitor<ConfigurationRoot>>((_, _) => new ConfigurationRoot());
var steward = Stub.For<IConfigurationStewardService>((_, _) => throw new UnexpectedExecutionException());
var planner = new GoalExecutionService(directory, teams, council, null!, provider, config, policy,
    steward, null!, null!, new OneWirePeerRegistry(NullLogger<OneWirePeerRegistry>.Instance),
    null!, null!, null!, new CouncilTeamStaffingEstimator(NullLogger<CouncilTeamStaffingEstimator>.Instance),
    null!, null!, null!, null!, null!, null!, scopeFactory, NullLogger<GoalExecutionService>.Instance);

GoalExecutionRequest Goal(MultiModelCouncilRequest request)
{
    request.CouncilTeamKey = team.Key;
    return new() { GoalText = "fixture", CouncilRequest = request, PreserveSelectedTeam = true };
}
var blocked = Goal(Unavailable());
var preview = await planner.PlanAsync(blocked);
Check(preview.State == GoalExecutionState.Blocked && preview.MissingRequirements.SequenceEqual(["AssignedModelUnavailable"])
    && preview.GoalId == blocked.CouncilRequest.RunId && discoveryCalls == 0 && inspected.Count == 0, "blocked plan");
blocked.CouncilRequest.PrecomputedGoalPlan = new() { GoalId = blocked.CouncilRequest.RunId, GoalText = blocked.GoalText };
try
{
    var result = await planner.ExecuteAsync(blocked);
    Check(result.MissingRequirements.SequenceEqual(["AssignedModelUnavailable"]) && result.CouncilResult is null,
        "an earlier preview cannot bypass unavailable assignments");
}
catch (UnexpectedExecutionException) { Check(false, "execution began before the assignment guard"); }
var changed = Goal(new() { ModelSelections = [adjacent.ToReference()] });
changed.CouncilRequest.PrecomputedGoalPlan = new()
{
    GoalId = changed.CouncilRequest.RunId, GoalText = changed.GoalText, SelectedModels = [target.SelectionKey]
};
try
{
    var changedResult = await planner.ExecuteAsync(changed);
    Check(changedResult.MissingRequirements.SequenceEqual(["AssignedModelUnavailable"]), "a preview belongs to its selected host");
}
catch (UnexpectedExecutionException) { Check(false, "execution began on a different host"); }
foreach (var entry in new Func<GoalExecutionRequest, CancellationToken, Task<GoalExecutionResult>>[] { planner.PlanAsync, planner.ExecuteAsync })
{
    try { await entry(blocked, new CancellationToken(true)); Check(false, "cancellation ignored"); }
    catch (OperationCanceledException) { Check(true, "cancellation honored"); }
    catch (UnexpectedExecutionException) { Check(false, "execution began despite cancellation"); }
}
inspected.Clear();
var qualified = await planner.PlanAsync(Goal(new() { ModelSelections = [target.ToReference()], ModelNames = [adjacent.SelectionKey] }));
Check(qualified.SelectedModels.SequenceEqual([target.SelectionKey]) && inspected.SequenceEqual([target.SelectionKey]),
    "typed reference takes priority over conflicting legacy names");
inspected.Clear();
await planner.PlanAsync(Goal(new() { ModelNames = [absent.SelectionKey] }));
Check(inspected.Count == 0, "missing qualified host");
await planner.PlanAsync(Goal(new() { ModelNames = [target.ModelName], BaseUri = "http://localhost:1143/" }));
Check(inspected.SequenceEqual([target.SelectionKey]), "legacy bare model resolves on its explicit host");
inspected.Clear();
await planner.PlanAsync(Goal(new() { ModelNames = [target.ModelName] }));
Check(inspected.Count == 0, "ambiguous bare model");
inventory = [adjacent, target with { IsInstalled = false }];
await planner.PlanAsync(Goal(new() { ModelNames = [target.ModelName], BaseUri = target.Endpoint }));
Check(inspected.Count == 0, "legacy explicit host is offline");
inspected.Clear();
await planner.PlanAsync(Goal(new() { ModelNames = [target.ModelName] }));
Check(inspected.Count == 0, "an offline host must not disambiguate a bare model");
inspected.Clear();
team.Roles = [new() { AiSelectionMode = CouncilRoleAiSelectionMode.AssignedModels, AssignedModelKeys = [target.ModelName] }];
var assignment = await planner.PlanAsync(Goal(new()));
Check(assignment.MissingRequirements.Contains("AssignedModelUnavailable") && inspected.Count == 0, "ambiguous saved assignment");
team.Roles[0].AssignedModelKeys = [target.SelectionKey, adjacent.SelectionKey];
var partial = await planner.PlanAsync(Goal(new()));
Check(partial.MissingRequirements.Contains("AssignedModelUnavailable") && inspected.Count == 0, "partial team cannot start semantic planning");
inspected.Clear();
team.Roles.Clear();
var automatic = await planner.PlanAsync(Goal(new()));
Check(automatic.PlannedModelSelections.Single().SelectionKey == adjacent.SelectionKey && inspected.SequenceEqual([adjacent.SelectionKey]),
    "genuinely empty selection still discovers a model");
Check(dispatches == 0, "no chat or provider requests");

const BindingFlags nonPublic = BindingFlags.NonPublic | BindingFlags.Instance;
var page = new Chat();
void Inject(string name, object value) => typeof(Chat).GetProperty(name, nonPublic)!.SetValue(page, value);
void Invoke(string method, string argument) => typeof(Chat).GetMethod(method, nonPublic)!.Invoke(page, [argument]);
Inject("ChatClient", composite);
Inject("CouncilRuntime", runtime);
Inject("CouncilText", text);
Inject("Catalog", catalog);
Inject("Logger", NullLogger<Chat>.Instance);
Inject("PreferredCouncilOptions", config);
Inject("NavigationManager", new FixtureNavigation());
Inject("CouncilHardwareRoads", Stub.For<ICouncilHardwareRoadConfigurationService>((method, args) =>
    method.Name == "Synchronize" ? args![1] : throw new InvalidOperationException(method.Name)));
void Discover(params MultiModelCouncilModelCandidate[] candidates) =>
    typeof(Chat).GetMethod("ApplyDiscoveredOllamaModels", nonPublic)!.Invoke(page, [candidates, false]);

Discover(target, adjacent);
Check(composite.SelectedSession?.Client is CouncilChatClient, "empty startup may still prefer the Council");
Inject("DiagnosticRequestedSessionName", target.ModelName);
Inject("DiagnosticOllamaEndpoint", "http://localhost:1143/");
Discover(adjacent, target);
Check(composite.SelectedSession == exact && composite.LockedSessionName == exact.Name,
    "late discovery must not replace a diagnostic provider with the default Council");
Inject("DiagnosticOllamaEndpoint", string.Empty);
composite.AvailableChatClients.Remove(exact);
Discover(adjacent);
Check(Selected() is null, "a previously bound short name cannot drift to the only remaining host");
composite.AvailableChatClients.Add(exact);
Discover(target, adjacent);
Check(composite.SelectedSession == exact, "discovery recovered the pinned host");
typeof(Chat).GetField("diagnosticSelectionKey", nonPublic)!.SetValue(page, null);
{
    Invoke("BindDiagnosticSession", target.ModelName);
    Check(Selected() is null, "same name on two hosts needs a route");
    Inject("DiagnosticOllamaEndpoint", "http://localhost:1143/");
    Invoke("BindDiagnosticSession", target.ModelName);
    Check(Selected() == exact.Client.GetService(typeof(ProviderMarker)), "normalized endpoint and exact model tag");
    composite.AvailableChatClients.Remove(exact);
    Invoke("BindDiagnosticSession", target.ModelName);
    Check(Selected() is null, "diagnostic host disappearance");
    composite.AvailableChatClients.Add(exact);
    Invoke("BindDiagnosticSession", target.ModelName);
    Check(Selected() == exact.Client.GetService(typeof(ProviderMarker)), "exact host returns");
    composite.LockedSessionName = null;
    typeof(Chat).GetField("hasUserSelectedSession", nonPublic)!.SetValue(page, true);
    composite.AvailableChatClients.Remove(exact);
    Invoke("RestoreProviderSession", exact.Name);
    Check(Selected() is null && composite.SelectedSession == exact, "manual selection keeps history offline");
    var replacement = Session(target);
    composite.AvailableChatClients.Add(replacement);
    Invoke("RestoreProviderSession", exact.Name);
    Check(Selected() == replacement.Client.GetService(typeof(ProviderMarker)), "manual selection rejoins its original route");
}

// Exercise the compiled dispatch contracts with held replies. No host, model, profile or database.
var lane = new BrowserSubcouncilRuns(NullLogger<BrowserSubcouncilRuns>.Instance);
var jobType = typeof(BrowserSubcouncilRuns).Assembly.GetType("LocalGPT.Services.BrowserAssignment", true)!;
object? Dispatch(object instance, string method, params object?[] values) =>
    instance.GetType().GetMethod(method, nonPublic)!.Invoke(instance, values);
IDisposable Job(Func<CancellationToken, Task<string?[]>> invoke, int size = 1) =>
    (IDisposable)Activator.CreateInstance(jobType, log, exact.Name, "check", new string?[size], 5, invoke, new Action<string>(_ => { }))!;
foreach (var stream in new[] { false, true })
{
    var consultations = 0;
    using var blockedJob = Job(_ => { consultations++; return Task.FromResult<string?[]>(["Never dispatch"]); });
    MultiModelCouncilRequest Refused()
    {
        var request = Unavailable();
        typeof(MultiModelCouncilRequest).GetProperty("BrowserAssignment", nonPublic)!.SetValue(request, blockedJob);
        return request;
    }
    var refusedHost = new CouncilChatClient(scopeFactory, Refused, log, runtime, text, catalog, null!, null!);
    if (stream) { await foreach (var _ in refusedHost.GetStreamingResponseAsync(messages)) { } }
    else _ = await refusedHost.GetResponseAsync(messages);
    Check(consultations == 0 && (bool)jobType.GetProperty("Stopped", nonPublic)!.GetValue(blockedJob)!,
        $"a refused host releases its browser reservation without running it, stream={stream}");
}
var firstId = Guid.NewGuid();
var contextGoal = new GoalExecutionCheckpoint { RequiredCapabilities = ["publisher.business-context"] };
var readStep = new GoalExecutionStepReceipt { CouncilRunId = firstId };
bool ContextRead() => (bool)Dispatch(planner, "IsContextRead", contextGoal, readStep)!;
Check(!ContextRead(), "Publisher context alone is not evidence");
var readFact = new GoalExecutionEvidence { Kind = "DispatchedRead", Source = "localgpt.onboarding.status",
    Succeeded = true, CouncilRunId = firstId, ReadOperationId = Guid.NewGuid() };
readStep.Evidence.Add(readFact);
Check(ContextRead(), "Publisher context and scoped read can be reviewed without a file");
readFact.CouncilRunId = Guid.NewGuid();
Check(!ContextRead(), "read evidence cannot cross runs");
readFact.CouncilRunId = firstId;
readFact.Succeeded = false;
Check(!ContextRead(), "a failed read cannot close a question");
readFact.Succeeded = true;
contextGoal.KeyaccountExpectedArtifacts = 1;
Check(!ContextRead(), "expected files still require verification");
contextGoal.KeyaccountExpectedArtifacts = 0;
contextGoal.RequiredCapabilities.Add("publisher.text.propose");
Check(!ContextRead(), "mixed delivery still needs approval evidence");
var secondId = Guid.NewGuid();
var pending = new TaskCompletionSource<string?[]>();
var browserStarts = 0;
using var browserJob = Job(_ => { browserStarts++; return pending.Task; }, 3);
using var chatJob = Job(_ => Task.FromResult<string?[]>(["Review a file"]));
Dispatch(composite, "ArmBrowser", chatJob);
Check(Dispatch(composite, "TakeBrowser", longer.Name) == null, "another route cannot claim advice");
Check(ReferenceEquals(Dispatch(composite, "TakeBrowser", exact.Name), chatJob) &&
    Dispatch(composite, "TakeBrowser", exact.Name) == null, "a reservation is consumed once");
var handoff = "";
var normal = new MultiModelCouncilRequest();
var scheduled = new MultiModelCouncilRequest();
typeof(MultiModelCouncilRequest).GetProperty("IsScheduledActivity", nonPublic)!.SetValue(scheduled, true);
var connected = new MultiModelCouncilRequest { OneWireCorrelationId = "private-correlation" };
foreach (var host in new[] { scheduled, connected })
{
    using var live = (IDisposable)Dispatch(lane, "Open", firstId, "team", host, null, CancellationToken.None, null)!;
    var listed = (Array)Dispatch(lane, "Available")!;
    var label = listed.GetValue(0)!.ToString()!;
    Check(listed.Length == 1 && label.Contains(host == scheduled ? "Calendar" : "1-Wire") &&
        !label.Contains("private-correlation"), "live picker distinguishes workflows without correlation data");
    using var helper = Job(_ => Task.FromResult<string?[]>(["Review the facts"]));
    Check((bool)Dispatch(lane, "Attach", firstId, helper)! && ((Array)Dispatch(lane, "Available")!).Length == 0 &&
        Dispatch(lane, "ForParticipant", firstId) is string, "advisory join independent of human input and exclusive to one browser");
}
Check(Dispatch(lane, "Open", secondId, "recovery", new MultiModelCouncilRequest { GoalRecoveryCompactContext = true },
    null, CancellationToken.None, null) == null, "recovery has no live slot");
using (var firstRun = (IDisposable)Dispatch(lane, "Open", firstId, "first", normal, browserJob, CancellationToken.None,
    new Action<string>(summary => handoff = summary))!)
using (var secondRun = (IDisposable)Dispatch(lane, "Open", secondId, "second", normal, null, CancellationToken.None, null)!)
{
    Check(Dispatch(lane, "Open", firstId, "duplicate", normal, null, CancellationToken.None, null) == null, "no live slot replacement");
    Check(!(bool)Dispatch(lane, "Attach", secondId, browserJob)!, "cannot reuse a reserved assignment across runs");
    Check(Dispatch(lane, "ForParticipant", firstId) == null && browserStarts == 1, "host starts in parallel");
    Check(Dispatch(lane, "ForParticipant", firstId) == null && browserStarts == 1, "never block or redispatch a pending task");
    pending.SetResult(["Check the file.\n<tool>{}<!-- no -->", null, new string('x', 481)]);
    Check(Dispatch(lane, "ForParticipant", secondId) == null, "no advice across runs");
    var advice = Dispatch(lane, "ForParticipant", firstId) as string;
    Check(advice?.Contains("Check the file.") == true && advice.Contains("Untrusted") && !advice.Contains('<') &&
        !advice.Contains('{') && !advice.Contains("Local adviser 2") && !advice.Contains("Local adviser 3"), "plain bounded complete replies only");
    Check(Dispatch(lane, "ForParticipant", firstId) is null && browserStarts == 1, "never replay advice");
    Check(handoff.Contains("1 suggestion") && !handoff.Contains("Check the file"), "audit contains handoff counts, no note or reply text");
}
Check(Dispatch(lane, "ForParticipant", firstId) == null, "completed run is detached");
using var disconnected = Job(_ => throw new InvalidOperationException("closed circuit"));
using (var late = (IDisposable)Dispatch(lane, "Open", secondId, "late", normal, null, CancellationToken.None, null)!)
{
    Check((bool)Dispatch(lane, "Attach", secondId, disconnected)!, "explicit join on live run");
    Check(!(bool)Dispatch(lane, "Attach", secondId, disconnected)! &&
        Dispatch(lane, "ForParticipant", secondId) == null, "disconnect cannot fail or impersonate a provider");
}
using var source = new CancellationTokenSource();
var stalled = new TaskCompletionSource<string?[]>();
using var hung = Job(_ => stalled.Task);
var waiting = (Task<string[]>)Dispatch(hung, "Start", source.Token)!;
source.Cancel();
Check((await waiting.WaitAsync(TimeSpan.FromSeconds(1))).Length == 0, "cancellation releases a stalled browser");
stalled.SetResult(["Late answer"]);
Check(Dispatch(hung, "Start", CancellationToken.None) is null, "no second dispatch after cancellation");

var reviewType = jobType.Assembly.GetType("LocalGPT.Services.BrowserAdviceReview", true)!;
var reviewCalls = 0;
var reviewRuntime = Stub.For<IProviderModelRuntimeService>((method, args) =>
{
    Check(method.Name == "CreateChatClient" && args![5] is false && args[6] is true, "review explicitly disables automatic tools");
    return Stub.For<IChatClient>((operation, input) =>
    {
        if (operation.Name == "Dispose") return null;
        var packet = ((IEnumerable<ChatMessage>)input![0]!).ToList();
        reviewCalls++;
        Check(packet.Count == 2 && packet[0].Role == ChatRole.System && packet[1].Role == ChatRole.User &&
            packet[1].Text.Contains("Inspect locally") && input[1] is ChatOptions { Tools: null }, "only advisory data reaches the reviewer");
        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Check the source first.")));
    });
});
var reviewPolicy = Stub.For<ILocalGptRuntimePolicyDataService>((_, _) => new ProviderModelRuntimeParameters());
Task<string?> ReviewAsync(string provider, string endpoint)
{
    var model = new ProviderModelReference { ProviderKind = provider, Endpoint = endpoint, ModelName = "review" };
    var reviewer = Activator.CreateInstance(reviewType, log, reviewRuntime, reviewPolicy, model)!;
    return (Task<string?>)Dispatch(reviewer, "CheckAsync", new[] { "Inspect locally" }, 5, CancellationToken.None)!;
}
Check(await ReviewAsync("ollama", "http://example.invalid:11434") == null &&
    await ReviewAsync("openai", "http://127.0.0.1:11434") == null && reviewCalls == 0, "no remote or substitute reviewer");
Check(await ReviewAsync("ollama", "http://127.0.0.1:11434") == "Check the source first." &&
    reviewCalls == 1, "one tool-free local review");

// Read-only calendar projections. No scheduler is started and no persisted occurrence is opened.
var runningItem = new ScheduledCouncilActivity { Id = Guid.NewGuid(), DueUtc = DateTime.UtcNow.AddMinutes(-14),
    Phase = ActivityPhase.Running, StartedUtc = DateTime.UtcNow.AddMinutes(-12) };
var queuedItem = new ScheduledCouncilActivity { Id = Guid.NewGuid(), DueUtc = DateTime.UtcNow.AddDays(1), Phase = ActivityPhase.Planned };
ActivityEntry[] scheduleItems = [new(runningItem, new(), null), new(queuedItem, new(), null)];
var inbox = new LocalGPT.Components.Shared.ActivityAgenda();
var agendaType = inbox.GetType();
agendaType.GetProperty("Items")!.SetValue(inbox, scheduleItems);
agendaType.GetProperty("Inbox")!.SetValue(inbox, true);
var sorted = agendaType.GetProperty("Sorted", nonPublic)!;
Check(((IEnumerable<ActivityEntry>)sorted.GetValue(inbox)!).First().Item == runningItem, "running entry leads inbox");
agendaType.GetProperty("Current")!.SetValue(inbox, queuedItem.Id);
Check(((IEnumerable<ActivityEntry>)sorted.GetValue(inbox)!).First().Item == queuedItem, "timeline selection leads inbox");
Check(scheduleItems[0].Item.ReadUtc is null && scheduleItems[1].Item.ReadUtc is null, "selection leaves read state alone");

// Feed native event streams directly to the decoder. No HTTP, local credentials, app bootstrap or database.
var privateProtector = Stub.For<Microsoft.AspNetCore.DataProtection.IDataProtector>();
var noKeys = Stub.For<Microsoft.AspNetCore.DataProtection.IDataProtectionProvider>((method, _) =>
    method.Name == "CreateProtector" ? privateProtector : throw new UnexpectedExecutionException());
var optional = new OptionalChatProviders(Stub.For<IHttpClientFactory>(), noKeys,
    Stub.For<IPlatformRuntimeService>(), NullLogger<OptionalChatProviders>.Instance);
var decoder = typeof(OptionalChatProviders).GetMethod("ReadEventsAsync", nonPublic)!;
var turnType = typeof(OptionalChatProviders).GetNestedType("Turn", BindingFlags.NonPublic)!;
async Task CheckStream(bool? claude, string[] events, string expectedText, string? callId, bool reject, string purpose)
{
    var turn = Activator.CreateInstance(turnType, true)!;
    await using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(string.Concat(events.Select(item => $"data: {item}\n\n"))));
    var fragments = (IAsyncEnumerable<string>)(claude is null
        ? typeof(OptionalChatProviders).GetMethod("ReadCompletionsAsync", nonPublic)!.Invoke(optional, [stream, turn, CancellationToken.None])
        : decoder.Invoke(optional, [stream, claude, turn, CancellationToken.None]))!;
    var result = "";
    var rejected = false;
    try
    {
        await foreach (var fragment in fragments) result += fragment;
    }
    catch (Exception exception) when (exception is InvalidDataException or EndOfStreamException or InvalidOperationException or System.Text.Json.JsonException)
    {
        rejected = true;
    }
    var calls = (System.Collections.IList)turnType.GetProperty("Calls", nonPublic)!.GetValue(turn)!;
    var received = calls.Count == 1 ? calls[0]!.GetType().GetProperty("Id")!.GetValue(calls[0]) as string : null;
    Check(rejected == reject && result == expectedText && received == callId && calls.Count == (callId is null ? 0 : 1), purpose);
}
var catalogReader = typeof(OptionalChatProviders).GetMethod("ReadCatalog", nonPublic)!;
OptionalChatProviders.Choice[] Choices(string kind, string json)
{
    using var data = System.Text.Json.JsonDocument.Parse(json);
    return (OptionalChatProviders.Choice[])catalogReader.Invoke(optional, [kind, data.RootElement])!;
}
var planModels = Choices("chatgpt-plan", """{"models":[{"slug":"gpt-6.3-astra","visibility":"list"},{"slug":"private","visibility":"hidden"}]}""");
Check(planModels is [{ Label: "gpt-6.3-astra" }] && planModels[0].Efforts.Contains(new(null, "high")), "Astra fallback and hidden model exclusion");
var limited = Choices("chatgpt-plan", """{"models":[{"slug":"gpt-6.3-astra","visibility":"list","supported_reasoning_levels":[{"effort":"low"}]}]}""");
Check(limited[0].Efforts is [{ Level: "low" }], "account limits override defaults");
Check(Choices("deepseek", """{"data":[{"id":"deepseek-flash","effort":{"supported_levels":["low","max","max"]}}]}""")[0].Efforts
    is [{ Level: "low" }, { Level: "max" }], "DeepSeek supported levels only");
Check(Choices("qwen", """{"data":[{"id":"qwen3.5-plus"},{"id":"unknown"}]}""") is
    [{ Efforts: [{ Enabled: false }, { Enabled: true }] }, { Efforts.Length: 0 }], "Qwen typed switch and unknown model");
Check(Choices("anthropic", """{"data":[{"id":"claude","capabilities":{"effort":{"low":{"supported":false},"high":{"supported":true}}}}]}""")[0].Efforts
    is [{ Level: "high" }], "Claude capability metadata");
Check(Choices("openrouter", """{"data":[{"id":"org/model:variant"},{"id":"org/model:variant"}]}""").Length == 1, "qualified catalog deduplication");
var routerModels = Choices("openrouter", """
    {"data":[{"id":"a","reasoning":{"mandatory":true,"supported_efforts":["none","high","low","high","unknown"]}},
             {"id":"b","reasoning":{"supported_efforts":null}},{"id":"c","reasoning":{}},
             {"id":"d","reasoning":{"mandatory":true,"supported_efforts":null}}]}
    """);
Check(routerModels[0].Efforts is [{ Level: "low" }, { Level: "high" }] &&
    routerModels[1].Efforts.Length == 7 && routerModels[2].Efforts.Length == 0 &&
    routerModels[3].Efforts.Length == 6 && routerModels[3].Efforts.All(c => c.Level != "none"),
    "OpenRouter mandatory levels, full support and missing support are distinct");
Check(Choices("groq", """{"data":[{"id":"openai/gpt-oss-20b"},{"id":"qwen/qwen3.8-27b"},{"id":"org/gpt-oss-20b"}]}""") is
    [{ Efforts.Length: 3 }, { Efforts.Length: 4 }, { Efforts.Length: 0 }], "Groq exact IDs and levels");
Check(Choices("mistral", """{"data":[{"id":"mistral-large-4"},{"id":"mistral-small-2603"},{"id":"zai-glm-5-3-flash"}]}""") is
    [{ Efforts: [{ Level: "low" }, { Level: "medium" }, { Level: "high" }] }, { Efforts.Length: 2 },
     { Efforts: [{ Level: "low" }, { Level: "high" }, { Level: "max" }] }], "Mistral model-specific effort");
var writeEffort = typeof(OptionalChatProviders).GetMethod("ApplyReasoning", nonPublic)!;
string WireEffort(string kind, string model, OllamaThinkingChoice[] choices, OllamaThinkingChoice? value)
{
    var route = new ProviderModelReference { ProviderKind = kind, ModelName = model, ThinkingChoices = choices };
    var payload = new Dictionary<string, object>();
    writeEffort.Invoke(optional, [route, value, payload]);
    return System.Text.Json.JsonSerializer.Serialize(payload);
}
var high = new OllamaThinkingChoice(null, "high");
var maximum = new OllamaThinkingChoice(null, "max");
Check(WireEffort("chatgpt-plan", "gpt-6.3-astra", planModels[0].Efforts, null) ==
    """{"reasoning":{"effort":"high"}}""", "existing Astra route starts on high");
Check(WireEffort("chatgpt-plan", "gpt-6.3-astra", planModels[0].Efforts, maximum) ==
    """{"reasoning":{"effort":"max"}}""", "explicit Astra max overrides high");
Check(WireEffort("deepseek", "deepseek-flash", [maximum], maximum) ==
    """{"thinking":{"type":"enabled"},"reasoning_effort":"max"}""", "native DeepSeek effort");
Check(WireEffort("qwen", "qwen3.5-plus", [new(false, null)], new(false, null)) ==
    """{"enable_thinking":false}""", "native Qwen switch preserves false");
Check(WireEffort("anthropic", "claude", [high], high) == """{"output_config":{"effort":"high"}}""", "native Claude effort");
Check(WireEffort("openrouter", "a", routerModels[0].Efforts, high) ==
    """{"reasoning":{"effort":"high"}}""", "OpenRouter nested effort");
Check(WireEffort("groq", "openai/gpt-oss-20b", [high], high) == """{"reasoning_effort":"high"}""", "Groq GPT-OSS omits format");
Check(WireEffort("groq", "qwen/qwen3.8-27b", [high], high) ==
    """{"reasoning_format":"hidden","reasoning_effort":"high"}""", "Groq Qwen keeps reasoning private");
Check(WireEffort("mistral", "zai-glm-5-3", [maximum], maximum) == """{"reasoning_effort":"max"}""", "Mistral GLM effort");
Check(WireEffort("groq", "unclassified", [], null) == "{}", "omit unknown reasoning");
try { WireEffort("deepseek", "sample", [high], maximum); Check(false, "unavailable effort accepted"); }
catch (TargetInvocationException ex) when (ex.InnerException is ArgumentException) { Check(true, "reject unsupported effort"); }
var planRoute = new ProviderModelReference { ProviderKind = "chatgpt-plan", ProviderName = "ChatGPT Plan",
    ModelName = "gpt-6.3-astra", Endpoint = "https://api.openai.com/v1", ThinkingChoices = planModels[0].Efforts };
var planPreset = new HardwarePerformancePreset { IsUserApproved = true,
    ThinkingSettingsJson = System.Text.Json.JsonSerializer.Serialize(new[] { new HardwareThinkingSetting(planRoute.SelectionKey, "", maximum) }) };
var effortLookup = typeof(HardwarePerformancePreset).GetMethod("EffortFor", nonPublic)!;
Check((OllamaThinkingChoice?)effortLookup.Invoke(planPreset, [planRoute]) == maximum, "qualified cloud preset");
planRoute.ThinkingChoices = [high];
Check(effortLookup.Invoke(planPreset, [planRoute]) == null, "removed effort cannot be restored by preset");
planRoute.ThinkingChoices = [maximum];
planRoute.ProviderName = "OpenAI";
Check(effortLookup.Invoke(planPreset, [planRoute]) == null, "same model on a different billing route stays isolated");
const string compatText = """{"choices":[{"index":0,"delta":{"content":"Hello","reasoning_content":"internal"}}]}""";
const string compatCall = """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"id":"call1","function":{"name":"read_time","arguments":"{"}}]}}]}""";
const string compatEnd = """{"choices":[{"index":0,"delta":{"tool_calls":[{"index":0,"function":{"arguments":"}"}}]},"finish_reason":"tool_calls"}]}""";
await CheckStream(null, [compatText, compatCall, compatEnd, "[DONE]"], "Hello", "call1", false, "compatible fragmented tool completion");
await CheckStream(null, [compatCall, compatEnd], "", null, true, "lost completion cannot dispatch a tool");
await CheckStream(null, [compatCall, "[DONE]"], "", null, true, "unfinished arguments cannot dispatch");
await CheckStream(null, [compatText, """{"choices":[{"index":0,"delta":{},"finish_reason":"stop"}]}""", "[DONE]"],
    "Hello", null, false, "compatible text omits private continuation");
await CheckStream(null, [
    """{"choices":[{"index":0,"delta":{"content":[{"type":"thinking","text":"private"},{"type":"text","text":"First"}]}}]}""",
    """{"choices":[{"index":0,"delta":{"content":[{"type":"text","text":" second"}]},"finish_reason":"stop"}]}""", "[DONE]"],
    "First second", null, false, "Mistral mixed content emits only text blocks in order");
await CheckStream(null, [compatCall,
    """{"choices":[{"index":0,"delta":{"content":[{"type":"text","text":5}]}}]}""", compatEnd, "[DONE]"],
    "", null, true, "malformed mixed content cannot dispatch a tool");
const string deltaText = """{"type":"response.output_text.delta","delta":"Hi"}""";
const string ask = """{"type":"function_call","name":"read_time","call_id":"c01","arguments":"{}"}""";
string Responses(string output) => """{"type":"response.completed","response":{"status":"completed","output":[""" + output + "]}}";
await CheckStream(false, [deltaText, Responses(ask)], "Hi", "c01", false, "Responses text and native correlation");
await CheckStream(false, [deltaText], "Hi", null, true, "truncated Responses stream");
await CheckStream(false, [Responses(ask + "," + ask)], "", null, true, "duplicate call ID cannot reach registry");
await CheckStream(false, [Responses(ask.Replace("{}", "[]"))], "", null, true, "non-object arguments cannot reach registry");
await CheckStream(false, ["""{"type":"response.incomplete"}"""], "", null, true, "incomplete Responses turn");
string[] message =
[
    """{"type":"content_block_start","index":0,"content_block":{"type":"text","text":""}}""",
    """{"type":"content_block_delta","index":0,"delta":{"type":"text_delta","text":"Hello"}}""",
    """{"type":"content_block_stop","index":0}""",
    """{"type":"content_block_start","index":1,"content_block":{"type":"tool_use","id":"c02","name":"read_time","input":{}}}""",
    """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"{\"zone\":"}}""",
    """{"type":"content_block_delta","index":1,"delta":{"type":"input_json_delta","partial_json":"\"UTC\"}"}}""",
    """{"type":"content_block_stop","index":1}""",
    """{"type":"message_delta","delta":{"stop_reason":"tool_use"}}""",
    """{"type":"message_stop"}"""
];
await CheckStream(true, message, "Hello", "c02", false, "Messages fragmented arguments");
await CheckStream(true, message[..^1], "Hello", null, true, "truncated Messages stream");
await CheckStream(true, [..message[..^2], """{"type":"message_delta","delta":{"stop_reason":"max_tokens"}}""",message[^1]],
    "Hello", null, true, "Messages token limit cannot dispatch partial tools");
foreach (var (providerName, providerKind, endpoint) in new[] {
    ("ChatGPT Plan", "chatgpt-plan", "https://api.openai.com/v1"),
    ("Claude", "anthropic", "https://api.anthropic.com/v1"),
    ("DeepSeek", "deepseek", "https://api.deepseek.com"),
    ("Qwen", "qwen", "https://dashscope-intl.aliyuncs.com/compatible-mode/v1"),
    ("Mistral", "mistral", "https://api.mistral.ai/v1"),
    ("Groq", "groq", "https://api.groq.com/openai/v1"),
    ("OpenRouter", "openrouter", "https://openrouter.ai/api/v1") })
{
    var cloud = target with { Provider = providerName, ProviderKind = providerKind, Endpoint = endpoint };
    var identityType = jobType.Assembly.GetType("LocalGPT.BusinessObjects.ProviderModelIdentity", true)!;
    object?[] parsed = [cloud.SelectionKey, null];
    Check((bool)identityType.GetMethod("TryParseSelectionKey")!.Invoke(Activator.CreateInstance(identityType), parsed)! &&
        parsed[1] is ProviderModelReference saved &&
        saved.ProviderKind == providerKind && saved.Endpoint == endpoint, "qualified " + providerName + " route");
    var cloudOnly = new CompositeChatClient(log, null, null, null, null, null, null,
        Stub.For<ISystemVariableDefinitionService>(), runtime, text, Stub.For<IChatAsciiExperienceState>(),
        Stub.For<IChatSessionContext>(), Session(cloud));
    Check(cloudOnly.SelectedSession is null && cloudOnly.GetService(typeof(ProviderMarker)) is null,
        providerName + " requires explicit selection");
}

Console.WriteLine($"{checks - failures.Count}/{checks} chat and goal routing checks passed.");
foreach (var failure in failures) Console.Error.WriteLine(failure);
return failures.Count == 0 ? 0 : 1;

sealed class FixtureNavigation : NavigationManager
{
    public FixtureNavigation() => Initialize("https://fixture.invalid/", "https://fixture.invalid/chat");
}

sealed class ProviderMarker;
sealed class UnexpectedExecutionException : Exception;

public class Stub : DispatchProxy
{
    private Func<MethodInfo, object?[]?, object?> handler = null!;

    public static T For<T>(Func<MethodInfo, object?[]?, object?>? callback = null) where T : class
    {
        var proxy = Create<T, Stub>();
        ((Stub)(object)proxy).handler = callback ?? ((method, _) => throw new InvalidOperationException(method.Name));
        return proxy;
    }
    protected override object? Invoke(MethodInfo? method, object?[]? args) => handler(method!, args);
}
