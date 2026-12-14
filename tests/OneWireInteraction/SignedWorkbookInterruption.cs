using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    // Rebuild this synthetic request from known test values. Store only digests of the interrupted write.
    private async Task<(HumanCollaborationRequest Card, DxAiFunctionInvocationRequest Request)> InspectMissingActionAsync(
        IServiceProvider source, SignedReview binding, bool declined, CancellationToken token)
    {
        var order = binding.Order;
        var goals = source.GetRequiredService<IGoalExecutionService>();
        await using var db = await source.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>().CreateDbContextAsync(token);
        var (stored, card, _) = await ReadReviewAsync(source, db, binding, declined, token);
        await ReviewQueuePresentation.VerifyAsync(source, card, declined ? null : ReviewQueuePresentation.Missing,
            token, declinedWithoutAction: declined);
        Require(binding.Action is null && !await db.DeferredDxAiInvocations.AnyAsync(token),
            "interruption unexpectedly persisted an action");
        var observed = await (Task<List<GoalExecutionEvidence>>)Call(goals, "ObserveApprovalGatedRequestsAsync",
            stored, binding.Run, token)!;
        var review = new GoalKeyaccountReview { Complete = true, NextObjective = "retry" };
        Call(goals, "ApplyApprovalGatedDeliveryRule", stored, review);
        Require(observed.Count == 0 && review.NeedsHumanReview && !review.Complete && review.NextObjective.Length == 0, "an unqueued card allowed completion or retry");

        using var context = JsonDocument.Parse(stored.ExternalProjectContextJson);
        var request = new DxAiFunctionInvocationRequest
        {
            OperationId = order.Goal, RequestedBy = "ACORN verified workbook handoff",
            Parameters = JsonSerializer.SerializeToElement(new
            {
                peerId = stored.RequestingPeerId, capabilityKey = Capability,
                payload = new
                {
                    kind = "spreadsheet", title = "Order control", sessionId = order.Session,
                    page = context.RootElement.GetProperty("Page").GetInt32(),
                    workbook = new { sheetName = "Inventory & costs", rows = JsonSerializer.Deserialize<JsonElement>(OrderedRows) }
                }
            })
        };
        Require(DigestOrder(request.Parameters.GetRawText()) == binding.ParametersHash, "delayed parameters changed");
        return (card, request);
    }

    private async Task DeliverLateQueueAsync(IServiceProvider source, SignedReview binding, CancellationToken token)
    {
        var (pending, _) = await InspectMissingActionAsync(source, binding, false, token);
        await new CouncilPlanningOutcome().DeclineTwiceAsync(source, pending);
        var (declined, request) = await InspectMissingActionAsync(source, binding, true, token);
        await source.GetRequiredService<IDeferredDxAiInvocationService>().QueueAsync(Broker, request, declined.Id,
            declined.CorrelationId, binding.Run, token);
        var (saved, action, _) = await VerifyReviewAsync(source, binding, true, token);
        Require(saved.DecidedAtUtc == declined.DecidedAtUtc && action.CompletedAtUtc >= saved.DecidedAtUtc,
            "the first late queue write replaced the decision or did not close the action");
        Console.WriteLine("PASS first deferred write after restart and decline, closed without a dispatch.");
    }
}
