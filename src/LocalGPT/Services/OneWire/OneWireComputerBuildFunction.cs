using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Offers an exact build to a paired computer or retrieves the last receipt with a separate user decision.</summary>
/// <param name="checks">Uses the same scoped HTTPS connection and computer trust as the security page.</param>
/// <param name="json">Binds and reports the typed Council action.</param>
/// <param name="context">Supplies the trusted local operator or deferred approval scope.</param>
/// <param name="vocabulary">Resolves local authority types.</param>
/// <param name="logger">Reports outcome categories without project or network identifiers.</param>
public sealed class OneWireComputerBuildFunction(OneWireComputerCheckService checks, IDxAiFunctionJsonService json,
    IAmbientLocalGptContext context, ILocalGptVocabularyService vocabulary,
    ILogger<OneWireComputerBuildFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>Requires approval even for a status refresh because it contacts another computer.</summary>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "onewire.computer.build", "POST", "/api/dxai/functions/onewire.computer.build/invoke",
        "List named computers, request a build, check the exact receipt or request a restart review after success.",
        "Use listDestinations alone for names. Select destination by name or provide peerId and origin. For a build supply project, branch, commit and includeTests. For results supply expectedRequestId without build. Request restart review separately with requestRestartReview and the passed ID.",
        "Each call needs approval. The receiver approves local tools and must separately approve any restart with MFA. Pending does not mean success.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {"type":"object","additionalProperties":false,"properties":{
          "destination":{"type":"string","minLength":1,"maxLength":48},"listDestinations":{"type":"boolean"},
          "requestRestartReview":{"type":"boolean"},
          "peerId":{"type":"string","pattern":"^localgpt-host-[0-9A-Fa-f]{64}$"},
          "origin":{"type":"string","maxLength":512},"expectedRequestId":{"type":"string","format":"uuid"},
          "build":{"type":"object","additionalProperties":false,"required":["project","branch","commit","includeTests"],
            "properties":{"project":{"type":"string","maxLength":100},"branch":{"type":"string","maxLength":160},
              "commit":{"type":"string","pattern":"^([0-9a-fA-F]{40}|[0-9a-fA-F]{64})$"},"includeTests":{"type":"boolean"}}}}}
        """);

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!request.UserConfirmed || request.PreviewOnly || request.AutomaticInvocation ||
                !context.Current.IsTrustedHumanInteraction(vocabulary.Get()))
                return json.InvalidParameters("Approve this computer request in LocalGPT before contacting the peer.");
            var binding = json.Bind<ComputerBuildParameters>(request.Parameters);
            if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
            var input = binding.Value;
            var explicitAddress = !string.IsNullOrEmpty(input.PeerId) || !string.IsNullOrEmpty(input.Origin);
            if (input.ListDestinations)
            {
                if (input.Destination != null || explicitAddress || input.Build != null || input.ExpectedRequestId.HasValue || input.RequestRestartReview)
                    return json.InvalidParameters("List destinations separately.");
                return json.Success(await checks.DestinationNamesAsync(cancellationToken).ConfigureAwait(false), "Available");
            }
            if (input.ExpectedRequestId is Guid expected && (expected == Guid.Empty || input.Build != null))
                return json.InvalidParameters("Use a request ID only when reading a receipt.");
            if (input.RequestRestartReview && !input.ExpectedRequestId.HasValue)
                return json.InvalidParameters("A restart review requires the successful build request ID.");
            if (input.Build?.Work != null || input.Build is { Valid: false } || (input.Destination == null
                ? string.IsNullOrWhiteSpace(input.PeerId) || string.IsNullOrWhiteSpace(input.Origin)
                : explicitAddress || string.IsNullOrWhiteSpace(input.Destination) || input.Destination.Length > 48))
                return json.InvalidParameters("Choose one saved destination or a peer and origin. Check the exact Git coordinates.");
            var status = await checks.CoordinateAsync(input, cancellationToken).ConfigureAwait(false);
            if (!MatchesReceipt(input, status))
                return json.InvalidParameters("No matching receipt. The outcome of this build is unknown.");
            return json.Success(status, input.RequestRestartReview ? "Restart review requested" : input.Build == null ? "Checked" : "Requested");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Peer build communication failed ({Type}).", ex.GetType().Name);
            return json.InvalidParameters("No verified response. Check the trusted peer and request status before retrying.");
        }
    }

    /// <summary>Uncorrelated host checks may omit the ID. A requested receipt must match exactly.</summary>
    /// <param name="input">Validated status or build selection.</param>
    /// <param name="status">Authenticated status for the selected peer.</param>
    /// <returns>False if the requested receipt is missing or has since been replaced.</returns>
    internal bool MatchesReceipt(ComputerBuildParameters input, OneWireComputerStatus status)
    {
        try
        {
            return !input.ExpectedRequestId.HasValue || input.ExpectedRequestId == status.Build?.RequestId;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Cannot match a build receipt ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
