using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Offers an exact build to a paired computer or retrieves the last receipt with a separate user decision.</summary>
/// <param name="checks">Uses the same scoped HTTPS connection and computer trust as the security page.</param>
/// <param name="json">Binds and reports the typed Council action.</param>
/// <param name="logger">Reports outcome categories without project or network identifiers.</param>
public sealed class OneWireComputerBuildFunction(OneWireComputerCheckService checks, IDxAiFunctionJsonService json,
    ILogger<OneWireComputerBuildFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>Requires approval even for a status refresh because it contacts another computer.</summary>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "onewire.computer.build", "POST", "/api/dxai/functions/onewire.computer.build/invoke",
        "Ask a trusted LocalGPT to review a build at an exact Git commit, or read the latest receipt for this link.",
        "Provide peerId and private HTTPS origin. Omit build to check status. For a receipt provide expectedRequestId. Supply project, branch, commit and includeTests inside build to request review.",
        "Each network call needs approval. The receiving operator must approve local tools. Compare the returned request ID. Pending is not a successful build.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {"type":"object","additionalProperties":false,"required":["peerId","origin"],"properties":{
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
            if (!request.UserConfirmed || request.PreviewOnly || request.AutomaticInvocation)
                return json.InvalidParameters("Approve this computer request in LocalGPT before contacting the peer.");
            var binding = json.Bind<ComputerBuildParameters>(request.Parameters);
            if (!binding.Succeeded) return json.InvalidParameters(binding.Error);
            var input = binding.Value;
            if (input.ExpectedRequestId is Guid expected && (expected == Guid.Empty || input.Build != null))
                return json.InvalidParameters("Use a request ID only when reading a receipt.");
            if (input.Build is { Valid: false } || string.IsNullOrWhiteSpace(input.PeerId) || string.IsNullOrWhiteSpace(input.Origin))
                return json.InvalidParameters("Review the selected peer, HTTPS origin and exact Git coordinates.");
            var status = await checks.CheckAsync(input.PeerId, input.Origin, cancellationToken).ConfigureAwait(false);
            if (input.Build != null)
                status = await checks.CheckAsync(input.PeerId, input.Origin, cancellationToken,
                    ComputerReviewKind.Build, status.Instance, input.Build).ConfigureAwait(false);
            if (!MatchesReceipt(input, status))
                return json.InvalidParameters("No matching receipt. The outcome of this build is unknown.");
            return json.Success(status, input.Build == null ? "Checked" : "Requested");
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
