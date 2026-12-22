using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>
/// Coordinates DevExpress AI function catalog behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
public sealed partial class DxAiFunctionCatalogService
{
    /// <summary>Returns callable runtime descriptors with their current, persisted AI exposure policies.</summary>
    /// <param name="cancellationToken">Cancels the catalog read.</param>
    /// <returns>All eligible functions before search, pagination or a request-specific allow-list.</returns>
    public async Task<IReadOnlyList<(DxaichatFunctionInfo Function, DxAiFunctionCatalogEntry Policy)>> GetAiFunctionsAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var policies = await GetEntriesAsync(cancellationToken).ConfigureAwait(false);
            var snapshot = new RuntimeCapabilityDirectorySnapshot { Functions = registry.GetFunctions(), CatalogEntries = policies };
            var available = snapshot.GetAiExposedFunctions().Where(row => row.Function.SupportsDirectInvocation).ToList();
            if (registry is DxAiFunctionRegistry live && !await live.CanOfferMcpAsync(cancellationToken))
                available.RemoveAll(row => row.Function.Name is "mcp.client.tools" or "mcp.client.call");
            return available;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("DxAiFunctionCatalogService.GetAiFunctionsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Two-stage, persisted-policy-aware function discovery. Detail schemas are returned only when explicitly requested.</summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The DevExpress AI function discovery result produced by the operation.</returns>
    public async Task<DxAiFunctionDiscoveryResult> DiscoverForAiAsync(DxAiFunctionDiscoveryRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(request);
            var directory = await GetAiFunctionsAsync(cancellationToken).ConfigureAwait(false);
            var tokens = (request.Query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var results = directory.Select(row => new
                {
                    row.Function,
                    row.Policy,
                    Score = tokens.Sum(token =>
                        row.Function.Name.Contains(token, StringComparison.OrdinalIgnoreCase) ? 4 :
                        row.Function.Purpose.Contains(token, StringComparison.OrdinalIgnoreCase) ? 2 :
                        row.Function.Parameters.Contains(token, StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                })
                .Where(row => tokens.Length == 0 || row.Score > 0)
                .OrderByDescending(row => row.Score)
                .ThenBy(row => row.Function.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            logger.LogDebug("Policy-filtered DX function discovery returned {Total} candidate(s); page size {Take}.", results.Count, request.Take);
            return new DxAiFunctionDiscoveryResult
            {
                Total = results.Count,
                Functions = results.Skip(Math.Max(0, request.Skip)).Take(Math.Clamp(request.Take, 1, 50))
                    .Select(row => new DxAiFunctionDiscoveryItem
                    {
                        FunctionName = row.Function.Name,
                        Purpose = row.Function.Purpose,
                        DescriptorHash = row.Policy.DescriptorHash,
                        ParameterSchemaJson = request.IncludeSchemas ? row.Function.ParameterSchemaJson : string.Empty,
                        IsReadOnly = row.Function.IsReadOnly,
                        RequiresFrontendConfirmation = row.Policy.RequiresFrontendConfirmation ||
                            (!row.Function.IsReadOnly && !row.Function.IsCoordinationOnly),
                        SupportsAutomaticInvocation = row.Function.SupportsAutomaticInvocation
                    }).ToList()
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Discovering policy-enabled DX functions failed; search input was omitted.");
            throw;
        }
    }
}
