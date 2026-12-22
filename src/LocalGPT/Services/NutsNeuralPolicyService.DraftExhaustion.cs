using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;

namespace LocalGPT.Services;

/// <summary>Identifies repeated drafts before requesting another attempt.</summary>
public sealed partial class NutsNeuralPolicyService
{
    // A source draft remains editable. Any later change to the stored revision invalidates this outcome.
    private string DraftDigest(CodeGenerationChangeReview review)
    {
        try
        {
            return ranker.Hash(new
    {
        review.Id, review.CouncilRunId, review.ProjectId, review.ProjectRevisionId, review.Status,
        review.PayloadJson, review.ReviewHash, review.BuildStatus, review.ApprovalConsumed,
        Created = review.CreatedAtUtc.Ticks, Updated = review.UpdatedAtUtc.Ticks,
        review.DecidedAtUtc, review.CompletedAtUtc
    });
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.DraftDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsExhaustedDraft? CheckDraftExhaustion(ExhaustedSourceDraft exhausted, CodeGenerationChangeReview review,
        NutsNeuralRecord draft, NutsPolicySelection choice, MultiModelCouncilRequest request, MultiModelCouncilResult result, DateTime end)
    {
        try
        {
            var binding = Read<NutsDraftProjectBinding>(draft);
            if (binding.CouncilRunId != result.RunId || binding.ExperimentId != choice.TrialId ||
                binding.OriginProjectId != request.ProjectId || binding.OriginRevisionId != request.ProjectRevisionId ||
                binding.OutputProjectId != result.ProjectId || binding.OutputRevisionId != result.ProjectRevisionId ||
                choice.Selected is not [var route] || route != exhausted.Route ||
                review.Id != result.RunId || review.CouncilRunId != result.RunId || review.Status != "SourceDraft" ||
                review.ProjectId != result.ProjectId || review.ProjectRevisionId != result.ProjectRevisionId ||
                review.CreatedAtUtc < choice.StartedUtc.UtcDateTime || review.UpdatedAtUtc < review.CreatedAtUtc ||
                review.UpdatedAtUtc > end || review.DecidedAtUtc.HasValue || review.CompletedAtUtc.HasValue || review.ApprovalConsumed)
                return null;

            var plan = JsonSerializer.Deserialize<CreateCodeGenerationReviewRequest>(review.PayloadJson, JsonSerializerOptions.Web);
            if (plan is not { DraftWorkspaceMode: "ReviewedSourceDraft", DraftManifest.Count: 1, DraftAssignments.Count: > 0,
                    Files.Count: 0, DraftInspections.Count: 0, DraftAmendmentCount: 0, DraftRepairReviewId: null,
                    DraftRepairSources.Count: 0, DraftReopenAttemptOffsets.Count: 0 } ||
                plan.ProjectId != review.ProjectId || plan.ProjectRevisionId != review.ProjectRevisionId ||
                !plan.DraftManifest.TryGetValue(exhausted.Path, out var workOrder) || workOrder != exhausted.WorkOrder ||
                plan.DraftAssignments.Count != exhausted.Rejections.Length) return null;
            var seen = new HashSet<Guid>();
            var attempts = 0;
            for (var index = 0; index < plan.DraftAssignments.Count; index++)
            {
                var file = plan.DraftAssignments[index];
                var live = exhausted.Rejections[index];
                if (file == null || file.Id == Guid.Empty || !seen.Add(file.Id) || file.DraftId != review.Id ||
                    file.Attempt != index + 1 || file.RelativePath != exhausted.Path || file.ModelName != route.RouteKey ||
                    file.GuestRunId.HasValue || !string.IsNullOrEmpty(file.Sha256) || string.IsNullOrWhiteSpace(file.Diagnostic) ||
                    live.Assignment.FencedResponseValid != false || ranker.Hash(file) != ranker.Hash(live.Assignment) ||
                    !ranker.IsDigest(live.InputSha256) || live.FirstFailureSha256 != null && !ranker.IsDigest(live.FirstFailureSha256))
                    return null;
                attempts += live.FirstFailureSha256 == null ? 1 : 2;
            }
            // Persist only digests and effort. The draft already owns work orders, diagnostics and assignment metadata.
            return new(JournalDigest(draft), DraftDigest(review), ranker.Hash(exhausted), seen.Count, attempts);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.CheckDraftExhaustion failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool ValidTerminalSource(LocalGptMemoryDbContext db, NutsTrialSpecification spec, NutsCouncilTerminal stop,
        IReadOnlyDictionary<string, NutsNeuralRecord> journal, Dictionary<Guid, string?> sources, long input, long closed)
    {
        try
        {
            var run = stop.CouncilRunId;
            var key = "draft-project:" + run;
            if (stop.Draft == null)
                return stop.Failure != SourcePlanningFailure.AuthorExhausted && !sources.ContainsKey(run) && !journal.ContainsKey(key);
            var draft = stop.Draft;
            return spec.Comparison == GuestStrategiesV3 && stop.Failure == SourcePlanningFailure.AuthorExhausted &&
                draft.Assignments > 0 && draft.Assignments == spec.StrategyAuthorAssignments &&
                draft.AuthorAttempts >= draft.Assignments && draft.AuthorAttempts <= 2L * draft.Assignments &&
                ranker.IsDigest(draft.AttemptsSha256) && ranker.IsDigest(draft.ReviewSha256) &&
                sources.TryGetValue(run, out var current) && current == draft.ReviewSha256 &&
                journal.TryGetValue(key, out var binding) && binding.Kind == "draft-project" &&
                binding.Sequence > input && binding.Sequence < closed && Issued(db, binding, journal) &&
                JournalDigest(binding) == draft.BindingSha256;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ValidTerminalSource failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
