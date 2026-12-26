using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.Benchmarking;
using LocalGPT.Services.OneWire;

namespace LocalGPT.Services;

/// <summary>Reconciles chat file delivery with the requested goal.</summary>
public sealed partial class GoalExecutionService
{
    private async Task RefreshChatFilesAsync(GoalExecutionCheckpoint goal, CancellationToken token)
    {
        try
        {
            if (goal.DeliveryConversationId is not Guid conversation || goal.ChatOutputs.Count == 0) return;
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var delivery = scope.ServiceProvider.GetRequiredService<ChatDeliveryService>();
            var evidence = goal.Receipts.SelectMany(r => r.Evidence).ToArray();
            var links = evidence.Where(e => e.Kind == "CouncilArtifact" && e.Succeeded)
                .Select(e => e.Source).Where(delivery.IsAvailable).ToHashSet(StringComparer.Ordinal);
            foreach (var run in goal.Receipts.Select(r => r.CouncilRunId).Distinct())
            {
                if (run == Guid.Empty) continue;
                var approvals = await deferredInvocations.GetForRunAsync(run, token).ConfigureAwait(false);
                if (!approvals.Any(a => a.FunctionName.StartsWith("localai.", StringComparison.Ordinal))) continue;
                var media = scope.ServiceProvider.GetRequiredService<MediaRunService>();
                for (var skip = 0; ; skip += 21)
                {
                    var page = await media.HistoryAsync(conversation, skip, token, run).ConfigureAwait(false);
                    foreach (var job in page.Where(item => item.Council == run && item.Conversation == conversation))
                    {
                        foreach (var link in (job.Frames ?? []).Append(job.Preview).Append(job.Publication))
                            if (link != null && delivery.IsAvailable(link)) links.Add(link);
                    }
                    if (page.Count < 21) break;
                }
            }
            foreach (var file in goal.ChatOutputs)
            {
                file.DownloadUrl = "";
                if (file.OperationId == Guid.Empty && delivery.Documents.Contains(file.Kind))
                {
                    foreach (var run in goal.Receipts.Select(r => r.CouncilRunId).Distinct())
                    {
                        var requirements = wirePeers.GetPeers().Select(peer => new GoalDeliveryRequirement(
                            ChatDeliveryService.Capability, peer.PeerId, file.Kind, "kind",
                            [ChatDeliveryService.Broker, "publisher.document.create.request"])).ToArray();
                        var observations = await deferredInvocations.GetForRunDeliveryAsync(run, requirements, token).ConfigureAwait(false);
                        if (observations.Count == 0) continue;
                        file.RunId = run;
                        file.Status = "A document order exists. Check both approval inboxes before requesting a new file.";
                        if (observations.Count == 1 && observations[0].Dispatch is { } dispatch)
                        {
                            file.Dispatch = dispatch;
                            file.PeerId = scope.ServiceProvider.GetRequiredService<IOneWireWorkSpooler>().Get(dispatch.WorkItemId)?.Request.TargetPeerId ?? "";
                        }
                        break;
                    }
                }
                if (delivery.Returned(file, conversation) is { } returned)
                    file.DownloadUrl = $"/api/onewire/work/{returned.Id:D}/document";
                else if (delivery.Order(file, conversation) is { } order)
                    file.Status = delivery.Progress(order);
                else if (file.OperationId == Guid.Empty && file.Dispatch == null && file.RunId == Guid.Empty)
                    file.DownloadUrl = links.FirstOrDefault(link => delivery.Matches(file.Kind, link)) ?? "";
                if (file.DownloadUrl.Length > 0) file.Status = "Verified download";
                else if (file.Status == "Verified download") file.Status = "Previously returned file unavailable. Check the original work before retrying.";
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.RefreshChatFilesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<GoalExecutionCheckpoint?> ReconcileChatFilesAsync(Guid id, CancellationToken token)
    {
        try
        {
            using var lease = await ledger.AcquireAsync(id, token).ConfigureAwait(false);
            var goal = await ledger.LoadAsync(id, token).ConfigureAwait(false);
            if (goal is not { AwaitingChatFiles: true, State: GoalExecutionState.NeedsVerification } || goal.ChatOutputs.Count == 0)
                return goal;
            var before = goal.ChatOutputs.Select(file => file.DownloadUrl).ToArray();
            await RefreshChatFilesAsync(goal, token).ConfigureAwait(false);
            if (goal.ChatOutputs.All(file => file.DownloadUrl.Length > 0) && !MissingCount(goal) &&
                goal.Steps.All(s => goal.Receipts.Any(r => r.StepKey == s.Key && r.State == GoalExecutionState.Completed)))
            {
                goal.AwaitingChatFiles = false;
                goal.State = GoalExecutionState.Completed;
                goal.KeyaccountPendingObjective = "";
            }
            if (!goal.AwaitingChatFiles || !before.SequenceEqual(goal.ChatOutputs.Select(file => file.DownloadUrl)))
                await ledger.SaveAsync(goal, token).ConfigureAwait(false);
            return goal;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ReconcileChatFilesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool MissingCount(GoalExecutionCheckpoint goal)
    {
        try
        {
            return goal.KeyaccountExpectedArtifacts > goal.Receipts.SelectMany(r => r.Evidence)
            .Where(item => item.Kind == "CouncilArtifact" && item.Succeeded).Select(item => item.Source)
            .Concat(goal.ChatOutputs.Select(file => file.DownloadUrl).Where(url => url.Length > 0))
            .Distinct(StringComparer.Ordinal).Count();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.MissingCount failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<bool> ReviewDownloadsAsync(GoalExecutionRequest request, GoalExecutionCheckpoint goal,
        GoalExecutionStepReceipt receipt, MultiModelCouncilResult result, GoalKeyaccountReview review, CancellationToken token)
    {
        try
        {
            await RefreshChatFilesAsync(goal, token).ConfigureAwait(false);
            var missing = goal.ChatOutputs.Where(item => item.DownloadUrl.Length == 0).ToArray();
            if (missing.Length == 0 && !MissingCount(goal)) return false;
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var delivery = scope.ServiceProvider.GetRequiredService<ChatDeliveryService>();
            var publishers = delivery.Publishers();
            var requests = new List<DeferredDxAiInvocationSummary>();
            foreach (var run in goal.Receipts.Select(r => r.CouncilRunId).Distinct())
                requests.AddRange(await deferredInvocations.GetForRunAsync(run, token).ConfigureAwait(false));

            // Only a selection made in Chat may propose documents automatically. Inferred formats open
            // an editable review card instead. Existing requests and interrupted writes are never replayed.
            var draft = delivery.Draft(result.FinalAnswer ?? "");
            var explicitSelection = request.CouncilRequest.ChatFileFormats.Length > 0;
            var pending = requests.Count > 0 || missing.Any(file => file.OperationId != Guid.Empty || file.RunId != Guid.Empty || file.Dispatch != null);
            var canPropose = !pending && explicitSelection && publishers.Length == 1 &&
                !string.IsNullOrWhiteSpace(draft.Body) && goal.DeliveryConversationId.HasValue;
            foreach (var file in missing.Where(file => delivery.Documents.Contains(file.Kind)))
            {
                if (file.OperationId != Guid.Empty || file.RunId != Guid.Empty || file.Dispatch != null) continue;
                file.Status = pending ? "Check existing approvals and returned files before requesting another copy."
                    : publishers.Length == 0 ? "Capability missing. Connect PublisherStudio with document creation enabled."
                    : publishers.Length > 1 ? "Select the receiving PublisherStudio in the delivery card."
                    : "Review the finished text below and request delivery.";
                if (!canPropose) continue;
                var open = delivery.Targets(publishers[0], goal.DeliveryConversationId!.Value);
                if (open != null && open.Length != 1)
                {
                    file.Status = "Choose the destination publication in the delivery card.";
                    continue;
                }
                System.Text.Json.JsonElement? worksheet = null;
                if (file.Kind == "spreadsheet" && request.CouncilRequest.RequestsScheduledWorkbook)
                {
                    var policy = scope.ServiceProvider.GetRequiredService<AcornWorkbookPolicy>();
                    if (!policy.TryPrepareChatWorkbook(goal.GoalText, result, out var cells))
                    {
                        file.Status = "The Council returned no valid workbook cells. Check the column names and data, then try again. No order was sent.";
                        continue;
                    }
                    worksheet = cells;
                }
                file.PeerId = publishers[0];
                file.RunId = result.RunId;
                file.OperationId = Guid.NewGuid();
                file.Status = "Checking the approval inbox. Do not repeat this order.";
                await ledger.SaveAsync(goal, token).ConfigureAwait(false);
                file.Status = await delivery.ProposeAsync(file, goal.DeliveryConversationId!.Value,
                    worksheet?.GetProperty("sheetName").GetString() ?? draft.Title, draft.Body, token, open?.Single(), workbook: worksheet)
                    .ConfigureAwait(false);
                pending = true;
            }

            review.Complete = false;
            var targets = missing.Length == 0 ? $"{goal.KeyaccountExpectedArtifacts} distinct files" :
                string.Join(", ", missing.Select(file => file.Kind.ToUpperInvariant()));
            review.Reason = $"Delivery incomplete. Required downloads still missing: {targets}. " +
                string.Join(" ", missing.Select(file => file.Status).Distinct());
            review.NeedsHumanReview = true;
            review.NextObjective = "";
            if (pending)
            {
                goal.AwaitingChatFiles = goal.RequiredFunctions.Count == 0 && goal.RequiredCapabilities.Count == 0 &&
                    result.ChangeReview is null && !result.CoordinatedSourceWork && missing.Length > 0;
                return false;
            }

            var decision = await EscalateDeliveryAsync(goal, receipt, result, review.Reason, token).ConfigureAwait(false);
            if (decision is not null && !string.IsNullOrWhiteSpace(decision.Instruction))
                review.Reason += " Curator suggestion: " + decision.Instruction;
            var actionable = missing.All(file => !delivery.Documents.Contains(file.Kind));
            if (!actionable || receipt.ExternalEffectsPossible || result.ChangeReview != null ||
                decision is not { Type: "try_alternative" or "retry_with_guidance" } ||
                goal.KeyaccountContinuationsScheduled >= goal.KeyaccountContinuationLimit) return false;

            review.NeedsHumanReview = false;
            review.NextObjective = $"Delivery repair {goal.KeyaccountContinuationsScheduled + 1}. Produce only the missing outputs ({targets}). " +
                "Reuse completed work. Check available tools and runtime requirements first. Never repeat a prior write or bypass an approval. " +
                "Return the verified download receipts. Advisory diagnosis: " + decision.Instruction;
            return true;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("GoalExecutionService.ReviewDownloadsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<AiHelpRecoveryDecision?> EscalateDeliveryAsync(GoalExecutionCheckpoint goal,
        GoalExecutionStepReceipt receipt, MultiModelCouncilResult result, string reason, CancellationToken token)
    {
        try
        {
            return await aiHelpEscalator.ReportAttemptAsync(new AiHelpAttemptReport
            {
                TaskId = $"delivery:{goal.GoalId:N}", AttemptId = receipt.CouncilRunId,
                CouncilRunId = receipt.CouncilRunId, FailedModelSelectionKey = result.ModelSelections.LastOrDefault()?.SelectionKey,
                Task = goal.GoalText[..Math.Min(2000, goal.GoalText.Length)],
                Action = "Delivery steward verification", Status = "no_progress",
                Error = new AiHelpFailureEvidence { Code = "MissingDownload", Source = "validator",
                    Message = reason[..Math.Min(900, reason.Length)] }
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error)
        {
            logger.LogWarning("Delivery review unavailable for {GoalId} ({Type}).", goal.GoalId, error.GetType().Name);
            return null;
        }
    }
}
