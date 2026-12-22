using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class NutsNeuralPolicyService
{
    /// <summary>Seals the coordinator's last completed assignment at the normal Council terminal transition.</summary>
    internal void ObserveTerminalDraftSource(MultiModelCouncilRequest request, MultiModelCouncilResult result, string team)
    {
        try
        {
            if (!learning.Enabled || !request.IncludeMemory || !request.SaveToMemory || !result.CoordinatedSourceWork ||
                result.RouteNeutralRoles.Count == 0 || !result.Steps.Any(x => x.CommittedFileAssignmentId.HasValue)) return;

            var keys = result.RouteNeutralRoles.Select(role => $"selection:{result.RunId}:{ScopeKey(team, role, request.ProjectId, request.ProjectRevisionId)}").ToArray();
            using var db = database.CreateDbContext();
            using var transaction = db.Database.BeginTransaction();
            var terminalKey = "terminal-source:" + result.RunId;
            if (db.NutsNeuralRecords.Any(x => x.Key == terminalKey)) return;
            var selections = db.NutsNeuralRecords.AsNoTracking().Where(x => keys.Contains(x.Key)).ToArray()
                .Select(x => (x.Scope, Choice: Read<NutsPolicySelection>(x))).Where(x => x.Choice.GuestExperimentId.HasValue).ToArray();
            if (selections is not [(var scope, var choice)] || ResolveGuestContract(db, scope, choice) is not { SourceSelection: TerminalDraftSource } contract)
                return;

            var origin = contract.Scope;
            var draftRecord = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Scope == scope && x.Key == "draft-project:" + result.RunId);
            var binding = draftRecord == null ? null : Read<NutsDraftProjectBinding>(draftRecord);
            if (binding != null && (binding.ExperimentId != choice.GuestExperimentId || binding.CouncilRunId != result.RunId ||
                binding.OriginProjectId != origin.ProjectId || binding.OriginRevisionId != origin.ProjectRevisionId)) return;
            var outputProject = binding?.OutputProjectId ?? origin.ProjectId;
            var outputRevision = binding?.OutputRevisionId ?? origin.ProjectRevisionId;
            if (outputProject is not Guid project || outputRevision is not Guid revision) return;

            var review = db.CodeGenerationChangeReviews.AsNoTracking().SingleOrDefault(x => x.Id == result.RunId && x.CouncilRunId == result.RunId &&
                x.ProjectId == project && x.ProjectRevisionId == revision);
            if (review is null || ReadTerminalAssignment(review) is not { } assignment ||
                result.Steps.Where(x => x.CommittedFileAssignmentId == assignment.Id).ToArray() is not [var authored]) return;
            if (CommittedSources(db, choice, origin, project, revision).Where(x => x.Round == authored.Round).ToArray() is not [var commit] ||
                !EqualDigest(commit.PromptSha256, choice.PromptSha256) || !EqualDigest(commit.RelatedSourceSha256, assignment.Sha256) ||
                !ranker.IsDigest(commit.ExecutionConditionsSha256)) return;

            Append(db, terminalKey, scope, "terminal-source", new NutsTerminalSource(review.Id, project, revision,
                assignment.RelativePath, assignment.Id, commit.Id, assignment.Sha256, assignment.Archived, DateTimeOffset.UtcNow));
            db.SaveChanges();
            transaction.Commit();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ObserveTerminalDraftSource failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private IQueryable<CouncilLearningEvidence> CommittedSources(LocalGptMemoryDbContext db, NutsPolicySelection selection,
        NutsPolicyScope scope, Guid? projectId, Guid? revisionId)
    {
        try
        {
            var route = selection.Selected.Single();
            return db.CouncilLearningEvidence.AsNoTracking().Where(x => x.RunId == selection.RunId &&
                x.EvidenceKind == "CommittedSource" && x.Evaluator == "council.source.commit" && x.EvaluatorRevision == "1" &&
                x.TeamKey == scope.TeamKey && x.Role == scope.Role && x.ProjectId == projectId && x.ProjectRevisionId == revisionId &&
                x.RouteKey == route.RouteKey && x.RelatedRouteKey == route.RouteKey && x.ModelRevision == route.ModelRevision);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.CommittedSources failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsTerminalSource? ReadTerminalDraftSource(LocalGptMemoryDbContext db, string scope, Guid run)
    {
        try
        {
            var row = db.NutsNeuralRecords.AsNoTracking().SingleOrDefault(x => x.Scope == scope && x.Key == "terminal-source:" + run);
            return row == null ? null : Read<NutsTerminalSource>(row);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ReadTerminalDraftSource failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private sealed record TerminalAssignment(Guid Id, string RelativePath, string Sha256, bool Archived);

    private TerminalAssignment? ReadTerminalAssignment(CodeGenerationChangeReview review)
    {
        try
        {
            // The draft and its promoted review share these persisted fields. A promoted review contains only retained files.
            var plan = JsonSerializer.Deserialize<CreateCodeGenerationReviewRequest>(review.PayloadJson, JsonSerializerOptions.Web);
            if (plan?.DraftWorkspaceMode != "ReviewedSourceDraft" || plan.DraftManifest is not { Count: 1 }) return null;
            var path = plan.DraftManifest.Keys.Single();
            // An unsuccessful repair leaves the last committed source in the archive and has no source digest.
            var assignment = plan.DraftAssignments.LastOrDefault(x => !string.IsNullOrEmpty(x.Sha256) &&
                string.Equals(x.RelativePath, path, StringComparison.OrdinalIgnoreCase));
            if (assignment is null || assignment.DraftId != review.Id || !ranker.IsDigest(assignment.Sha256)) return null;

            var retained = plan.Files.SingleOrDefault(x => string.Equals(x.RelativePath, path, StringComparison.OrdinalIgnoreCase));
            var source = retained?.Content ?? plan.DraftRepairSources.GetValueOrDefault(path);
            if (string.IsNullOrEmpty(source) || !EqualDigest(assignment.Sha256, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))))
                return null;
            return new(assignment.Id, path, assignment.Sha256, retained is null);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ReadTerminalAssignment failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
