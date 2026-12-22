using System.Text.Json;
using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class CouncilLearningCandidateService
{
    internal const string WorkbookProposalEvaluator = "acorn.workbook.proposal-envelope";
    internal const string WorkbookCellsEvaluator = "acorn.workbook.typed-cells";
    internal const string WorkbookBalanceEvaluator = "acorn.workbook.balance-v1";

    /// <summary>Attributes structure and typed rows separately. A malformed envelope has no measurable cells.</summary>
    internal async Task ObserveWorkbookProposalAsync(MultiModelCouncilRequest request, MultiModelCouncilResult result,
        bool? cellsAccepted, CancellationToken token)
    {
        try
        {
            if (!Enabled || !request.SaveToMemory || !request.PrepareVerifiedWorkbook ||
                !string.IsNullOrEmpty(result.FailureCode) || string.IsNullOrWhiteSpace(result.FinalAnswer))
                return;

            if (WorkbookAuthor(result) is not { } author) return;
            await ObserveAsync(request, result, author, "StructuredResponse", WorkbookProposalEvaluator,
                cellsAccepted.HasValue, token).ConfigureAwait(false);
            if (cellsAccepted.HasValue)
                await ObserveAsync(request, result, author, "StructuredResponse", WorkbookCellsEvaluator,
                    cellsAccepted.Value, token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.ObserveWorkbookProposalAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private MultiModelCouncilStep? WorkbookAuthor(MultiModelCouncilResult result)
    {
        try
        {
            var answer = result.FinalAnswer.Trim();
            var authors = result.Steps.Where(step => !step.IsInfrastructureFailure && !step.RepetitionWatchdogStopped &&
                string.IsNullOrWhiteSpace(step.Error) &&
                !string.IsNullOrWhiteSpace(step.ProviderModelName) &&
                string.Equals(step.VisibleContent.Trim(), answer, StringComparison.Ordinal)).Take(2).ToArray();
            return authors is [var author] ? author : null;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.WorkbookAuthor failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal Task ObserveWorkbookBalanceAsync(MultiModelCouncilRequest request, MultiModelCouncilResult result,
        string movementsSha256, bool matches, CancellationToken token)
    {
        try
        {
            if (!Enabled || !request.SaveToMemory || !request.PrepareVerifiedWorkbook || !string.IsNullOrEmpty(result.FailureCode)
                || string.IsNullOrWhiteSpace(result.FinalAnswer) || WorkbookAuthor(result) is not { } author)
                return Task.CompletedTask;
            return ObserveAsync(request, result, author, "StructuredResponse", WorkbookBalanceEvaluator, matches, token,
                relatedSource: movementsSha256);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.ObserveWorkbookBalanceAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task ObservePublisherEffectAsync(Guid runId, DeferredDeliveryDispatch dispatch, string evaluator,
        string targetIdentity, DateTime observed, CancellationToken token)
    {
        if (!Enabled || runId == Guid.Empty || dispatch.WorkItemId == Guid.Empty ||
            dispatch.CorrelationId == Guid.Empty || dispatch.RequestMessageId is not Guid messageId || messageId == Guid.Empty) return;
        try
        {
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var anchor = await db.CouncilLearningEvidence.FindAsync([Hash($"CouncilLearningRun/1/{runId:D}")], token).ConfigureAwait(false);
            if (anchor?.EvidenceKind != "RunConsent") return;
            var source = PublisherSource(dispatch, messageId, targetIdentity);
            var id = Hash($"CouncilLearningPublisher/1/{runId:D}/{evaluator}/{source}");
            if (await db.CouncilLearningEvidence.AnyAsync(item => item.Id == id, token).ConfigureAwait(false)) return;
            await PersistAsync(new CouncilLearningEvidence
            {
                Id = id, CandidateId = anchor.Id, RunId = runId, ChatRunId = anchor.ChatRunId, TeamKey = anchor.TeamKey,
                ProjectId = anchor.ProjectId, ProjectRevisionId = anchor.ProjectRevisionId, PromptSha256 = anchor.PromptSha256,
                EvidenceKind = "BusinessEffect", Evaluator = evaluator, EvaluatorRevision = "1", SourceSha256 = source,
                ObservedUtc = observed
            }, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or DbUpdateException)
        {
            logger.LogWarning("Cannot store receiver-verified publisher effect {Evaluator} for Council {RunId} ({ErrorType}).",
                evaluator, runId, ex.GetType().Name);
        }
    }

    internal async Task CompleteRunAsync(MultiModelCouncilRequest request, MultiModelCouncilResult result, CancellationToken token)
    {
        if (!Enabled || !request.SaveToMemory) return;
        try
        {
            foreach (var step in result.Steps.Where(item => !string.IsNullOrWhiteSpace(item.Error)))
                await ObserveAsync(request, result, step, "ExecutionAttempt",
                    step.IsInfrastructureFailure ? "council.infrastructure-unavailable" : "council.participant-incomplete",
                    null, token).ConfigureAwait(false);
            await BackfillAsync(result.RunId, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or DbUpdateException)
        {
            logger.LogWarning("Learning evidence reconciliation for Council {RunId} failed ({ErrorType}).", result.RunId, ex.GetType().Name);
            result.Warnings.Add("Stored learning sources still require reconciliation.");
        }
    }

    /// <summary>Remembers permission to correlate server-side outcomes. Historical transcripts carry no such proof.</summary>
    internal async Task RememberRunAsync(MultiModelCouncilRequest request, MultiModelCouncilResult result, CancellationToken token)
    {
        try
        {
            result.CaptureNativeLearning = request.SaveToMemory && Enabled && result.RunId != Guid.Empty;
            if (!result.CaptureNativeLearning) return;
            var id = Hash($"CouncilLearningRun/1/{result.RunId:D}");
            var receipt = new CouncilLearningEvidence
            {
                CandidateId = id, Id = id, RunId = result.RunId, ChatRunId = result.ChatRunId,
                ProjectId = result.ProjectId, ProjectRevisionId = result.ProjectRevisionId, TeamKey = result.CouncilTeamKey,
                EvidenceKind = "RunConsent", Evaluator = "council.ordinary-run", EvaluatorRevision = "1",
                ObservedUtc = result.StartedAtUtc,
                PromptSha256 = ComputePromptSha256(string.IsNullOrWhiteSpace(request.GoalText) ? request.Prompt : request.GoalText)
            };
            await PersistObservationAsync(receipt, result, token).ConfigureAwait(false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.RememberRunAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>Reconciles committed Council-linked records. Team-level events carry no model outcome or route.</summary>
    internal async Task<int> BackfillAsync(Guid? runId, CancellationToken token)
    {
        try
        {
            if (!Enabled) return 0;
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            var runs = db.CouncilLearningEvidence.AsNoTracking().Where(item => item.EvidenceKind == "RunConsent");
            if (runId.HasValue) runs = runs.Where(item => item.RunId == runId.Value);
            var anchors = await runs.ToDictionaryAsync(item => item.RunId, token).ConfigureAwait(false);
            if (anchors.Count == 0) return 0;
            var ids = anchors.Keys.ToArray();
            var prior = await db.CouncilLearningEvidence.AsNoTracking()
                .Where(item => ids.Contains(item.RunId) && item.RouteKey == "").Select(item => item.Id)
                .ToHashSetAsync(token).ConfigureAwait(false);
            var additions = 0;
            async Task RecordAsync(Guid run, Guid resourceId, string kind, string evaluator, string sourceHash,
                DateTime observed, Guid? project = null, Guid? revision = null, string related = "")
            {
                if (!Enabled) return;
                var id = Hash($"CouncilLearningRecord/1/{run:D}/{resourceId:D}/{evaluator}/{sourceHash}");
                if (!prior.Add(id)) return;
                var anchor = anchors[run];
                var receipt = new CouncilLearningEvidence
                {
                    Id = id, CandidateId = anchor.Id, RunId = run, ChatRunId = anchor.ChatRunId,
                    ProjectId = project ?? anchor.ProjectId, ProjectRevisionId = revision ?? anchor.ProjectRevisionId,
                    TeamKey = anchor.TeamKey, EvidenceKind = kind, Evaluator = evaluator, EvaluatorRevision = "1",
                    SourceSha256 = sourceHash, PromptSha256 = anchor.PromptSha256, ObservedUtc = observed, RelatedSourceSha256 = related
                };
                if (await PersistAsync(receipt, token).ConfigureAwait(false)) additions++;
            }

            var reviews = await db.CodeGenerationChangeReviews.AsNoTracking().Where(item =>
                    item.CouncilRunId.HasValue && ids.Contains(item.CouncilRunId.Value) && item.ApprovalConsumed &&
                    item.DecidedAtUtc.HasValue && item.ReviewHash != "")
                .Select(item => new { item.Id, Run = item.CouncilRunId!.Value, item.ReviewHash, item.Status,
                    item.ProjectId, item.ProjectRevisionId, item.DecidedAtUtc, item.CompletedAtUtc })
                .ToListAsync(token).ConfigureAwait(false);
            foreach (var review in reviews)
            {
                await RecordAsync(review.Run, review.Id, "ApprovedRevision", "codegen.approval-consumed",
                    review.ReviewHash, review.DecidedAtUtc!.Value, review.ProjectId, review.ProjectRevisionId).ConfigureAwait(false);
                if (review.CompletedAtUtc is not DateTime completed || review.Status is not
                    (CodeGenerationReviewStatuses.BuildPassed or CodeGenerationReviewStatuses.BuildFailed or
                    CodeGenerationReviewStatuses.BuildDisabled or CodeGenerationReviewStatuses.BuildNotAttempted)) continue;
                await RecordAsync(review.Run, review.Id, "CompilerResult", $"codegen.{review.Status}",
                    review.ReviewHash, completed, review.ProjectId, review.ProjectRevisionId).ConfigureAwait(false);
                if (review.Status != CodeGenerationReviewStatuses.BuildPassed) continue;
                var failures = reviews.Where(other => other.Run == review.Run && other.Status == CodeGenerationReviewStatuses.BuildFailed &&
                    other.ProjectId == review.ProjectId && other.ProjectRevisionId == review.ProjectRevisionId &&
                    other.CompletedAtUtc <= review.DecidedAtUtc).ToList();
                if (failures.Count == 0) continue;
                var payload = await db.CodeGenerationChangeReviews.AsNoTracking().Where(item => item.Id == review.Id)
                    .Select(item => item.PayloadJson).SingleAsync(token).ConfigureAwait(false);
                try
                {
                    var previous = JsonSerializer.Deserialize<CodeGenerationReviewPayload>(payload, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.DraftRepairReviewId;
                    var repaired = failures.SingleOrDefault(other => other.Id == previous);
                    if (repaired is not null)
                        await RecordAsync(review.Run, review.Id, "ConfirmedRepair", "codegen.failed-build-repaired",
                            review.ReviewHash, completed, review.ProjectId, review.ProjectRevisionId, repaired.ReviewHash).ConfigureAwait(false);
                }
                catch (JsonException) { logger.LogWarning("Cannot correlate repair parent for source review {ReviewId}.", review.Id); }
            }
            var contributions = await db.HumanCouncilContributions.AsNoTracking().Where(item => ids.Contains(item.CouncilRunId) &&
                item.InjectedAtUtc.HasValue).Select(item => new { item.Id, item.CouncilRunId, item.Content, item.InjectedAtUtc })
                .ToListAsync(token).ConfigureAwait(false);
            foreach (var contribution in contributions)
                await RecordAsync(contribution.CouncilRunId, contribution.Id, "HumanFeedback", "council.human-contribution",
                    Hash(contribution.Content), contribution.InjectedAtUtc!.Value).ConfigureAwait(false);
            var responses = await db.HumanCollaborationRequests.AsNoTracking().Where(item => item.CouncilRunId.HasValue &&
                ids.Contains(item.CouncilRunId.Value) && !item.IsSensitive && item.DecisionByProfileId.HasValue &&
                item.DecidedAtUtc.HasValue && item.UserResponse != "").Select(item => new { item.Id, Run = item.CouncilRunId!.Value,
                    item.DecidedAtUtc, item.UserResponse, item.DecisionVersion }).ToListAsync(token).ConfigureAwait(false);
            foreach (var response in responses)
                await RecordAsync(response.Run, response.Id, "HumanFeedback", "council.human-response",
                    Hash(JsonSerializer.Serialize(new { response.UserResponse, response.DecisionVersion })),
                    response.DecidedAtUtc!.Value).ConfigureAwait(false);
            var invocations = await db.DeferredDxAiInvocations.AsNoTracking().Where(item => item.CouncilRunId.HasValue &&
                ids.Contains(item.CouncilRunId.Value) && item.CompletedAtUtc.HasValue && item.AttemptCount > 0)
                .Select(item => new { item.Id, Run = item.CouncilRunId!.Value, item.FunctionName, item.ResultStatus,
                    item.AttemptCount, item.CompletedAtUtc, item.ConfirmationSummaryHash }).ToListAsync(token).ConfigureAwait(false);
            foreach (var invocation in invocations)
                await RecordAsync(invocation.Run, invocation.Id, "ToolExecution", "dx.deferred-completion",
                    Hash(JsonSerializer.Serialize(new { invocation.FunctionName, invocation.ResultStatus, invocation.AttemptCount,
                        invocation.ConfirmationSummaryHash })), invocation.CompletedAtUtc!.Value).ConfigureAwait(false);
            return additions;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("CouncilLearningCandidateService.BackfillAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
