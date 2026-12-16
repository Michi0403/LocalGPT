using LocalGPT.Components.Shared;
using Microsoft.AspNetCore.Components.Web;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Text.Json;

internal static class McpApprovalFixture
{
    internal static async Task CheckAsync(IServiceProvider root, string profile)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var directory = services.GetRequiredService<ILocalGptApplicationPathService>().GetLayout().UserDataRoot;
        if (!Path.GetFullPath(directory).StartsWith(Path.TrimEndingDirectorySeparator(profile) + Path.DirectorySeparatorChar,
            StringComparison.Ordinal)) throw new InvalidOperationException("Use a disposable application profile.");
        var file = Path.Combine(directory, "online-sources.json");
        var nonce = new string('B', 64);
        var fixture = new
        {
            catalogs = Array.Empty<string>(),
            servers = new[] { "docs", "engine" }.Select(alias => new { alias, revision = nonce, endpoint = $"https://{alias}.invalid/mcp", protectedToken = (string?)null,
                tools = new[] { new { name = "lookup", schema = """{"type":"object","properties":{"topic":{"type":"string"}},"required":["topic"]}""" } } })
        };
        await using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await JsonSerializer.SerializeAsync(stream, fixture);
        await using (var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>()))
        {
            await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var clients = (await renderer.RenderComponentAsync<McpClientsPanel>()).ToHtmlString();
                var picker = (await renderer.RenderComponentAsync<McpServerPicker>(
                    Microsoft.AspNetCore.Components.ParameterView.FromDictionary(new Dictionary<string, object?>
                    {
                        ["Label"] = "Team servers",
                        ["Value"] = new McpServerSelection { Mode = McpAccessMode.Selected }
                    }))).ToHtmlString();
                if (!clients.Contains("Trusted LocalGPT specialist") || !picker.Contains("Tool rounds") ||
                    !picker.Contains("Total tool calls") || !picker.Contains("Inherit both"))
                    throw new InvalidDataException("MCP peer or scoped automatic tool controls are missing.");
                if (!picker.Contains("Team servers") || !picker.Contains("engine") || !picker.Contains("docs"))
                    throw new InvalidDataException("MCP selection is missing globally paired servers.");
                var exchange = (await renderer.RenderComponentAsync<LearningExchangePanel>()).ToHtmlString();
                var card = (await renderer.RenderComponentAsync<OnlineTrainingPanel>()).ToHtmlString();
                if (!clients.Contains("https://docs.invalid/mcp") || !clients.Contains("lookup") ||
                    !exchange.Contains("Manage web sources") || !card.Contains("Check online for training"))
                    throw new InvalidDataException("Missing MCP pairing or catalog controls.");
            });
        }
        Console.WriteLine("Passed MCP, Learning exchange and model card component rendering in the isolated application profile.");
        var registry = services.GetRequiredService<IDxAiFunctionRegistry>();
        var discovery = await registry.InvokeAsync("mcp.client.tools", new() { Parameters = JsonSerializer.SerializeToElement(new { }), AutomaticInvocation = true });
        var advertised = JsonSerializer.SerializeToElement(discovery.Value)[0];
        var revision = advertised.GetProperty("revision").GetString();
        if (!discovery.Succeeded || revision is not { Length: 64 } || revision == nonce)
            throw new InvalidDataException("Paired tools were not discoverable.");
        Task<DxAiFunctionInvocationResult> Propose(object arguments) => registry.InvokeAsync("mcp.client.call",
            new() { Parameters = JsonSerializer.SerializeToElement(new { server = "docs", revision, tool = "lookup", arguments }),
                AutomaticInvocation = true, UserConfirmed = true });
        if ((await Propose(new { topic = 1 })).Status != "InvalidParameters")
            throw new InvalidDataException("The remote input schema was ignored.");
        var pending = await Propose(new { topic = "grid" });
        if (pending.Status != "HumanApprovalPending" || pending.HandlerDispatched == true)
            throw new InvalidDataException("Unreviewed MCP invocation.");
        await using var db = await services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>().CreateDbContextAsync();
        var card = await db.HumanCollaborationRequests.AsNoTracking().SingleAsync(x => x.OperationKey == "dxai.function.mcp.client.call");
        if (!card.Description.Contains("https://docs.invalid/mcp") || !card.Description.Contains(revision) ||
            !card.ConsumeApproval || card.ApprovalReuseScope != HumanApprovalReuseScope.ExactRequestOnce)
            throw new InvalidDataException("Incomplete MCP approval.");
        Console.WriteLine("Passed MCP Council discovery, schema rejection, forged confirmation and exact one-use Inbox approval checks.");
        var session = services.GetRequiredService<IChatSessionContext>();
        var chat = Guid.NewGuid();
        session.SetConversation(chat);
        var none = new McpServerSelection { Mode = McpAccessMode.None };
        var docs = new McpServerSelection { Mode = McpAccessMode.Selected, Revisions = [revision] };
        var toolScopes = services.GetRequiredService<LocalGPT.Services.McpAccessService>();
        var solo = new ChatMcpAccess { ConversationId = chat, SelectionJson = JsonSerializer.Serialize(none) };
        db.ChatMcpAccessRules.Add(solo);
        docs.AutomaticToolRounds = 12;
        var settings = new CouncilMcpAccess { Servers = docs };
        settings.Models["hostB/model"] = new() { AutomaticToolCalls = 55, AutomaticToolRounds = 0 };
        settings.Models["hostA/model"] = none;
        var team = new CouncilTeamConfiguration
        {
            Key = "engine-fixture", DisplayName = "Engine fixture", IsSystemSeed = false,
            McpAccessJson = JsonSerializer.Serialize(settings),
            RolesJson = JsonSerializer.Serialize(new OrganicCouncilRoleDefinition[]
            {
                new() { Role = "Artist", McpServers = new() { AutomaticToolCalls = 41 } }, new() { Role = "Reviewer", McpServers = none }
            })
        };
        db.CouncilTeamConfigurations.Add(team);
        var otherTeam = new CouncilTeamConfiguration
        {
            Key = "docs-fixture", DisplayName = "Docs fixture", IsSystemSeed = false,
            McpAccessJson = """{"servers":{"automaticToolRounds":0},"models":{"hostB/model":{"automaticToolCalls":60}}}""",
            RolesJson = team.RolesJson
        };
        db.CouncilTeamConfigurations.Add(otherTeam);
        await db.SaveChangesAsync();
        async Task<string[]> Servers()
        {
            var result = await registry.InvokeAsync("mcp.client.tools", new()
                { Parameters = JsonSerializer.SerializeToElement(new { }), AutomaticInvocation = true });
            return JsonSerializer.SerializeToElement(result.Value).EnumerateArray().Select(i => i.GetProperty("server").GetString()!).ToArray();
        }
        if ((await Servers()).Length != 0 || (await Propose(new { topic = "grid" })).Status != "DisabledByUserPolicy")
            throw new InvalidDataException("Solo chat access leaked.");
        var ambient = services.GetRequiredService<IAmbientLocalGptContext>();
        var run = Guid.NewGuid();
        IDisposable Participant(string role, string model, string? teamKey = null)
        {
            var identity = new CouncilExecutionIdentity(chat, null, null);
            // Set the transport-only attribution without making it writable on the public invocation contract.
            var property = typeof(CouncilExecutionIdentity).GetProperty("McpScope",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            property.SetValue(identity, Activator.CreateInstance(property.PropertyType, chat, run, teamKey ?? team.Key, role, model));
            return ambient.PushCouncil(run, 1, "Fixture", executionIdentity: identity);
        }
        using (Participant("Artist", "hostB/model"))
        {
            if (await toolScopes.ReadToolLimitsAsync(chat, default) != (12, 41))
                throw new InvalidDataException("Team, role and model tool limits did not compose.");
            if (!(await Servers()).SequenceEqual(["docs"])) throw new InvalidDataException("Team allow-list changed.");
            var proposed = await Propose(new { topic = "grid" });
            if (proposed.Status != "HumanApprovalPending" ||
                !await db.DeferredDxAiInvocations.AnyAsync(i => i.CouncilRunId == run && i.McpScopeJson != null))
                throw new InvalidDataException("MCP approval lost its participant.");
        }
        using (Participant("Artist", "hostB/model", otherTeam.Key))
            if (await toolScopes.ReadToolLimitsAsync(chat, default) != (0, 41))
                throw new InvalidDataException("The same model inherited settings from another team.");
        using (Participant("Reviewer", "hostB/model", otherTeam.Key))
            if (await toolScopes.ReadToolLimitsAsync(chat, default) != (0, 60))
                throw new InvalidDataException("Model overrides disappeared with MCP disabled.");
        foreach (var (role, model) in new[] { ("Reviewer", "hostB/model"), ("Artist", "hostA/model"), ("Missing", "hostB/model") })
        using (Participant(role, model))
        {
            if ((await Servers()).Length != 0 || (await Propose(new { topic = "grid" })).Status != "DisabledByUserPolicy")
                throw new InvalidDataException("A role or provider-bound model bypassed its limits.");
        }
        if (await toolScopes.ReadToolLimitsAsync(chat, default) != (null, null))
            throw new InvalidDataException("Null limits were not inherited.");
        solo.SelectionJson = """{"mode":2}""";
        db.ChatMcpAccessRules.Add(new() { ConversationId = chat, TeamKey = "*",
            SelectionJson = """{"mode":2,"automaticToolRounds":3,"automaticToolCalls":null}""" });
        await db.SaveChangesAsync();
        using (Participant("Artist", "hostB/model"))
        {
            if ((await Servers()).Length != 0 || await toolScopes.ReadToolLimitsAsync(chat, default) != (3, 41))
                throw new InvalidDataException("Chat limit lost during Council.");
        }
        if (await toolScopes.ReadToolLimitsAsync(chat, default) != (null, null))
            throw new InvalidDataException("Legacy settings did not inherit defaults.");
        solo.SelectionJson = """{"mode":2,"automaticToolRounds":null,"automaticToolCalls":0}""";
        await db.SaveChangesAsync();
        if (await toolScopes.ReadToolLimitsAsync(chat, default) != (null, 0) || (await Servers()).Length != 0)
            throw new InvalidDataException("A null round override changed the explicit unlimited call setting or server access.");
        solo.SelectionJson = "null";
        await db.SaveChangesAsync();
        if (await toolScopes.ReadToolLimitsAsync(chat, default) != (null, null) || (await Servers()).Length != 0)
            throw new InvalidDataException("A null selection must inherit tool defaults and keep server access closed.");
        session.SetConversation(Guid.NewGuid());
        if ((await Servers()).Length != 2) throw new InvalidDataException("A chat limit leaked across conversations.");
        Console.WriteLine("Passed EF Core MCP chat, team, role, host-specific model, inheritance and deferred origin checks.");
        await CheckToolDefaultUpgradeAsync(services, db, profile);
    }

    private static async Task CheckToolDefaultUpgradeAsync(IServiceProvider services, LocalGptMemoryDbContext db, string profile)
    {
        if (Path.GetFullPath(db.Database.GetDbConnection().DataSource) != Path.GetFullPath(Path.Combine(profile, "qa.db")))
            throw new InvalidOperationException("The upgrade test requires the disposable fixture database.");
        const string rounds = "OllamaMaximumAutomaticToolRounds";
        const string calls = "OllamaMaximumAutomaticToolCalls";
        var policy = services.GetRequiredService<ILocalGptRuntimePolicyDataService>();
        policy.Reload();
        if (policy.GetInt(rounds) != 8 || policy.GetInt(calls) != 32)
            throw new InvalidDataException("Unexpected automatic tool defaults in a fresh database.");

        // Simulate an older installation with a custom round count and no call-count row yet.
        var configured = await db.SystemVariables.SingleAsync(v => v.Name == rounds);
        configured.ValueString = "15";
        db.SystemVariables.Remove(await db.SystemVariables.SingleAsync(v => v.Name == calls));
        await db.SaveChangesAsync();
        await ActivatorUtilities.CreateInstance<DatabaseInitializationService>(services).InitializeAsync();
        policy.Reload();
        if (policy.GetInt(rounds) != 15 || policy.GetInt(calls) != 32)
            throw new InvalidDataException("Startup failed to restore the missing call default or replaced the operator's round count.");
        Console.WriteLine("Passed automatic tool defaults and upgrade with a missing call-count row.");
    }
}
