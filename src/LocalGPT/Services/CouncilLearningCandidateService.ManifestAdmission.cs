using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

public sealed partial class CouncilLearningCandidateService
{
    /// <summary>Revision 1 measures whether the architect's proposal starts a durable source draft.</summary>
    internal const string ManifestAdmissionEvaluator = "council.source-manifest.admission";

    /// <summary>Correlates the registered begin invocation with its independent database readback.</summary>
    internal async Task<bool> ObserveManifestAdmissionAsync(MultiModelCouncilRequest request, MultiModelCouncilResult result,
        MultiModelCouncilStep step, DxAiFunctionInvocationResult invocation, CodeGenerationDraftProgress? progress,
        CancellationToken token)
    {
        try
        {
            bool? admitted = null;
            if (invocation.FunctionName == "codegen.review.create" && invocation.OperationId != Guid.Empty &&
                invocation.HandlerDispatched == true)
            {
                if (!invocation.Succeeded && invocation.Status == "InvalidParameters" && progress is null)
                    admitted = false;
                else if (invocation is { Succeeded: true, Value: CodeGenerationDraftWorkStatus { CreatedManifestSha256: { Length: 64 } hash } created } &&
                    progress is { IsDraft: true, ProjectId: not null, ProjectRevisionId: not null } &&
                    created.ReviewId == result.RunId && progress.ReviewId == created.ReviewId &&
                    created.ProjectId == progress.ProjectId && created.ProjectRevisionId == progress.ProjectRevisionId &&
                    hash.All(Uri.IsHexDigit) && string.Equals(hash, progress.ManifestSha256, StringComparison.OrdinalIgnoreCase))
                    admitted = true;
            }
            await ObserveAsync(request, result, step, "StructuredResponse", ManifestAdmissionEvaluator, admitted, token).ConfigureAwait(false);
            return admitted == true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.ObserveManifestAdmissionAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
