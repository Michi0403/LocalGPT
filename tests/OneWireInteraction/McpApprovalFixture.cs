using LocalGPT.Components.Shared;
using Microsoft.AspNetCore.Components.Web;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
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
            servers = new[] { new { alias = "docs", revision = nonce, endpoint = "https://docs.invalid/mcp", protectedToken = (string?)null,
                tools = new[] { new { name = "lookup", schema = """{"type":"object","properties":{"topic":{"type":"string"}},"required":["topic"]}""" } } } }
        };
        await using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await JsonSerializer.SerializeAsync(stream, fixture);
        await using (var renderer = new HtmlRenderer(services, services.GetRequiredService<ILoggerFactory>()))
        {
            await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var clients = (await renderer.RenderComponentAsync<McpClientsPanel>()).ToHtmlString();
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
    }
}
