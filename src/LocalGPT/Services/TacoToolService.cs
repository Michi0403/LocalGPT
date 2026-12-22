using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Mcp;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace LocalGPT.Services;

/// <summary>Project the gateway and chat's paired tools without forwarding protocol credentials to the browser.</summary>
public sealed class TacoToolService(IDxAiFunctionRegistry registry, LocalGptMcpGatewayAccessor gateway,
    IDxAiFunctionCatalogService catalog, IOptionsMonitor<McpGatewayOptions> settings, ILogger<TacoToolService> logger)
{
    internal sealed record Choice(string Name, string Schema, string? Server = null, string? Revision = null,
        string Purpose = "", bool Approval = true)
    {
        public string Label => $"{Server ?? "LocalGPT"} · {Name}";
    }
    private sealed record Listing(string Server, string Revision, string Tool, string UntrustedInputSchema);
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web) { MaxDepth = 20, AllowDuplicateProperties = false };
    internal bool Eligible(DxaichatFunctionInfo d)
    {
        try
        {
            return d.AvailableToAi && d.SupportsDirectInvocation && !d.WorkbenchOnly &&
        !d.Name.StartsWith("mcp.client.", StringComparison.OrdinalIgnoreCase) &&
        !d.Name.Equals(McpSpecialistFunction.ToolName, StringComparison.OrdinalIgnoreCase) &&
        ((d.IsReadOnly || d.IsCoordinationOnly) && d.SupportsAutomaticInvocation ||
         d.RequiresHumanConfirmation || d.SupportsDeferredApprovalRequest);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("TacoToolService.Eligible failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<Choice[]> ListAsync(Guid conversation, CancellationToken token, bool includeChat = false)
    {
        try
        {
            if (conversation == Guid.Empty) return [];
            var result = new List<Choice>();
            var directory = await catalog.GetAiFunctionsAsync(token);
            var available = directory.Select(row => row.Function).ToArray();
            var options = settings.CurrentValue;
            if (includeChat || options.ExposeTools && !options.SpecialistOnly)
            {
                // Local Chat is an explicit per-popup opt-in. It never changes what an
                // external MCP client can discover or turns a route into a callable tool.
                var allowed = includeChat ? available : gateway.FilterFunctions(available);
                var policies = directory.ToDictionary(row => row.Function.Name, row => row.Policy, StringComparer.OrdinalIgnoreCase);
                result.AddRange(allowed.Where(Eligible).Select(d => new Choice(d.Name, d.ParameterSchemaJson,
                    Purpose: d.Purpose, Approval: policies[d.Name].RequiresFrontendConfirmation ||
                    d.RequiresHumanConfirmation || !d.SupportsAutomaticInvocation || !(d.IsReadOnly || d.IsCoordinationOnly))));
            }
            if (!available.Any(d => d.Name == "mcp.client.tools" && d.AvailableToAi && d.IsReadOnly && d.SupportsAutomaticInvocation) ||
                !available.Any(d => d.Name == "mcp.client.call" && d.AvailableToAi)) return result.ToArray();
            var tools = await registry.InvokeAsync("mcp.client.tools", new()
            {
                ConversationId = conversation, Parameters = JsonSerializer.SerializeToElement(new { }), RequestedBy = "Taco Gent", AutomaticInvocation = true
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
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("TacoToolService.ListAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal string Suggestion(string response)
    {
        try
        {
            if (response.Length > 8000) throw new InvalidDataException();
            var begin = response.IndexOf('{');
            var end = response.LastIndexOf('}');
            if (begin < 0 || end < begin) throw new InvalidDataException();
            return Parse(response[begin..(end+1)]).GetRawText();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("TacoToolService.Suggestion failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private JsonElement Parse(string args)
    {
        try
        {
            if (args.Length > 8000) throw new InvalidDataException();
            var parsed = JsonSerializer.Deserialize<JsonElement>(args,json);
            if (parsed.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
            return parsed;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("TacoToolService.Parse failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<(string State,string? Output)> RequestAsync(Choice selected, string args, Guid conversation, CancellationToken token, bool includeChat = false)
    {
        var parameters = Parse(args);
        if (!(await ListAsync(conversation,token,includeChat)).Contains(selected)) return ("Tool unavailable or access changed. Refresh first.",null);
        if (selected.Server == null)
        {
            var directory = registry.GetFunctions();
            var descriptor = (includeChat ? directory : gateway.FilterFunctions(directory)).SingleOrDefault(d => d.Name == selected.Name);
            if (descriptor == null || !Eligible(descriptor) || descriptor.ParameterSchemaJson != selected.Schema ||
                !gateway.IsFunctionInvocationAllowed(descriptor, parameters, out _))
                return ("Unavailable under the current MCP policy.",null);
        }
        var remote = selected.Server != null;
        var response = await registry.InvokeAsync(remote ? "mcp.client.call" : selected.Name, new()
        {
            RequestedBy = "Taco Gent", ConversationId = conversation, AutomaticInvocation = true,
            ModelGeneratedArguments = !remote,
            Parameters = remote ? JsonSerializer.SerializeToElement(new { server = selected.Server, revision = selected.Revision,
                tool = selected.Name, arguments = parameters }) : parameters
        }, token);
        if (response.Status is "HumanApprovalPending" or "HumanApprovalDeferred") return ("Review this exact request in Approvals & team.",null);
        if (!response.Succeeded || response.Value == null) return (response.Status,null);
        try
        {
            var output = JsonSerializer.Serialize(response.Value,json);
            var state = response.InputFeedback.Length == 0 ? response.Status : $"{response.Status} · Nurse corrected {string.Join(", ", response.InputFeedback)}";
            return (state,output.Length <= 8000 ? output : output[..8000] + "…");
        }
        catch (JsonException)
        {
            logger.LogWarning("Tool completed but its result was too complex for the companion preview.");
            return ("Completed. Review the result in LocalGPT.",null);
        }
    }
}
