using System.Text.Json;
using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Relates a learning candidate to its workbook evidence.</summary>
public sealed partial class CouncilLearningCandidateService
{
    internal const string WorkbookReadbackEvaluator = "publisher.workbook.readback-v2";

    private string PublisherSource(DeferredDeliveryDispatch dispatch, Guid messageId, string targetIdentity)
    {
        try
        {
            return Hash(JsonSerializer.Serialize(new { dispatch.WorkItemId, dispatch.CorrelationId, messageId, targetIdentity }));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.PublisherSource failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task<WorkbookEffectBinding?> MatchWorkbookEffectAsync(GoalExecutionStepReceipt step, DeferredGoalDeliveryEvidence delivery,
        string approvedPayloadHash, string targetIdentity, string sourceHash, string? movementsHash,
        bool? balancesMatched, CancellationToken token)
    {
        try
        {
            if (delivery.Dispatch is not { RequestMessageId: Guid goalId } dispatch) return null;
            var runId = step.CouncilRunId;
            var request = delivery.Request;
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var parameters = await db.DeferredDxAiInvocations.AsNoTracking().Where(row =>
                    row.Id == request.DeferredInvocationId && row.CouncilRunId == runId && row.OperationId == goalId &&
                    row.ApprovalRequestId == request.ApprovalRequestId && row.ApprovalRequestId != Guid.Empty &&
                    row.FunctionName == request.FunctionName && row.Status == request.Status &&
                    row.ResultStatus == request.ResultStatus && row.UpdatedAtUtc == request.UpdatedAtUtc)
                .Select(row => row.ParametersJson).SingleOrDefaultAsync(token).ConfigureAwait(false);
            if (parameters is null) return null;
            using var invocation = JsonDocument.Parse(parameters);
            if (invocation.RootElement.ValueKind != JsonValueKind.Object ||
                invocation.RootElement.EnumerateObject().GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1) ||
                !invocation.RootElement.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object ||
                Hash(JsonSerializer.Serialize(payload)) != approvedPayloadHash)
                return null;

            var rows = await db.CouncilLearningEvidence.AsNoTracking().Where(e => e.RunId == runId &&
                (e.EvidenceKind == "RunConsent" || e.EvidenceKind == "BusinessEffect" ||
                 e.Evaluator == WorkbookProposalEvaluator || e.Evaluator == WorkbookCellsEvaluator ||
                 e.Evaluator == WorkbookBalanceEvaluator))
                .OrderBy(e => e.Id).Take(6).ToListAsync(token).ConfigureAwait(false);
            var consentId = Hash($"CouncilLearningRun/1/{runId:D}");
            if (rows.Count != (balancesMatched.HasValue ? 5 : 4) ||
                rows.Where(e => e.EvidenceKind == "RunConsent").ToArray() is not [var consent] ||
                consent.Id != consentId || consent.CandidateId != consentId || consent.Evaluator != "council.ordinary-run" ||
                consent.ProjectId != step.ProjectId || consent.ProjectRevisionId != step.ProjectRevisionId ||
                consent.Passed is not null || consent.PromptSha256.Length != 64 || !consent.PromptSha256.All(Uri.IsHexDigit) ||
                rows.Any(e => e.ChatRunId != consent.ChatRunId || e.ProjectId != consent.ProjectId ||
                    e.ProjectRevisionId != consent.ProjectRevisionId || e.TeamKey != consent.TeamKey ||
                    e.PromptSha256 != consent.PromptSha256 || e.EvaluatorRevision != "1"))
                return null;

            // A successful delivery belongs to the team. In particular it cannot override an incorrect original balance.
            var source = PublisherSource(dispatch, goalId, targetIdentity);
            var effectId = Hash($"CouncilLearningPublisher/1/{runId:D}/{WorkbookReadbackEvaluator}/{source}");
            if (rows.Where(e => e.EvidenceKind == "BusinessEffect").ToArray() is not [var effect] ||
                effect.Id != effectId || effect.CandidateId != consentId || effect.Evaluator != WorkbookReadbackEvaluator ||
                effect.SourceSha256 != source || effect.Passed is not null || effect.RouteKey != "" ||
                effect.ModelRevision != "" || effect.Role != "" || effect.RelatedRouteKey != "" || effect.RelatedSourceSha256 != "")
                return null;

            var author = rows.Where(e => e.EvidenceKind == "StructuredResponse").ToArray();
            if (author.Where(e => e.Evaluator == WorkbookProposalEvaluator).ToArray() is not [{ Passed: true } proposal] ||
                author.Where(e => e.Evaluator == WorkbookCellsEvaluator).ToArray() is not [{ Passed: true }] ||
                string.IsNullOrWhiteSpace(proposal.Role) || string.IsNullOrWhiteSpace(proposal.RouteKey) || string.IsNullOrWhiteSpace(proposal.ModelRevision) ||
                author.Any(e => e.SourceSha256 != sourceHash || e.RouteKey != proposal.RouteKey ||
                    e.Role != proposal.Role || e.ModelRevision != proposal.ModelRevision ||
                    e.Round != proposal.Round || e.Phase != proposal.Phase || e.CandidateId != ParticipantCandidateId(e) ||
                    e.RelatedRouteKey != "" || e.Evaluator != WorkbookBalanceEvaluator && e.RelatedSourceSha256 != ""))
                return null;
            if (balancesMatched.HasValue &&
                (author.Where(e => e.Evaluator == WorkbookBalanceEvaluator).ToArray() is not [var balance] ||
                 balance.Passed != balancesMatched || balance.RelatedSourceSha256 != movementsHash))
                return null;
            return new(effectId, proposal.TeamKey, proposal.Role, proposal.ProjectId, proposal.ProjectRevisionId,
                new(proposal.RouteKey, proposal.ModelRevision), proposal.PromptSha256, movementsHash);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.MatchWorkbookEffectAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
