using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class CouncilPlanningOutcome
{
    // One disposable, comment-only review. Reopen the host after each interrupted commit.
    private async Task VerifyApprovalHandoffAsync(IServiceProvider services, LocalGptMemoryDbContext db, string mode)
    {
        const string operation = "dxai.function.codegen.review.execute";
        const string title = "Handoff fixture";
        var first = mode == "--handoff-review";
        var previous = db.CodeGenerationChangeReviews.AsNoTracking().SingleOrDefault();
        if (first ? previous != null || db.HumanCollaborationRequests.Any() :
            previous is not { Status: CodeGenerationReviewStatuses.AwaitingUserDecision, ApprovalConsumed: false, Title: title })
            throw new InvalidDataException("A fresh test review or its exact continuation is required.");
        var decisionTest = mode is "--handoff-abort-action" or "--handoff-abort-feedback" or "--handoff-retry";
        if ((!decisionTest && db.DeferredDxAiInvocations.Any()) || db.NutsNeuralRecords.Any())
            throw new InvalidDataException("Unexpected existing actions or policy.");
        var vocabulary = services.GetRequiredService<ILocalGptVocabularyService>().Get();
        var run = previous?.Id ?? Guid.NewGuid();
        var registry = services.GetRequiredService<IDxAiFunctionRegistry>();
        var handlers = services.GetServices<IDxAiFunctionHandler>().ToList();
        if (handlers.Single(x => x.Descriptor.Name == "codegen.review.create").Descriptor is not
                { IsCoordinationOnly: true, SupportsAutomaticInvocation: true, RequiresHumanConfirmation: false } ||
            handlers.Single(x => x.Descriptor.Name == "codegen.review.execute").Descriptor is not
                { RequiresHumanConfirmation: true, SupportsDeferredApprovalRequest: true })
            throw new InvalidDataException("Unexpected review permission contract.");
        using var council = services.GetRequiredService<IAmbientLocalGptContext>().PushCouncil(run, 1, title);
        async Task Coordinate(object command)
        {
            var result = await registry.InvokeAsync("codegen.review.create", new()
            {
                AutomaticInvocation = true, ConversationId = run, RequestedBy = title,
                Parameters = JsonSerializer.SerializeToElement(command)
            });
            if (!result.Succeeded || result.HandlerDispatched != true)
                throw new InvalidDataException("Review coordination failed with " + result.Status);
        }
        Task Submit() => Coordinate(new { draftOperation = "submit" });
        var cards = db.HumanCollaborationRequests.AsNoTracking().Where(x => x.OperationKey == operation && x.CouncilRunId == run);
        if (first || mode == "--handoff-card")
        {
            if (cards.Any()) throw new InvalidDataException("The handoff already has a card.");
            if (first)
            {
                await Coordinate(new
                {
                    draftOperation = "begin", title, goal = title, draftWorkspaceMode = "ReviewedSourceDraft",
                    draftManifest = new Dictionary<string, string> { ["app.py"] = "Create the requested file." },
                    outputs = new[] { new { kind = "SourceFiles", relativeDirectory = "." } }
                });
                await Coordinate(new { draftOperation = "complete",
                    files = new[] { new { relativePath = "app.py", content = "# Fixture under review.\n" } } });
            }
            using (var fault = new HandoffSaveFailure(db, run, mode))
            {
                await Submit();
                fault.Verify(1);
            }
            var committed = db.CodeGenerationChangeReviews.AsNoTracking().Single();
            if (committed.Status != CodeGenerationReviewStatuses.AwaitingUserDecision || committed.Id != run ||
                committed.ApprovalConsumed || committed.ReviewHash.Length != 64 || committed.CouncilRunId != run ||
                !first && committed.ReviewHash != previous!.ReviewHash || db.DeferredDxAiInvocations.Any() ||
                cards.Count() != (first ? 0 : 1))
                throw new InvalidDataException("The interruption did not leave the expected handoff.");
            if (!first) await ReviewQueuePresentation.VerifyAsync(services, cards.Single(), ReviewQueuePresentation.Missing);
            Console.WriteLine(first ? "Passed review commit without a card." : "Passed card recovery without a queue entry.");
            return;
        }

        var card = cards.Single();
        if (card.Status != vocabulary.HumanStatusPending || card.DecisionVersion != 0 || !card.ConsumeApproval ||
            card.ApprovalReuseScope != HumanApprovalReuseScope.ExactRequestOnce || card.RequestKind != vocabulary.HumanRequestApproval ||
            card.CorrelationId != "dxai:codegen.review.execute:" + previous!.ReviewHash)
            throw new InvalidDataException("The original review is not awaiting a one-time decision.");
        await ReviewQueuePresentation.VerifyAsync(services, card, decisionTest ? ReviewQueuePresentation.Waiting : ReviewQueuePresentation.Missing);
        if (decisionTest)
        {
            var before = db.DeferredDxAiInvocations.AsNoTracking().Single();
            var feedback = db.HumanCollaborationRequests.AsNoTracking().Where(x => x.OperationKey == "human.decline.feedback");
            if (before.ApprovalRequestId != card.Id || before.ConfirmationSummaryHash != previous.ReviewHash ||
                before.Status != vocabulary.DeferredPendingApproval || before.AttemptCount != 0 || feedback.Any())
                throw new InvalidDataException("Missing the pending test action.");
            var abort = mode != "--handoff-retry";
            using (var fault = abort ? new HandoffSaveFailure(db, run, mode) : null)
            {
                await DeclineTwiceAsync(services, card, expectWriteFailure: abort);
                fault?.Verify(2);
            }
            var latest = cards.Single();
            var action = db.DeferredDxAiInvocations.AsNoTracking().Single();
            if (latest.Id != card.Id || latest.ConsumedAtUtc.HasValue || latest.DecidedAtUtc.HasValue == abort ||
                latest.Status != (abort ? vocabulary.HumanStatusPending : vocabulary.HumanStatusDeclined) ||
                latest.DecisionVersion != (abort ? 0 : 1) || feedback.Count() != (abort ? 0 : 1) ||
                action.Id != before.Id || action.OperationId != before.OperationId || action.AttemptCount != 0 ||
                action.CompletedAtUtc.HasValue == abort || action.LastAttemptAtUtc != null ||
                action.Status != (abort ? vocabulary.DeferredPendingApproval : vocabulary.DeferredDeclined))
                throw new InvalidDataException("Action, card and feedback did not commit or roll back together.");
            Console.WriteLine(abort ? "Passed interrupted decision rollback." : "Passed cold decline retry.");
            return;
        }
        if (mode is "--handoff-used" or "--handoff-conflict")
        {
            if (mode == "--handoff-used")
            {
                // Simulate an earlier explicit attempt which already received a one-time refusal.
                await DeclineTwiceAsync(services, card);
                var result = await services.GetRequiredService<IHumanCollaborationService>().AuthorizeOrEnqueueAsync(
                    new HumanApprovalRequestSpec(card.CorrelationId, operation, title, title, "High", title, title, title,
                        run, ParameterFingerprint: card.ParameterFingerprint));
                if (!result.IsDeclined || result.IsAuthorized || result.RequestId != card.Id ||
                    !cards.Single().ConsumedAtUtc.HasValue)
                    throw new InvalidDataException("Failed to prepare an already used refusal.");
            }
            else
            {
                // Historical duplicate, still unanswered. No decision or authorization is created.
                var duplicate = cards.Single();
                duplicate.Id = Guid.NewGuid();
                db.HumanCollaborationRequests.Add(duplicate);
                await db.SaveChangesAsync();
            }
            var before = cards.OrderBy(x => x.Id).ToArray();
            await Submit();
            await Submit();
            if (!JsonSerializer.SerializeToUtf8Bytes(before).SequenceEqual(
                    JsonSerializer.SerializeToUtf8Bytes(cards.OrderBy(x => x.Id).ToArray())) ||
                db.DeferredDxAiInvocations.Any() || db.CodeGenerationChangeReviews.AsNoTracking().Single().ApprovalConsumed ||
                db.NutsNeuralRecords.Any())
                throw new InvalidDataException("A legacy decision was rewritten or execution was scheduled.");
            Console.WriteLine("Passed preservation of " + (mode == "--handoff-used" ? "a consumed refusal." : "conflicting cards."));
            return;
        }
        var refuse = mode == "--handoff-refuse";
        if (refuse) await DeclineTwiceAsync(services, card);
        // Move the card outside the ordinary 64-entry reuse window, with other Council runs.
        for (var index = 0; index < 65; index++)
        {
            var other = Guid.NewGuid();
            db.HumanCollaborationRequests.Add(new HumanCollaborationRequest
            {
                CouncilRunId = other, OperationKey = operation, ParameterFingerprint = other.ToString("N"),
                CorrelationId = "fixture-" + other, RequestKind = card.RequestKind, Status = vocabulary.HumanStatusPending,
                UpdatedAtUtc = DateTime.UtcNow.AddSeconds(1)
            });
        }
        await db.SaveChangesAsync();
        var inbox = services.GetRequiredService<IHumanCollaborationService>();
        var committedEvents = 0;
        void ObserveCommit()
        {
            if (db.DeferredDxAiInvocations.AsNoTracking().Any(row => row.ApprovalRequestId == card.Id))
                committedEvents++;
        }
        inbox.Changed += ObserveCommit;
        try
        {
            await Submit();
            await Submit();
        }
        finally { inbox.Changed -= ObserveCommit; }
        if (committedEvents != 1) throw new InvalidDataException("Expected one refresh after the committed queue write.");
        var after = cards.ToList();
        var rows = db.DeferredDxAiInvocations.AsNoTracking().ToList();
        var expected = refuse ? vocabulary.HumanStatusDeclined : vocabulary.HumanStatusPending;
        if (after.Count != 1 || after[0].Id != card.Id || after[0].Status != expected || after[0].ConsumedAtUtc.HasValue ||
            after[0].DecisionVersion != (refuse ? 1 : 0) || rows.Count != 1 || rows[0].ApprovalRequestId != card.Id ||
            rows[0].ConfirmationSummaryHash != previous.ReviewHash || rows[0].AttemptCount != 0 || rows[0].LastAttemptAtUtc.HasValue ||
            rows[0].Status != (refuse ? vocabulary.DeferredDeclined : vocabulary.DeferredPendingApproval) ||
            rows[0].CompletedAtUtc.HasValue != refuse || db.CodeGenerationChangeReviews.AsNoTracking().Single().ApprovalConsumed ||
            db.NutsNeuralRecords.Any())
            throw new InvalidDataException($"After recovery found {after.Count} cards, {after.Count(x => x.ConsumedAtUtc != null)} consumed, {rows.Count} deferred, {rows.Sum(x => x.AttemptCount)} attempts.");
        await ReviewQueuePresentation.VerifyAsync(services, after.Single(), refuse ? null : ReviewQueuePresentation.Waiting);
        Console.WriteLine("Passed cold recovery of one " + expected + " card, no attempts or grade.");
    }
}
