using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    private sealed record SignedReview(SignedOrder Order, Guid Run, Guid Card, Guid? Action, string ParametersHash,
        string CorrelationHash, string ReviewHash);

    private const string OrderedRows = """[["Item","Quantity"],["Acorn North",18],["Chipmunk",2],["Total",{"sum":"B2:B3"}]]""";
    private const string OrderedAnswer = """{"sheetName":"Inventory","rows":""" + OrderedRows + "}";

    private async Task SubmitForReviewAsync(IServiceProvider source, string root, GoalExecutionRequest input,
        SignedOrder order, string peer, bool interrupt, CancellationToken token)
    {
        var descriptor = source.GetServices<IDxAiFunctionHandler>().Single(x => x.Descriptor.Name == Broker).Descriptor;
        Require(descriptor is { RequiresHumanConfirmation: true, SupportsAutomaticInvocation: false,
            SupportsDeferredApprovalRequest: true }, "the broker must defer to a human");
        var factory = source.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = await factory.CreateDbContextAsync(token);
        Require(!await db.HumanCollaborationRequests.AnyAsync(token) && !await db.DeferredDxAiInvocations.AnyAsync(token),
            "expected an isolated inbox before submission");

        var goals = source.GetRequiredService<IGoalExecutionService>();
        var plan = new GoalExecutionResult { GoalText = input.CouncilRequest.Prompt,
            PlanSteps = [new GoalExecutionPlanStep { Key = "workbook" }] };
        var checkpoint = (GoalExecutionCheckpoint)Call(goals, "CreateCheckpoint", input, plan)!;
        var run = Guid.NewGuid();
        checkpoint.Receipts.Add(new GoalExecutionStepReceipt
        {
            StepKey = "workbook", CouncilRunId = run, State = GoalExecutionState.Running, Answer = OrderedAnswer
        });
        var result = new MultiModelCouncilResult { RunId = run, FinalAnswer = OrderedAnswer };
        Task<bool> Handoff() => (Task<bool>)Call(goals, "RequestWorkbookHandoffAsync", checkpoint,
            input.CouncilRequest, result, token)!;
        Require(checkpoint.RequestingPeerId == peer, "unexpected workbook peer");
        DeferredDxAiInvocation action;
        if (interrupt)
        {
            using var fault = new HandoffSaveFailure(db, run, "--workbook-order-interrupt");
            try
            {
                await Handoff();
                throw new InvalidDataException("Expected a failed first queue write.");
            }
            catch (DbUpdateException) { fault.Verify(1); }
            action = fault.InterruptedWorkbook ?? throw new InvalidDataException("Missing deferred write.");
        }
        else
        {
            Require(await Handoff(), "a consistent proposal should request review");
            action = await db.DeferredDxAiInvocations.AsNoTracking().SingleAsync(token);
        }
        Require(!await Handoff(), "a repeated handoff requested another review");
        var binding = new SignedReview(order, run, action.ApprovalRequestId, interrupt ? null : action.Id,
            DigestOrder(action.ParametersJson), DigestOrder(action.CorrelationId),
            checkpoint.Receipts.Single().Evidence.Single().BalanceCheck!.ReviewSha256!);
        if (interrupt)
            await InspectMissingActionAsync(source, binding, false, token);
        else
            await VerifyReviewAsync(source, binding, false, token);
        await using var output = new FileStream(Path.Combine(root, "review-order.json"), FileMode.CreateNew, FileAccess.Write);
        await JsonSerializer.SerializeAsync(output, binding, cancellationToken: token);
    }

    private async Task ReopenReviewAsync(IServiceProvider source, string root, SignedOrder held, bool declined,
        CancellationToken token)
    {
        var binding = JsonSerializer.Deserialize<SignedReview>(
            await File.ReadAllBytesAsync(Path.Combine(root, "review-order.json"), token))!;
        Require(binding.Order.Goal != held.Goal && binding.Order.Session == held.Session &&
            binding.Order.Correlation != held.Correlation, "the held proposal acquired the review");
        await CheckRevokedAsync(source, root, "review.request", binding.Order, token);
        var proofFile = Path.Combine(root, "declined-order.sha256");
        if (!declined)
        {
            if (binding.Action is null)
                await DeliverLateQueueAsync(source, binding, token);
            else
            {
                var (pending, _, _) = await VerifyReviewAsync(source, binding, false, token);
                await new CouncilPlanningOutcome().DeclineTwiceAsync(source, pending);
            }
        }
        else
        {
            var (card, action, originalProof) = await VerifyReviewAsync(source, binding, true, token);
            Require(await File.ReadAllTextAsync(proofFile, token) == originalProof, "restart changed the saved decision");
            // Simulate a delayed duplicate of the original queue write, after the decision was persisted.
            await source.GetRequiredService<IDeferredDxAiInvocationService>().QueueAsync(Broker,
                new DxAiFunctionInvocationRequest
                {
                    OperationId = action.OperationId, Parameters = JsonSerializer.Deserialize<JsonElement>(action.ParametersJson),
                    RequestedBy = action.RequestedBy, ConfirmationSummaryHash = action.ConfirmationSummaryHash
                }, card.Id, card.CorrelationId, binding.Run, token);
        }
        var (_, _, proof) = await VerifyReviewAsync(source, binding, true, token);
        if (declined)
            Require(await File.ReadAllTextAsync(proofFile, token) == proof, "a late queue write replaced the decision");
        else
        {
            await using var output = new FileStream(proofFile, FileMode.CreateNew, FileAccess.Write);
            await output.WriteAsync(System.Text.Encoding.ASCII.GetBytes(proof), token);
        }
    }

    private async Task<(GoalExecutionCheckpoint Goal, HumanCollaborationRequest Card, Guid? Feedback)> ReadReviewAsync(
        IServiceProvider source, LocalGptMemoryDbContext db, SignedReview binding, bool declined, CancellationToken token)
    {
        var order = binding.Order;
        var goals = source.GetRequiredService<IGoalExecutionService>();
        var stored = await goals.GetCheckpointAsync(order.Goal, token) ?? throw new InvalidDataException("Lost signed review.");
        var receipt = stored.Receipts.Single();
        Require(stored.RequestingPeerId == $"publisherstudio:{Environment.MachineName}" &&
            stored.OneWireCorrelationId == order.Correlation.ToString("D") &&
            DigestOrder(stored.Prompt) == order.PromptHash && DigestOrder(stored.ExternalProjectContextJson) == order.ContextHash &&
            receipt.CouncilRunId == binding.Run && receipt.Answer == OrderedAnswer &&
            receipt.Evidence.Single() is { Kind: "WorkbookBalanceCheck", Succeeded: true, DeliveryDispatch: null,
                WorkbookExecution: null, BalanceCheck: { ChangedCells.Length: 0 } check } evidence &&
            evidence.CouncilRunId == binding.Run && check.ContextSha256 == order.ContextHash &&
            check.AnswerSha256 == DigestOrder(OrderedAnswer) && check.ReviewSha256 == binding.ReviewHash &&
            await goals.GetWorkbookEvidenceAsync(order.Goal, token) is null, "lost the original, undelivered proposal");

        var vocabulary = source.GetRequiredService<ILocalGptVocabularyService>().Get();
        var inbox = await db.HumanCollaborationRequests.AsNoTracking().ToListAsync(token);
        var card = inbox.Single(row => row.RequestKind == vocabulary.HumanRequestApproval);
        var feedback = inbox.SingleOrDefault(row => row.OperationKey == "human.decline.feedback");
        Require(inbox.Count == (declined ? 2 : 1) && (declined
            ? feedback is not null && feedback.RequestKind == vocabulary.HumanRequestGuidance &&
                feedback.CouncilRunId == binding.Run && feedback.CorrelationId == $"decline-feedback:{card.Id:N}:1" &&
                feedback.ParameterFingerprint == card.ParameterFingerprint
            : feedback is null), "the decline feedback was lost, duplicated or attached to the wrong version");
        Require(card.Id == binding.Card && card.OperationKey == $"dxai.function.{Broker}" && card.CouncilRunId == binding.Run &&
            card.ParameterFingerprint.Length > 0 && card.CorrelationId == $"dxai:{Broker}:{card.ParameterFingerprint}" &&
            DigestOrder(card.CorrelationId) == binding.CorrelationHash && card.Description.Contains(binding.ReviewHash, StringComparison.Ordinal) &&
            card.ConsumeApproval && card.ConsumedAtUtc is null && card.ApprovalReuseScope == HumanApprovalReuseScope.ExactRequestOnce &&
            card.DecisionVersion == (declined ? 1 : 0) && card.DecidedAtUtc.HasValue == declined &&
            card.Status == (declined ? vocabulary.HumanStatusDeclined : vocabulary.HumanStatusPending),
            "unexpected approval binding, decision or consumption");
        Require(!await db.CouncilLearningEvidence.AnyAsync(token) && !await db.CouncilLearningDecisions.AnyAsync(token) &&
            !await db.NutsNeuralRecords.AnyAsync(token), "review created learning credit");
        return (stored, card, feedback?.Id);
    }

    private async Task<(HumanCollaborationRequest, DeferredDxAiInvocation, string)> VerifyReviewAsync(IServiceProvider source,
        SignedReview binding, bool declined, CancellationToken token)
    {
        var order = binding.Order;
        var goals = source.GetRequiredService<IGoalExecutionService>();
        var vocabulary = source.GetRequiredService<ILocalGptVocabularyService>().Get();
        await using var db = await source.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>().CreateDbContextAsync(token);
        var (stored, card, feedback) = await ReadReviewAsync(source, db, binding, declined, token);
        var action = await db.DeferredDxAiInvocations.AsNoTracking().SingleAsync(token);
        await ReviewQueuePresentation.VerifyAsync(source, card, declined ? null : ReviewQueuePresentation.Waiting, token);
        Require(await source.GetRequiredService<IDeferredDxAiInvocationService>().HasPendingApprovalForRunAsync(binding.Run, token)
            == !declined, "the pending approval lookup did not match the saved decision");
        Require(action.Id != Guid.Empty && (binding.Action is null || action.Id == binding.Action) &&
            action.ApprovalRequestId == card.Id && action.OperationId == order.Goal && action.FunctionName == Broker &&
            action.CouncilRunId == binding.Run && card.CorrelationId == action.CorrelationId &&
            DigestOrder(action.ParametersJson) == binding.ParametersHash, "the exact request changed in the deferred inbox");
        Require(action.Status == (declined ? vocabulary.DeferredDeclined : vocabulary.DeferredPendingApproval) &&
            action.CompletedAtUtc.HasValue == declined && action.AttemptCount == 0 && action.LastAttemptAtUtc is null,
            "unexpected deferred status or execution");

        // Inspect the scoped projection on a detached checkpoint. A balanced worksheet alone cannot finish the Goal.
        var observed = await (Task<List<GoalExecutionEvidence>>)Call(goals, "ObserveApprovalGatedRequestsAsync",
            stored, binding.Run, token)!;
        var observation = observed.Single();
        Require(observation.Kind == (declined ? "ApprovalGatedRequestStopped" : "ApprovalGatedRequestPending") &&
            observation.CouncilRunId == binding.Run && observation.CapabilityKey == Capability &&
            observation.Source.EndsWith(action.Id.ToString("N"), StringComparison.Ordinal) &&
            observation.DeliveryDispatch is null && observation.WorkbookExecution is null, "unexpected Goal delivery status");
        var other = new GoalExecutionCheckpoint
        {
            RequestingPeerId = stored.RequestingPeerId, RequiredCapabilities = [Capability],
            ExternalProjectContextJson = JsonSerializer.Serialize(new { SessionId = Guid.NewGuid() })
        };
        var unrelated = await (Task<List<GoalExecutionEvidence>>)Call(goals, "ObserveApprovalGatedRequestsAsync",
            other, binding.Run, token)!;
        Require(unrelated.Count == 0, "another editor acquired this action");
        stored.Receipts.Single().Evidence.Add(observation);
        var review = new GoalKeyaccountReview { Complete = true, NextObjective = "retry" };
        Call(goals, "ApplyApprovalGatedDeliveryRule", stored, review);
        Require(review.NeedsHumanReview && !review.Complete && review.NextObjective.Length == 0,
            "a pending or declined request became retriable or complete");

        using var context = JsonDocument.Parse(stored.ExternalProjectContextJson);
        var page = context.RootElement.GetProperty("Page").GetInt32();
        using var parameters = JsonDocument.Parse(action.ParametersJson);
        var request = parameters.RootElement;
        var payload = request.GetProperty("payload");
        var workbook = payload.GetProperty("workbook");
        Require(request.GetProperty("peerId").ValueEquals(stored.RequestingPeerId) &&
            request.GetProperty("capabilityKey").ValueEquals(Capability) && payload.GetProperty("kind").ValueEquals("spreadsheet") &&
            payload.GetProperty("sessionId").GetGuid() == order.Session && payload.GetProperty("page").GetInt32() == page &&
            payload.GetProperty("title").ValueEquals("Order control") && workbook.GetProperty("sheetName").ValueEquals("Inventory & costs") &&
            workbook.GetProperty("rows").GetRawText() == OrderedRows &&
            (string)Call(source.GetRequiredService<AcornWorkbookPolicy>(), "Hash", workbook)! == binding.ReviewHash &&
            card.Description.Contains($"(4 rows) for editor {order.Session:D}, page {page}.", StringComparison.Ordinal) &&
            card.Description.Contains(binding.ReviewHash, StringComparison.Ordinal), "the card lost its exact editor or worksheet");
        var proof = DigestOrder(JsonSerializer.Serialize(new
        {
            card.Id, card.DecisionVersion, card.DecidedAtUtc, Action = action.Id, action.CompletedAtUtc, Feedback = feedback
        }));
        return (card, action, proof);
    }
}
