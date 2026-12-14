using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Components.Shared;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class CouncilPlanningOutcome
{
    // Only the comment-only test review in the isolated draft-trial host can reach this branch.
    private async Task VerifyDeclineAsync(IServiceProvider services, LocalGptMemoryDbContext db, string profile, bool submit)
    {
        var vocabulary = services.GetRequiredService<ILocalGptVocabularyService>().Get();
        var inbox = services.GetRequiredService<IDeferredDxAiInvocationService>();
        var review = db.CodeGenerationChangeReviews.AsNoTracking().Single(x =>
            x.Status == CodeGenerationReviewStatuses.AwaitingUserDecision);
        var run = review.Id;
        var deferred = db.DeferredDxAiInvocations.AsNoTracking().Single(x => x.CouncilRunId == run);
        var human = db.HumanCollaborationRequests.AsNoTracking().Single(x => x.Id == deferred.ApprovalRequestId);
        var create = services.GetServices<IDxAiFunctionHandler>().Single(x => x.Descriptor.Name == "codegen.review.create");
        if (create.Descriptor is not { IsCoordinationOnly: true, SupportsAutomaticInvocation: true, RequiresHumanConfirmation: false }
            || review.ApprovalConsumed || review.CouncilRunId != run ||
            deferred.FunctionName != "codegen.review.execute" || deferred.ConfirmationSummaryHash != review.ReviewHash ||
            human.RequestKind != vocabulary.HumanRequestApproval || human.CouncilRunId != run ||
            !human.ConsumeApproval || human.ApprovalReuseScope != HumanApprovalReuseScope.ExactRequestOnce ||
            human.Status != (submit ? vocabulary.HumanStatusPending : vocabulary.HumanStatusDeclined))
            throw new InvalidDataException("Expected the exact one-shot test review.");

        async Task RepeatSubmission()
        {
            using var ambient = services.GetRequiredService<IAmbientLocalGptContext>().PushCouncil(run, 1, "Fixture");
            var result = await services.GetRequiredService<IDxAiFunctionRegistry>().InvokeAsync("codegen.review.create",
                new DxAiFunctionInvocationRequest
                {
                    AutomaticInvocation = true, ProjectId = review.ProjectId, ProjectVersionId = review.ProjectRevisionId,
                    ConversationId = deferred.ConversationId, RequestedBy = deferred.RequestedBy,
                    Parameters = JsonSerializer.SerializeToElement(new { draftOperation = "submit" })
                });
            if (!result.Succeeded || !result.HandlerDispatched.GetValueOrDefault() ||
                JsonSerializer.SerializeToElement(result.Value).GetProperty("ReviewId").GetGuid() != run)
                throw new InvalidDataException("Submitting the exact review again lost its identity.");
        }

        if (submit)
        {
            // Discard the first acknowledgement and retry in a fresh process. Only decline, never approve.
            await RepeatSubmission();
            if (db.DeferredDxAiInvocations.Count(x => x.CouncilRunId == run) != 1 ||
                db.HumanCollaborationRequests.Count(x => x.CouncilRunId == run && x.RequestKind == vocabulary.HumanRequestApproval) != 1)
                throw new InvalidDataException("The pending review was requested twice.");
            await DeclineTwiceAsync(services, human);
        }

        var decision = db.HumanCollaborationRequests.AsNoTracking().Single(x => x.Id == human.Id);
        var saved = db.DeferredDxAiInvocations.AsNoTracking().Single(x => x.Id == deferred.Id);
        var declinedAtDecision = saved.Status == vocabulary.DeferredDeclined && saved.CompletedAtUtc.HasValue;
        if (decision.Status != vocabulary.HumanStatusDeclined || decision.DecisionVersion != 1 ||
            decision.DecidedAtUtc == null || decision.ConsumedAtUtc != null)
            throw new InvalidDataException("The test decline was lost or replayed.");
        for (var i = 0; i < 2; i++) await RepeatSubmission();
        var attempts = db.DeferredDxAiInvocations.AsNoTracking().Where(x => x.CouncilRunId == run).ToArray();
        var statuses = db.HumanCollaborationRequests.AsNoTracking().Where(x => x.CouncilRunId == run &&
            x.RequestKind == vocabulary.HumanRequestApproval).ToArray();
        if (!declinedAtDecision || statuses.Length != 1 || statuses[0].Status != vocabulary.HumanStatusDeclined ||
            statuses[0].ConsumedAtUtc.HasValue || attempts.Length != 1 || attempts[0].Id != deferred.Id ||
            attempts[0].Status != vocabulary.DeferredDeclined || attempts[0].AttemptCount != 0 ||
            attempts[0].LastAttemptAtUtc.HasValue || attempts[0].CompletedAtUtc != saved.CompletedAtUtc ||
            await inbox.HasPendingApprovalForRunAsync(run))
            throw new InvalidDataException($"Decline closed at decision {declinedAtDecision}, approvals {statuses.Length}, deferred {attempts.Length}.");
        if ((await inbox.ExecuteApprovedForHeartbeatAsync(run, 2)).Count != 0 ||
            (await inbox.ExecuteApprovedForApprovalRequestAsync(decision.Id)).Count != 0 ||
            db.HumanCollaborationRequests.Count(x => x.CouncilRunId == run && x.OperationKey == "human.decline.feedback") != 1 ||
            db.CodeGenerationChangeReviews.AsNoTracking().Single(x => x.Id == run).ApprovalConsumed ||
            db.NutsNeuralRecords.Any(x => x.Key == "council-terminal:" + run || x.Key == "claim:" + run))
            throw new InvalidDataException("A declined review could execute or acquired a grade.");
        var proof = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            run, review.ReviewHash, saved.OperationId, saved.Id, saved.CompletedAtUtc, saved.ApprovalRequestId,
            decision.ParameterFingerprint, decision.DecisionVersion, decision.DecidedAtUtc
        }));
        var path = Path.Combine(profile, "declined.sha256");
        if (submit)
        {
            await using var file = new FileStream(path, FileMode.CreateNew);
            await file.WriteAsync(proof);
        }
        else
        {
            var previous = await File.ReadAllBytesAsync(path);
            if (!proof.SequenceEqual(previous)) throw new InvalidDataException("Restart changed the declined test operation.");
        }
        Console.WriteLine("Passed review resubmission, decline and stale card, zero executions and no new approval.");
        await CheckExactReviewLookupAsync(inbox, deferred);
        if (submit) await DeclineBeforeQueueAsync(services, db);
    }

    internal async Task DeclineTwiceAsync(IServiceProvider services, HumanCollaborationRequest human, bool expectWriteFailure = false)
    {
        var card = new HumanCollaborationRequestCard();
        var type = card.GetType();
        foreach (var name in new[] { "Collaboration", "Vocabulary", "RuntimePolicy", "HumanAmbientContext",
                     "DeferredDxInvocations", "TaskRunner", "Logger" })
        {
            var property = type.GetProperty(name, Internal | BindingFlags.Public)!;
            property.SetValue(card, services.GetRequiredService(property.PropertyType));
        }
        type.GetProperty("Request")!.SetValue(card, human);
        type.GetMethod("OnParametersSet", Internal)!.Invoke(card, null);
        var decline = type.GetMethod("SubmitAsync", Internal)!;
        await (Task)decline.Invoke(card, [false])!;
        await (Task)decline.Invoke(card, [false])!;
        if (expectWriteFailure && type.GetField("statusText", Internal)!.GetValue(card) is not
            "Unable to save the decision. Review LocalGPT diagnostics.")
            throw new InvalidDataException("The failed decline was not reported by the review card.");
    }

    private async Task CheckExactReviewLookupAsync(IDeferredDxAiInvocationService inbox, DeferredDxAiInvocation row)
    {
        var run = row.CouncilRunId!.Value;
        DxAiFunctionInvocationRequest Original() => new()
        {
            Parameters = JsonSerializer.Deserialize<JsonElement>(row.ParametersJson),
            ConfirmationSummaryHash = row.ConfirmationSummaryHash, ProjectId = row.ProjectId,
            ProjectVersionId = row.ProjectVersionId, ConversationId = row.ConversationId
        };
        if (!await inbox.HasReviewExecutionRequestAsync(run, Original()) ||
            await inbox.HasReviewExecutionRequestAsync(Guid.NewGuid(), Original()))
            throw new InvalidDataException("Review lookup lost ownership.");
        foreach (var change in new Action<DxAiFunctionInvocationRequest>[]
        {
            x => x.ProjectId = Guid.NewGuid(), x => x.ProjectVersionId = Guid.NewGuid(),
            x => x.ConversationId = Guid.NewGuid(), x => x.ConfirmationSummaryHash = new string('B', 64),
            x => x.Parameters = JsonSerializer.SerializeToElement(new { reviewId = run, buildAfterGeneration = false })
        })
        {
            var request = Original();
            change(request);
            if (await inbox.HasReviewExecutionRequestAsync(run, request))
                throw new InvalidDataException("A different operation matched the original execution request.");
        }
        Console.WriteLine("Passed exact review lookup and six identity changes.");
    }

    private async Task DeclineBeforeQueueAsync(IServiceProvider services, LocalGptMemoryDbContext db)
    {
        var collaboration = services.GetRequiredService<IHumanCollaborationService>();
        var inbox = services.GetRequiredService<IDeferredDxAiInvocationService>();
        var vocabulary = services.GetRequiredService<ILocalGptVocabularyService>().Get();
        var run = Guid.NewGuid();
        var gate = await collaboration.AuthorizeOrEnqueueAsync(new HumanApprovalRequestSpec(
            "test-" + run, "dxai.function.fixture.late", "Late queue", "Disposable test", "High",
            "Fixture", "Fixture", "Fixture", run, RequestKind: vocabulary.HumanRequestApproval,
            ParameterFingerprint: run.ToString("N")));
        if (gate.IsAuthorized || gate.IsDeclined || gate.RequestId is not Guid id)
            throw new InvalidDataException("Missing late test approval card.");
        var card = db.HumanCollaborationRequests.AsNoTracking().Single(x => x.Id == id);
        await DeclineTwiceAsync(services, card);
        // The second half of a delayed enqueue races with another producer for the same operation.
        var request = new DxAiFunctionInvocationRequest { Parameters = JsonSerializer.SerializeToElement(new { }), OperationId = Guid.NewGuid() };
        Task Queue() => inbox.QueueAsync("fixture.late", request, id, gate.CorrelationId, run);
        await Task.WhenAll(Queue(), Queue());
        var late = db.DeferredDxAiInvocations.AsNoTracking().Single(x => x.ApprovalRequestId == id);
        if (late.Status != vocabulary.DeferredDeclined || late.OperationId != request.OperationId ||
            late.CompletedAtUtc == null || late.AttemptCount != 0 || late.LastAttemptAtUtc != null ||
            await inbox.HasPendingApprovalForRunAsync(run))
            throw new InvalidDataException("Late arrival reopened a declined operation.");
        Console.WriteLine("Passed decline before deferred insertion and duplicate enqueue.");

        // Exercise the inbox editor's versioned decision contract only on the unregistered dummy action.
        // Never dispatch it, and never edit the actual code-generation decision.
        if (services.GetServices<IDxAiFunctionHandler>().Any(x => x.Descriptor.Name == "fixture.late") ||
            late.FunctionName != "fixture.late" || late.ApprovalRequestId != id)
            throw new InvalidDataException("A test placeholder must have no handler.");
        using var editor = services.GetRequiredService<ILocalHumanInteractionContext>()
            .PushHumanInteraction(Guid.NewGuid(), "Fixture reviewer", "Decision test", gate.CorrelationId, run);
        Task<HumanCollaborationRequest?> Edit(int version, bool approve, bool pendingOnly = false) =>
            collaboration.ResolveRequestAsync(id, new HumanDecisionSubmission(approve, "", "Fixture transition",
                ExpectedDecisionVersion: version, RequirePending: pendingOnly));
        if (await Edit(0, true) != null || await Edit(1, true, pendingOnly: true) != null ||
            await inbox.HasPendingApprovalForRunAsync(run))
            throw new InvalidDataException("A stale or pending-only editor reopened a closed operation.");
        if ((await Edit(1, true))?.DecisionVersion != 2 || !await inbox.HasPendingApprovalForRunAsync(run) ||
            (await Edit(2, false))?.DecisionVersion != 3 || await inbox.HasPendingApprovalForRunAsync(run))
            throw new InvalidDataException("A versioned revision lost the deferred decision.");
        var final = db.DeferredDxAiInvocations.AsNoTracking().Single(x => x.ApprovalRequestId == id);
        if (final.Id != late.Id || final.OperationId != late.OperationId || final.Status != vocabulary.DeferredDeclined ||
            final.AttemptCount != 0 || !final.CompletedAtUtc.HasValue)
            throw new InvalidDataException("The non-dispatching edit fixture acquired execution activity.");
        Console.WriteLine("Passed versioned reconsideration and repeat decline of an unregistered test action.");
    }
}
