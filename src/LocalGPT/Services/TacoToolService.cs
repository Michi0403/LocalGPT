using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Mcp;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>Project the gateway and chat's paired tools without forwarding protocol credentials to the browser.</summary>
public sealed class TacoToolService(IDxAiFunctionRegistry registry, LocalGptMcpGatewayAccessor gateway,
    IOptionsMonitor<McpGatewayOptions> settings, ILogger<TacoToolService> logger)
{
    internal sealed record Choice(string Name, string Schema, string? Server = null, string? Revision = null)
    {
        public string Label => $"{Server ?? "LocalGPT"} · {Name}";
    }
    private sealed record Listing(string Server, string Revision, string Tool, string UntrustedInputSchema);
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web) { MaxDepth = 20, AllowDuplicateProperties = false };
    internal async Task<Choice[]> ListAsync(Guid conversation, CancellationToken token)
    {
        if (conversation == Guid.Empty) return [];
        var result = new List<Choice>();
        var available = registry.GetFunctions();
        var options = settings.CurrentValue;
        if (options.ExposeTools && !options.SpecialistOnly)
        {
            // In-process discovery needs no MCP listener. Keep the same exposure and parameter policies.
            result.AddRange(gateway.FilterFunctions(available)
                .Where(d => d.SupportsDirectInvocation && !d.WorkbenchOnly &&
                    (d.IsReadOnly && d.SupportsAutomaticInvocation || d.RequiresHumanConfirmation && d.SupportsDeferredApprovalRequest))
                .Select(d => new Choice(d.Name, d.ParameterSchemaJson)));
        }
        if (!available.Any(d => d.Name == "mcp.client.tools" && d.AvailableToAi && d.IsReadOnly && d.SupportsAutomaticInvocation)) return result.ToArray();
        var tools = await registry.InvokeAsync("mcp.client.tools", new()
        {
            ConversationId = conversation, Parameters = JsonSerializer.SerializeToElement(new { }), RequestedBy = "Taco Gent"
        },token);
        if (tools.Succeeded && tools.Value != null)
        {
            var entries = JsonSerializer.SerializeToElement(tools.Value, json).Deserialize<Listing[]>(json) ?? [];
            result.AddRange(entries.Where(e => e.Revision is { Length: 64 } && e.Revision.All(char.IsAsciiHexDigit) &&
                !string.IsNullOrWhiteSpace(e.Server) && !string.IsNullOrWhiteSpace(e.Tool))
                .Select(e => new Choice(e.Tool,e.UntrustedInputSchema,e.Server,e.Revision)));
        }
        return result.ToArray();
    }

    internal string Suggestion(string response)
    {
        if (response.Length > 8000) throw new InvalidDataException();
        var begin = response.IndexOf('{');
        var end = response.LastIndexOf('}');
        if (begin < 0 || end < begin) throw new InvalidDataException();
        return Parse(response[begin..(end+1)]).GetRawText();
    }

    private JsonElement Parse(string args)
    {
        if (args.Length > 8000) throw new InvalidDataException();
        var parsed = JsonSerializer.Deserialize<JsonElement>(args,json);
        if (parsed.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
        return parsed;
    }

    internal async Task<(string State,string? Output)> RequestAsync(Choice selected, string args, Guid conversation, CancellationToken token)
    {
        var parameters = Parse(args);
        if (!(await ListAsync(conversation,token)).Contains(selected)) return ("Tool unavailable or access changed. Refresh first.",null);
        if (selected.Server == null)
        {
            var descriptor = gateway.FilterFunctions(registry.GetFunctions()).SingleOrDefault(d => d.Name == selected.Name);
            if (descriptor == null || !gateway.IsFunctionInvocationAllowed(descriptor, parameters, out _))
                return ("Unavailable under the current MCP policy.",null);
        }
        var remote = selected.Server != null;
        var response = await registry.InvokeAsync(remote ? "mcp.client.call" : selected.Name, new()
        {
            RequestedBy = "Taco Gent", ConversationId = conversation,
            Parameters = remote ? JsonSerializer.SerializeToElement(new { server = selected.Server, revision = selected.Revision,
                tool = selected.Name, arguments = parameters }) : parameters
        }, token);
        if (response.Status == "HumanApprovalPending") return ("Review this exact request in Approvals & team.",null);
        if (!response.Succeeded || response.Value == null) return (response.Status,null);
        try
        {
            var output = JsonSerializer.Serialize(response.Value,json);
            return (response.Status,output.Length <= 8000 ? output : output[..8000] + "…");
        }
        catch (JsonException)
        {
            logger.LogWarning("Tool completed but its result was too complex for the companion preview.");
            return ("Completed. Review the result in LocalGPT.",null);
        }
    }
}
