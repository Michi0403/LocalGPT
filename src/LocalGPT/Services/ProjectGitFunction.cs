using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services;

/// <summary>Expose only reviewed, project-bound Git operations to the active maintenance Council.</summary>
/// <param name="maintenance">Shared Git and project scan service.</param>
/// <param name="tools">Owner's validated local toolchain.</param>
/// <param name="context">Supplies project scope and the human decision.</param>
/// <param name="vocabulary">Resolves local authority types.</param>
/// <param name="json">Typed function contract.</param>
/// <param name="logger">Reports failure kinds without repository details.</param>
public sealed class ProjectGitFunction(IProjectMaintenanceService maintenance, IToolchainEnvironmentService tools,
    IAmbientLocalGptContext context, ILocalGptVocabularyService vocabulary, IDxAiFunctionJsonService json,
    ILogger<ProjectGitFunction> logger) : IDxAiFunctionHandler
{
    /// <summary>Git reads and writes are never invoked automatically by a model.</summary>
    public DxaichatFunctionInfo Descriptor { get; } = new(
        "project.git", "POST", "/api/dxai/functions/project.git/invoke",
        "Inspect a registered Git branch or review one change on this computer.",
        "Select projectId and revisionId or use the active project revision. Inspect status first. For fetch, fastForward, stage, staged, commit or push include head. For fastForward include the exact target from origin. Stage one scanned file. Inspect staged before commit with tree and a short subject. Push publishes the exact clean HEAD to its branch on origin.",
        "Each call requires local approval. Remote operations require local project permission. Fast-forward updates the checkout and scans it. Commit and push are separate decisions.",
        IsReadOnly: false, AvailableToAi: true, RequiresHumanConfirmation: true, SupportsDirectInvocation: true,
        SupportsAutomaticInvocation: false, SupportsDeferredApprovalRequest: true, ApprovalRequiredBeforeCompletion: true, Source: "DIHandler",
        ParameterSchemaJson: """
        {"type":"object","additionalProperties":false,"required":["action"],"properties":{
          "action":{"type":"string","enum":["status","branches","tags","log","diff","origin","fetch","fastForward","stage","staged","commit","push"]},
          "projectId":{"type":"string","format":"uuid"},"revisionId":{"type":"string","format":"uuid"},
          "head":{"type":"string"},"target":{"type":"string"},"file":{"type":"string","maxLength":512},
          "tree":{"type":"string"},"subject":{"type":"string","maxLength":120}}}
        """);

    /// <inheritdoc />
    public async Task<DxAiFunctionInvocationResult> InvokeAsync(DxAiFunctionInvocationRequest request, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!request.UserConfirmed || request.PreviewOnly || request.AutomaticInvocation ||
                !context.Current.HasHumanApproval(vocabulary.Get()))
                return json.InvalidParameters("Approve this Git operation on the project computer.");
            var bound = json.Bind<ProjectGitRequest>(request.Parameters);
            if (!bound.Succeeded) return json.InvalidParameters(bound.Error);
            var input = bound.Value;
            var identity = context.Current.ExecutionIdentity;
            input.ProjectId ??= identity?.ProjectId;
            input.RevisionId ??= identity?.ProjectRevisionId;
            if (identity?.ProjectId is Guid p && input.ProjectId != p || identity?.ProjectRevisionId is Guid r && input.RevisionId != r)
                return json.InvalidParameters("Select the active project and revision.");
            var git = tools.PreviewPath("git").First ?? throw new InvalidOperationException();
            return json.Success(await maintenance.RunGitAsync(input, git, request.UserConfirmed, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Project Git action unavailable ({Type}).", ex.GetType().Name);
            return json.InvalidParameters("Inspect the branch and staged changes before retrying. Check local permissions, the upstream and exact Git IDs.");
        }
    }
}
