using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Lets a receiving Council review pending work using only the builder's configured project commands.</summary>
/// <param name="builds">Runs the same verification as the project editor.</param>
/// <param name="context">Supplies the registry's human approval scope.</param>
/// <param name="vocabulary">Resolves local authority kinds.</param>
/// <param name="json">Binds typed parameters and returns bounded results.</param>
/// <param name="logger">Reports failure kinds without names, paths, or commands.</param>
public sealed class OneWireComputerBuildReviewFunction(ComputerBuildService builds, IAmbientLocalGptContext context,
    ILocalGptVocabularyService vocabulary, IDxAiFunctionJsonService json,
    ILogger<OneWireComputerBuildReviewFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>Each listing and each verification needs a separate local decision.</summary>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "onewire.computer.build.review", "POST", "/api/dxai/functions/onewire.computer.build.review/invoke",
        "Review incoming 1-Wire builds on this computer. Verify one build using its saved project workspace and share only its outcome.",
        "Use action pending first. For verify echo requestId, peerId and build exactly, plus local projectId and revisionId.",
        "Requires separate approval. Uses the locally saved preferred compiler and build arguments in Debug outside meetings. For a meeting verify the mode, target, optional Git fast-forward and handbook sharing. For explicit tests, review in Project maintenance.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {"type":"object","additionalProperties":false,"required":["action"],"properties":{
          "action":{"type":"string","enum":["pending","verify"]},
          "projectId":{"type":"string","format":"uuid"},"revisionId":{"type":"string","format":"uuid"},
          "requestId":{"type":"string","format":"uuid"},"peerId":{"type":"string","pattern":"^localgpt-host-[0-9A-Fa-f]{64}$"},
          "build":{"type":"object","additionalProperties":false,"required":["project","branch","commit","includeTests"],
            "properties":{"project":{"type":"string","maxLength":100},"branch":{"type":"string","maxLength":160},
              "commit":{"type":"string","pattern":"^([0-9a-fA-F]{40}|[0-9a-fA-F]{64})$"},"includeTests":{"type":"boolean"},
              "work":{"type":["object","null"],"additionalProperties":false,"required":["meetingId","target","mode","fromCommit","fastForward"],
                "properties":{"meetingId":{"type":"string","format":"uuid"},"target":{"type":"string"},"mode":{"enum":["test","release"]},
                  "fromCommit":{"type":"string"},"fastForward":{"type":"boolean"},"refreshScan":{"type":"boolean"},"handbookSha256":{"type":["string","null"]}}}}}}}
        """);

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!request.UserConfirmed || request.PreviewOnly || request.AutomaticInvocation ||
                !context.Current.HasHumanApproval(vocabulary.Get()))
                return json.InvalidParameters("Approve this review in the receiving LocalGPT inbox.");
            var bound = json.Bind<ComputerBuildReviewParameters>(request.Parameters);
            if (!bound.Succeeded) return json.InvalidParameters(bound.Error);
            var input = bound.Value;
            var items = await builds.GetPendingAsync(cancellationToken).ConfigureAwait(false);
            if (input is { Action: "pending", ProjectId: null, RevisionId: null, RequestId: null, PeerId: null, Build: null })
                return json.Success(items.Select(r => new { RequestId = r.Id, r.PeerId, r.Build, r.Expires }).ToArray());
            if (input.Action != "verify" || input.ProjectId is not Guid project || project == Guid.Empty ||
                input.RevisionId is not Guid revision || revision == Guid.Empty ||
                input.Build is not { Valid: true, IncludeTests: false })
                return json.InvalidParameters("Choose one local revision. Requests requiring test arguments must use Project maintenance.");
            var identity = context.Current.ExecutionIdentity;
            if (identity?.ProjectId is Guid p && p != project || identity?.ProjectRevisionId is Guid v && v != revision)
                return json.InvalidParameters("Use the Council's selected project and revision.");
            var item = items.SingleOrDefault(r => r.Id == input.RequestId && r.PeerId == input.PeerId && r.Build == input.Build);
            if (item == null) return json.InvalidParameters("Refresh pending builds and review the exact request.");
            var local = new RunProjectBuildVerificationRequest { RevisionId = revision, UserConfirmed = request.UserConfirmed };
            var receipt = await builds.RunApprovedAsync(item, project, local, cancellationToken).ConfigureAwait(false);
            return receipt == null ? json.InvalidParameters("Request expired or already claimed.") : json.Success(receipt, receipt.State);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Local review could not complete ({Type}).", ex.GetType().Name);
            return json.InvalidParameters("Check the registered project, workspace, compiler, file scan and checkout before requesting another build.");
        }
    }
}
