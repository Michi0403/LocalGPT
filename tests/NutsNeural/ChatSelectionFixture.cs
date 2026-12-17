using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using LocalGPT.Services.Persistence;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;

namespace LocalGPT.Validation.Neural;

internal static class ChatSelectionFixture
{
    internal static void Verify(TestFactory factory,
        NutsNeuralPolicyService policies, List<ProviderModelReference> models, string[] routes,
        MethodInfo select, Func<string, string> digest)
    {
        // Use the application's shipped chat normalization rules without loading a user profile.
        var runtime = new LocalGptRuntimePolicyDataService(null!,
            new LocalGptRuntimePolicySeedDataService(NullLogger<LocalGptRuntimePolicySeedDataService>.Instance),
            new RegexEngineService(NullLogger<RegexEngineService>.Instance),
            new JsonTextService(NullLogger<JsonTextService>.Instance),
            NullLogger<LocalGptRuntimePolicyDataService>.Instance);
        var catalog = new LocalGptCatalogService(runtime, NullLogger<LocalGptCatalogService>.Instance);
        var text = new CouncilTextService(null!, catalog, runtime, NullLogger<CouncilTextService>.Instance);
        var renderer = new CouncilRuntimeService(text, catalog, runtime, null!, null!, NullLogger<CouncilRuntimeService>.Instance);
        MultiModelCouncilRequest NewRequest() => new() { ModelSelections = models, IncludeMemory = true, SaveToMemory = true };
        var chat = new CouncilChatClient(null!, NewRequest, NullLogger.Instance, renderer, text, catalog, null!, null!);
        var create = typeof(CouncilChatClient).GetMethod("CreateRequest", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var team = new OrganicCouncilTeamDefinition { Key = "chat-test" };
        const string goal = "First line\r\nsecond line";
        ChatMessage User() => new(ChatRole.User, goal);
        MultiModelCouncilRequest Render(params ChatMessage[] messages) =>
            (MultiModelCouncilRequest)create.Invoke(chat, [messages])!;

        void Check(MultiModelCouncilRequest input, string scenario, bool expected = false)
        {
            var result = new MultiModelCouncilResult { RunId = Guid.NewGuid() };
            var baseline = new[] { routes[1] };
            var choice = ((IReadOnlyList<string> Models, string Reason))select.Invoke(
                policies, [input, result, team, "Author", routes, baseline])!;
            if (!choice.Models.SequenceEqual(baseline))
                throw new InvalidDataException($"Chat eligibility changed the original assignee without a policy for {scenario}.");
            using var db = factory.CreateDbContext();
            var prefix = $"selection:{result.RunId}:";
            var record = db.NutsNeuralRecords.SingleOrDefault(x => x.Key.StartsWith(prefix));
            if ((record != null) != expected)
                throw new InvalidDataException($"Unexpected chat role selection for {scenario}.");
            if (record == null) return;
            using var saved = JsonDocument.Parse(record.Payload);
            if (saved.RootElement.GetProperty("PromptSha256").GetString() != digest(goal))
                throw new InvalidDataException("Chat framing changed the frozen task digest.");
        }

        var single = Render(User());
        Check(single, "single text turn", true);
        var serialized = JsonSerializer.SerializeToElement(single, JsonSerializerOptions.Web);
        if (serialized.TryGetProperty("singleTurnChat", out _))
            throw new InvalidDataException("A private chat marker escaped to the wire.");
        var copy = serialized.Deserialize<MultiModelCouncilRequest>(JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("The saved request was empty.");
        Check(copy, "round-tripped request without live provenance");
        var noMemory = Render(User());
        noMemory.IncludeMemory = false;
        Check(noMemory, "memory disabled");
        var noSaving = Render(User());
        noSaving.SaveToMemory = false;
        Check(noSaving, "storage disabled");
        var recovery = Render(User());
        recovery.GoalRecoveryCompactContext = true;
        Check(recovery, "compact goal recovery");
        var imitation = NewRequest();
        imitation.Prompt = single.Prompt;
        imitation.GoalText = goal;
        Check(imitation, "untrusted copy of rendered prompt");
        Check(Render(User(), User()), "deduplicated conversation");
        Check(Render(new(ChatRole.User, "Other question"), User()), "earlier goal");
        Check(Render(new(ChatRole.Assistant, "Earlier answer"), User()), "prior answer");
        Check(Render(new(ChatRole.System, "Extra context"), User()), "non-user context");
        Check(Render(new ChatMessage(ChatRole.User, "a &amp; b")), "rewritten user text");
        Check(Render(new ChatMessage(ChatRole.User, new string('x', 33000))), "truncated user text");
        Check(Render(new ChatMessage(ChatRole.User, [new TextContent(goal), new TextContent("")])), "multiple content parts");
        single.AttachedWorkspaceNames.Add("chat-upload-test");
        Check(single, "attachment");
        var unknownAttachments = Render(User());
        unknownAttachments.AttachedWorkspaceNames = null!;
        Check(unknownAttachments, "unknown attachment state");
        var changed = Render(User());
        changed.GoalText = "Other goal";
        Check(changed, "changed goal");
        var extended = Render(User());
        extended.Prompt += "\nextra step";
        Check(extended, "expanded workflow");
        Console.WriteLine("Passed single-turn chat goal identity and exclusion controls.");
    }
}
