using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Resolves locally paired servers using the executing participant, never a model-supplied role or team.</summary>
public sealed class McpAccessService(IDbContextFactory<LocalGptMemoryDbContext> database,
    IAmbientLocalGptContext ambient, IChatSessionContext session, ILogger<McpAccessService> logger)
{
    internal const string CouncilChat = "*";
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false, RespectNullableAnnotations = true
    };

    internal McpInvocationScope Capture(Guid? conversationId = null)
    {
        try
        {
            var current = ambient.Current;
            if (current.CouncilRunId is { } run)
                return current.ExecutionIdentity?.McpScope is { } scope && scope.RunId == run
                    ? scope : new(null, run, "", "", "");
            return new(conversationId ?? session.ConversationId, null, "", "", "");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("McpAccessService.Capture failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<McpServerSelection> ReadChatAsync(Guid? conversation, string teamKey, CancellationToken token)
    {
        try
        {
            if (conversation is null) return new();
            await using var db = await database.CreateDbContextAsync(token);
            var key = teamKey.Trim().ToLowerInvariant();
            var saved = await db.ChatMcpAccessRules.AsNoTracking().Where(r => r.ConversationId == conversation && r.TeamKey == key)
                .Select(r => r.SelectionJson).SingleOrDefaultAsync(token);
            if (saved is null) return new();
            var rule = JsonSerializer.Deserialize<McpServerSelection>(saved, json) ?? throw new InvalidDataException();
            rule.Validate();
            return rule;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("McpAccessService.ReadChatAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task SaveChatAsync(Guid conversation, string teamKey, McpServerSelection selection, CancellationToken token)
    {
        try
        {
            if (conversation == Guid.Empty) throw new InvalidOperationException();
            selection.Validate();
            var key = teamKey.Trim().ToLowerInvariant();
            await using var db = await database.CreateDbContextAsync(token);
            var row = await db.ChatMcpAccessRules.SingleOrDefaultAsync(r => r.ConversationId == conversation && r.TeamKey == key, token);
            if (selection.IsInherited)
            {
                if (row is not null) db.ChatMcpAccessRules.Remove(row);
            }
            else
            {
                if (row is null)
                {
                    row = new() { ConversationId = conversation, TeamKey = key };
                    db.ChatMcpAccessRules.Add(row);
                }
                row.SelectionJson = JsonSerializer.Serialize(selection, json);
            }
            await db.SaveChangesAsync(token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("McpAccessService.SaveChatAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Reads both overrides once at the start of this participant's response.</summary>
    public async Task<(int? Rounds, int? Calls)> ReadToolLimitsAsync(Guid? conversationId, CancellationToken token)
    {
        try
        {
            var scope = Capture(conversationId);
            var selection = await ResolveAsync(scope, token);
            return (selection.AutomaticToolRounds, selection.AutomaticToolCalls);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("McpAccessService.ReadToolLimitsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<McpServerSelection> ResolveAsync(McpInvocationScope scope, CancellationToken token)
    {
        try
        {
            if (scope.RunId is null && scope.TeamKey.Length == 0)
                return await ReadChatAsync(scope.ConversationId, "", token);
            if (scope.RunId is null || string.IsNullOrWhiteSpace(scope.TeamKey) ||
                string.IsNullOrWhiteSpace(scope.Role) || string.IsNullOrWhiteSpace(scope.ModelKey))
                return new() { Mode = McpAccessMode.None };
            await using var db = await database.CreateDbContextAsync(token);
            var key = scope.TeamKey.Trim().ToLowerInvariant();
            var row = await db.CouncilTeamConfigurations.AsNoTracking()
                .Where(t => t.Key == key && t.IsEnabled && !t.IsDeleted)
                .Select(t => new { t.McpAccessJson, t.RolesJson }).SingleOrDefaultAsync(token);
            if (row is null) return new() { Mode = McpAccessMode.None };
            var policy = JsonSerializer.Deserialize<CouncilMcpAccess>(row.McpAccessJson, json) ?? throw new InvalidDataException();
            policy.Validate();
            var roles = JsonSerializer.Deserialize<OrganicCouncilRoleDefinition[]>(row.RolesJson, json) ?? throw new InvalidDataException();
            var role = roles.SingleOrDefault(r => string.Equals(r.Role, scope.Role, StringComparison.OrdinalIgnoreCase));
            var result = policy.Servers;
            if (role == null && roles.Any(r => r.McpServers.Mode != McpAccessMode.All))
                result = result.Intersect(null);
            if (role != null)
            {
                role.McpServers.Validate();
                result = result.Intersect(role.McpServers);
            }
            if (policy.Models.TryGetValue(scope.ModelKey, out var model)) result = result.Intersect(model);
            return result.Intersect(await ReadChatAsync(scope.ConversationId, CouncilChat, token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning("MCP access could not be verified ({Reason}). No servers are available.", ex.GetType().Name);
            return new() { Mode = McpAccessMode.None };
        }
    }
}
