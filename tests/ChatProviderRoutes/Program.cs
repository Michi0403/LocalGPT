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
    return new(client, prefix + candidate.SelectionKey, candidate.Provider, candidate.ModelName, candidate.Endpoint);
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
