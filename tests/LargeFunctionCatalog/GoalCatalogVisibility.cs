using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

internal static class GoalCatalogVisibility
{
    internal static async Task RunAsync(IDxAiFunctionRegistry registry, IDxAiFunctionCatalogService catalog)
    {
        const string teamKey = "f20";
        const string required = "user.codex.f20.064";
        const string allowedByTeam = "user.codex.f20.049";
        string[] excluded = ["user.codex.f20.065", "user.codex.f20.066", "user.codex.f20.067", "user.codex.f20.068"];
        var snapshot = new RuntimeCapabilityDirectorySnapshot
        {
            Functions = registry.GetFunctions(),
            CatalogEntries = await catalog.GetEntriesAsync()
        };
        var expectedNames = snapshot.GetAiExposedFunctions().Select(row => row.Function.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var directory = FixtureProxy.Create<IRuntimeCapabilityDirectoryService>((name, _) => name == "SynchronizeAsync"
            ? Task.FromResult(snapshot) : throw new UnexpectedMethodException(name));
        var team = new OrganicCouncilTeamDefinition { Key = teamKey, AllowedAutomaticFunctions = [allowedByTeam, excluded[0]] };
        var teams = FixtureProxy.Create<ICouncilTeamConfigurationService>((name, _) => name == "GetTeamsAsync"
            ? Task.FromResult<IReadOnlyList<OrganicCouncilTeamDefinition>>([team]) : throw new UnexpectedMethodException(name));
        var peers = FixtureProxy.Create<IOneWirePeerRegistry>((name, _) => name == "GetPeers"
            ? Array.Empty<OneWirePeerAdvertisement>() : throw new UnexpectedMethodException(name));
        var staffing = FixtureProxy.Create<ICouncilTeamStaffingEstimator>((name, _) => name == "CanStaff" ? true : throw new UnexpectedMethodException(name));
        var candidate = new MultiModelCouncilModelCandidate("f20-planner", "Ollama", "http://127.0.0.1:1",
            true, true, true, "Codex testing") { Capabilities = ["completion"] };
        string? plannerInput = null;
        var response = JsonSerializer.Serialize(new GoalSemanticProposal
        {
            TeamKey = teamKey, Steps = [new() { Objective = "Read fixture value", TeamKey = teamKey }],
            Functions = [required, ..excluded]
        });
        var chat = FixtureProxy.Create<IChatClient>((name, args) =>
        {
            if (name == "Dispose") return null;
            if (name != "GetResponseAsync") throw new UnexpectedMethodException(name);
            plannerInput = ((IEnumerable<ChatMessage>)args![0]!).Single(message => message.Role == ChatRole.User).Text;
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, response)));
        });
        var providers = FixtureProxy.Create<IProviderModelRuntimeService>((name, _) => name switch
        {
            "GetCandidatesAsync" => Task.FromResult<IReadOnlyList<MultiModelCouncilModelCandidate>>([candidate]),
            "InspectSelectedModelCapabilitiesAsync" => Task.CompletedTask,
            "CreateChatClient" => chat,
            _ => throw new UnexpectedMethodException(name)
        });
        var configuration = FixtureProxy.Create<IOptionsMonitor<ConfigurationRoot>>((name, _) =>
            name == "get_CurrentValue" ? new ConfigurationRoot() : throw new UnexpectedMethodException(name));
        var settings = FixtureProxy.Create<ILocalGptRuntimePolicyDataService>((name, args) => (name, args?[0]) switch
        {
            ("GetInt", _) => 512,
            ("GetString", _) => "Return the plan.",
            ("GetJson", "ProviderModelRuntimeParametersJson") => new ProviderModelRuntimeParameters(),
            ("GetJson", "OllamaRequestBudgetPolicyJson") => new OllamaRequestBudgetPolicy { ThinkingReserveTokens = 0, ContextSafetyMarginTokens = 0, CharactersPerToken = 3.2 },
            _ => throw new UnexpectedMethodException(name)
        });
        var roads = FixtureProxy.Create<ICouncilHardwareRoadPlanner>((name, args) => name == "BuildPlans"
            ? new Dictionary<string, CouncilHardwareRoadPlan>
            {
                [candidate.SelectionKey] = new(candidate.ModelName, default, 0, "Codex testing", teamKey, 100, 512, (int)args![3]!, null, 1)
            } : throw new UnexpectedMethodException(name));
        using var logger = LoggerFactory.Create(builder => builder.AddConsole().SetMinimumLevel(LogLevel.Warning));
        var service = new GoalExecutionService(directory, teams, null!, null!, providers, configuration, settings,
            null!, null!, null!, peers, null!, null!, null!, staffing, roads, null!, null!, null!, null!, null!, null!, logger.CreateLogger<GoalExecutionService>());
        foreach (var (contextTokens, expectedCount) in new[] { (120000, 48), (1080, 8) })
        {
            plannerInput = null;
            var result = await service.PlanAsync(new GoalExecutionRequest
            {
                GoalText = "Read fixture value", PreserveSelectedTeam = true,
                RequiredFunctions = [required, ..excluded],
                CouncilRequest = new() { CouncilTeamKey = teamKey, ModelSelections = [candidate.ToReference()], MaxContextTokens = contextTokens }
            });
            if (result.PlannerSource != "ModelSemantic" || plannerInput is null)
                throw new InvalidOperationException("The product semantic planner did not reach the fixture model.");
            using var doc = JsonDocument.Parse(plannerInput);
            var prompt = doc.RootElement;
            var offered = prompt.GetProperty("functions").EnumerateArray().Select(row => row.GetProperty("Name").GetString()!).ToArray();
            if (offered.Length != expectedCount || !offered.Contains(required) || !offered.All(expectedNames.Contains)
                || excluded.Any(plannerInput.Contains) || !result.AvailableFunctions.SequenceEqual([required])
                || !excluded.ToHashSet().SetEquals(result.MissingRequirements)
                || !prompt.GetProperty("requiredFunctions").EnumerateArray().Select(row => row.GetString()).SequenceEqual([required]))
                throw new InvalidOperationException($"Unexpected goal exposure for context {contextTokens}, count {offered.Length}.");
            if (expectedCount == 48 && !prompt.GetProperty("teams")[0].GetProperty("functions").EnumerateArray()
                .Select(row => row.GetString()).SequenceEqual([allowedByTeam]))
                throw new InvalidOperationException("The saved team exposed an unauthorized function.");
        }
        Console.WriteLine("Passed F20 goal planning: full 48 and compact 8 projections prioritize eligible #64, filter hidden team and required names, reject four guessed functions.");
    }
}
