using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.Formatting;
using Microsoft.Extensions.AI;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.Services;

/// <summary>
/// Represents an Ollama thinking chat application type, grouping the state and behavior that belong to that domain concept.
/// </summary>
public sealed partial class OllamaThinkingChatClient
{
    /// <summary>
    /// Builds automatic tools for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="cancellationToken">Cancels the policy read.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<List<OllamaToolDefinition>?> BuildAutomaticToolsAsync(CancellationToken cancellationToken)
    {
    try
    {
            if (!automaticToolsEnabled)
                return null;

            if (functionRegistry is null)
            {
                logger.LogWarning("Ollama model {Model} has no DXFunction registry, so native tool metadata cannot be attached.", model);
                return null;
            }

            var functions = await GetAutomaticFunctionsAsync(cancellationToken).ConfigureAwait(false);
            if (functions.Count == 0)
            {
                logger.LogWarning("Ollama model {Model} has no policy-approved automatic DXFunctions to attach.", model);
                return null;
            }

            // Ollama receives transport-safe tool names rather than canonical DXFunction names. Reject any
            // collision before native metadata is sent so two registry functions can never masquerade as one tool.
            ValidateUniqueAutomaticToolNames(functions);
            logger.LogInformation("Attaching {FunctionCount} policy-approved automatic DXFunctions to Ollama model {Model}.", functions.Count, model);
            return functions.Select(function => new OllamaToolDefinition
            {
                Function = new OllamaToolFunctionDefinition
                {
                    Name = ToOllamaToolName(function.Name),
                    Description = $"{function.Purpose} Parameters: {function.Parameters} Safety: {function.SafetyNotes}" +
                        (function.RequiresHumanConfirmation || !function.SupportsAutomaticInvocation
                            ? " Request this function normally. Exact-parameter validation and the Human Collaboration approval queue control execution; pending/declined calls do not execute."
                            : string.Empty),
                    Parameters = BuildParametersSchema(function)
                }
            }).ToList();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(BuildAutomaticToolsAsync)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(BuildAutomaticToolsAsync)} failed.");
        throw;
    }
}

    /// <summary>
    /// Selects the complete existing discovery broker plus workspace readers from already allowed tools.
    /// </summary>
    /// <param name="tools">Native tools already permitted by the registry and request policy.</param>
    /// <param name="brokerOnly">Include only the discovery broker when the direct tools do not fit.</param>
    /// <returns>A smaller usable tool directory, or null if reducing it would remove necessary broker capabilities.</returns>
    private List<OllamaToolDefinition>? GetDiscoveryBrokerTools(IReadOnlyList<OllamaToolDefinition> tools, bool brokerOnly = false)
    {
        try
        {
            var names = tools.Select(tool => tool.Function.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (!names.Contains(ToTransportToolName("dxai.tools.discover")) ||
                !names.Contains(ToTransportToolName("dxai.tools.preview")) ||
                !names.Contains(ToTransportToolName("dxai.tools.invoke")))
                return null;
            var compact = tools.Where(tool =>
                tool.Function.Name.StartsWith("dxai_tools_", StringComparison.OrdinalIgnoreCase) ||
                !brokerOnly && (tool.Function.Name.StartsWith("chat_upload_workspace_", StringComparison.OrdinalIgnoreCase) ||
                    tool.Function.Name.StartsWith("ai_help_", StringComparison.OrdinalIgnoreCase))).ToList();
            return compact.Count < tools.Count ? compact : null;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Could not select the discovery broker for Ollama model {Model}.", model);
            throw;
        }
    }

    /// <summary>
    /// Retrieves automatic functions for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="cancellationToken">Cancels the policy read.</param>
    /// <param name="includeUnlisted">Include catalog-eligible functions outside this request's preferences for broker-enabled resolution.</param>
    /// <returns>The collection produced by the operation.</returns>
    private async Task<IReadOnlyList<DxaichatFunctionInfo>> GetAutomaticFunctionsAsync(CancellationToken cancellationToken, bool includeUnlisted = false) {
    try
    {
        // Offer approval-gated DXFunctions to models as callable requests, too.
        // The registry still validates exact parameters and queues consequential
        // invocations for a local human decision; advertising != authorization.
        // Strict Council allow-lists remain honored by the resolver below.
        if (functionCatalog is null || functionRegistry is null)
            return [];
        var available = await functionCatalog.GetAiFunctionsAsync(cancellationToken).ConfigureAwait(false);
        return available.Select(row => row.Function)
            .Where(function => function.AvailableToAi && (function.SupportsAutomaticInvocation || function.RequiresHumanConfirmation ||
                 function.SupportsDeferredApprovalRequest) &&
                (includeUnlisted || automaticFunctionAllowList is null || automaticFunctionAllowList.Contains(function.Name)))
            .OrderBy(function => function.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            throw;
        logger.LogWarning(__serviceMethodException, "Omitting Ollama tool metadata because the AI function catalog could not be read.");
        return [];
    }
}

    /// <summary>
    /// Performs to Ollama tool calls for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="calls">Recovered devexpress ai function call dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<OllamaToolCall> ToOllamaToolCalls(IEnumerable<RecoveredDxAiFunctionCall> calls) {
    try
    {
        return calls.Select(call => new OllamaToolCall
        {
            Function = new OllamaToolFunctionCall
            {
                Name = ToTransportToolName(call.FunctionName),
                Arguments = call.Arguments.Clone()
            }
        }).ToList();
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(ToOllamaToolCalls)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(ToOllamaToolCalls)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs to transport tool name for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="registryName">Registry name value supplied to the Ollama thinking chat operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ToTransportToolName(string registryName)
    {
    try
    {
            var builder = new StringBuilder(registryName.Length);
            foreach (var character in registryName)
                builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
            return builder.ToString();
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(ToTransportToolName)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(ToTransportToolName)} failed.");
        throw;
    }
}

    /// <summary>
    /// Performs deduplicate tool calls for <see cref="OllamaThinkingChatClient"/>, keeping the operation consistent with the state and invariants of the surrounding Ollama thinking chat workflow.
    /// </summary>
    /// <param name="toolCalls">Ollama tool call dependency used by the Ollama thinking chat workflow to provide the corresponding application capability.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<OllamaToolCall> DeduplicateToolCalls(IEnumerable<OllamaToolCall> toolCalls)
    {
    try
    {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<OllamaToolCall>();
            foreach (var call in toolCalls)
            {
                var key = $"{call.Function.Name}\n{NormalizeArguments(call.Function.Arguments).GetRawText()}";
                if (seen.Add(key))
                    result.Add(call);
            }
            return result;
    
    }
    catch (Exception __serviceMethodException)
    {
        if (__serviceMethodException is OperationCanceledException)
            logger.LogDebug(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(DeduplicateToolCalls)} was canceled.");
        else
            logger.LogError(__serviceMethodException, $"Service method {nameof(OllamaThinkingChatClient)}.{nameof(DeduplicateToolCalls)} failed.");
        throw;
    }
}

}
