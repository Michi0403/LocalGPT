using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Controller;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed partial class WorkbookGoalRecovery
{
    private const string Capability = "publisher.document.create";
    private const string Peer = "publisher-workbook-test";
    private const string Broker = "organic.plugin.invoke";

    public async Task VerifyAsync(IServiceProvider services, string? receiverDirectory = null, bool saveToMemory = true,
        string variant = "", string? auditProfile = null)
    {
        await using (var startup = services.CreateAsyncScope())
            await startup.ServiceProvider.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        var deferred = (DeferredDxAiInvocationService)services.GetRequiredService<IDeferredDxAiInvocationService>();
        var deliveries = services.GetRequiredService<PublisherDocumentDeliveryStore>();
        var ledger = services.GetRequiredService<IGoalExecutionLedgerService>();
        var hosted = services.GetRequiredService<WorkbookGoalReconciliationService>();
        var vocabulary = services.GetRequiredService<ILocalGptVocabularyService>().Get();
        var paired = receiverDirectory is null ? null : await ReadReceiverAsync(receiverDirectory, variant);
        var selectRoles = auditProfile is not null && saveToMemory && paired?.Revised == true;
        var session = paired?.Session ?? Guid.NewGuid();
        var workbook = paired?.Workbook ?? JsonSerializer.SerializeToElement(new { sheetName = "Packing", rows = new object[][] { ["Item", "Quantity"], ["Cedar", 9] } });
        var workbookBytes = paired?.Bytes ?? TypedWorksheetFixture.Create(packing: true);
        var title = paired is null ? "Packing" : "Typed workbook fixture";
        var objectIds = new Dictionary<Guid, Guid>();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var token = limit.Token;
        if (paired is { EncodedOverride: false } && saveToMemory)
            CheckAlteredWorksheets(deliveries, paired);

        async Task<(Guid Goal, Guid Deferred)> PrepareAsync(string checkpointPeer = Peer, Guid? otherDispatch = null,
            byte[]? returnedFile = null)
        {
            var goal = paired?.Operation ?? Guid.NewGuid();
            var run = Guid.NewGuid();
            await using var scope = services.CreateAsyncScope();
            var goals = scope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
            var context = new Dictionary<string, object>
            {
                ["SessionId"] = session, ["Page"] = 1, ["WorkbookTitle"] = title,
                ["WorkbookDeliveryBoundary"] = "VerifiedTypedWorkbook"
            };
            if (paired?.EncodedOverride is true) context["ExactWorksheetName"] = "Inventory & costs";
            var goalRequest = new GoalExecutionRequest
            {
                RequiredCapabilities = [Capability],
                CouncilRequest = new MultiModelCouncilRequest
                {
                    RunId = goal, Prompt = "Fixture inventory workbook", IncludeMemory = selectRoles, SaveToMemory = saveToMemory,
                    ExternalProjectContextJson = paired?.BalanceContext ?? JsonSerializer.Serialize(context)
                }
            };
            typeof(GoalExecutionRequest).GetProperty("RequestingPeerId", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(goalRequest, checkpointPeer);
            var plan = new GoalExecutionResult { PlanSteps = [new GoalExecutionPlanStep { Key = "workbook" }] };
            var checkpoint = (GoalExecutionCheckpoint)Call(goals, "CreateCheckpoint", goalRequest, plan)!;
            var step = new GoalExecutionStepReceipt { StepKey = "workbook", CouncilRunId = run,
                State = GoalExecutionState.Running, Answer = title };
            checkpoint.Receipts.Add(step);
            var expected = JsonSerializer.SerializeToElement(new { kind = "spreadsheet", title, sessionId = session, page = 1, workbook });
            var payload = paired is null ? expected : await CaptureProposalAsync(scope.ServiceProvider, run, paired,
                goalRequest.CouncilRequest, checkpoint, token);
            Require(JsonElement.DeepEquals(expected, payload), "the proposal changed the requested workbook or destination");
            var parameters = JsonSerializer.Serialize(new { peerId = Peer, capabilityKey = Capability, payload });
            var request = new OneWireEnvelope
            {
                MessageId = goal, CorrelationId = goal, SourcePeerId = "localgpt", TargetPeerId = Peer,
                CapabilityKey = Capability, MessageType = OneWireMessageType.Invoke, Properties = new() { ["Parameters"] = payload }
            };
            Call(deliveries, "RecordApprovedWorkbook", Peer, request, null);
            var contentHash = (string)Call(new AcornWorkbookPolicy(), "Hash", workbook)!;
            objectIds[goal] = paired?.Receipt.GetProperty("ObjectId").GetGuid() ?? Guid.NewGuid();
            var receipt = paired?.Receipt ?? JsonSerializer.SerializeToElement(new
            {
                RequestMessageId = goal, CorrelationId = goal, PeerId = "localgpt",
                RequestedSessionId = session, SessionId = session, PublicationId = Guid.NewGuid(),
                PageId = Guid.NewGuid(), ObjectId = objectIds[goal], Kind = "spreadsheet", Page = 1, Presentation = "visible",
                Workbook = new
                {
                    Verifier = "publisherstudio.xlsx-typed-v1", SheetName = "Packing", RowCount = 2,
                    ColumnCount = 2, PopulatedCellCount = 4, FormulaCount = 0, ContentSha256 = contentHash,
                    Sha256 = Convert.ToHexString(SHA256.HashData(returnedFile ?? workbookBytes))
                }
            });
            var response = new OneWireEnvelope
            {
                SourcePeerId = Peer, TargetPeerId = "localgpt", MessageType = OneWireMessageType.WorkResult,
                CorrelationId = goal, ReplyToMessageId = goal, CapabilityKey = Capability,
                SecurityMode = OneWireSecurityMode.EncryptedAndSigned
            };
            Require((bool)Call(deliveries, "TryRecordResult", Peer, response, receipt)!, "could not record isolated verified-workbook receipt");
            checkpoint.State = GoalExecutionState.NeedsVerification;
            step.State = GoalExecutionState.NeedsVerification;
            step.Evidence.Add(new GoalExecutionEvidence { Kind = "ApprovalGatedRequestPending", CapabilityKey = Capability, CouncilRunId = run });
            await ledger.SaveAsync(checkpoint, token);
            await using var db = await factory.CreateDbContextAsync(token);
            var row = new DeferredDxAiInvocation
            {
                Id = Guid.NewGuid(), ApprovalRequestId = Guid.NewGuid(), OperationId = otherDispatch ?? goal, CouncilRunId = run,
                FunctionName = Broker, ParametersJson = parameters, Status = vocabulary.DeferredExecuting,
                CreatedAtUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow
            };
            db.DeferredDxAiInvocations.Add(row);
            await db.SaveChangesAsync(token);
            return (goal, row.Id);
        }

        Task MarkDispatchedAsync(Guid deferredId, Guid operation)
        {
            var result = new DxAiFunctionInvocationResult
            {
                OperationId = operation, Succeeded = true, Status = "Queued",
                Value = new { PeerId = Peer, CapabilityKey = Capability, WorkItemId = operation, CorrelationId = operation, RequestMessageId = operation }
            };
            var summary = (string)Call(deferred, "BuildResultSummary", result)!;
            return (Task)Call(deferred, "CompleteAsync", deferredId, result, summary, token)!;
        }

        void VerifyBytes(Guid goal) => Require((bool)Call(deliveries, "VerifyWorkbookFile", goal, workbookBytes)!, "could not verify fixture bytes");

        async Task WaitForCompletedAsync(Guid goal)
        {
            while ((await ledger.LoadAsync(goal, token))?.State != GoalExecutionState.Completed)
                await Task.Delay(TimeSpan.FromMilliseconds(50), token);
        }

        var cold = await PrepareAsync();
        await MarkDispatchedAsync(cold.Deferred, cold.Goal);
        if (paired is not null)
        {
            var altered = workbookBytes.ToArray();
            altered[^1] ^= 0x80;
            Require(!(bool)Call(deliveries, "VerifyWorkbookFile", cold.Goal, altered)!, "changed receiver bytes verified");
            Require(Call(deliveries, "ReadRejectedGoalWorkbook", cold.Goal, Peer, session) is null,
                "a transport mismatch was treated as a measured worksheet failure");
            await using var pendingScope = services.CreateAsyncScope();
            var pendingGoals = pendingScope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
            Require(await pendingGoals.GetWorkbookEvidenceAsync(cold.Goal, token) is null,
                "inspection returned an unverified workbook");
            Require((await pendingGoals.GetCheckpointAsync(cold.Goal, token))?.State == GoalExecutionState.NeedsVerification,
                "changed receiver bytes completed the Goal");
            var learning = services.GetRequiredService<CouncilLearningCandidateService>();
            Require(!(await learning.GetEvidenceAsync(token)).Any(item => item.EvidenceKind == "BusinessEffect"),
                "delivery attributed before native byte verification");
        }
        VerifyBytes(cold.Goal);
        await using (var scope = services.CreateAsyncScope())
        {
            var goals = scope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
            var checkpoint = await goals.GetCheckpointAsync(cold.Goal, token);
            Require(checkpoint?.State == GoalExecutionState.Completed, "cold checkpoint read did not reconcile");
            if (paired is not null)
            {
                var learning = services.GetRequiredService<CouncilLearningCandidateService>();
                var first = await learning.GetEvidenceAsync(token);
                Require(first.Count(item => item.EvidenceKind == "BusinessEffect") == (saveToMemory ? 1 : 0),
                    "the cold read did not respect the original memory choice");
                await (Task)Call(goals, "RefreshApprovalGatedRequestsAsync", checkpoint!, token, null)!;
                await CheckReceiverAsync(services, paired, (await ledger.LoadAsync(cold.Goal, token))!, saveToMemory, token);
                if (saveToMemory && paired.Revised)
                    await CheckStoredWorkbookEvidenceAsync(services, factory, cold.Goal, cold.Deferred, token);
                await using var db = await factory.CreateDbContextAsync(token);
                Require(await db.NutsNeuralRecords.CountAsync(token) == (selectRoles ? 2 : 0) &&
                    !await db.NutsNeuralRecords.AnyAsync(x => x.Kind != "selection", token),
                    "workbook readback changed the original role selection count or created learning credit");
                await using (var ordinary = QualificationDatabase.OpenReadOnly(db.Database.GetDbConnection().DataSource))
                {
                    var counts = await LearningInventory.ReadAsync(ordinary, token);
                    var expectedCount = saveToMemory ? 1 : 0;
                    Require(counts == new LearningInventory(expectedCount, 0, 0, 0, expectedCount, expectedCount,
                        paired.BalanceContext is null ? 0 : expectedCount, expectedCount, 0, 0),
                        "the read-only inventory mixed workbook author, receiver or opted-out observations");
                }
                if (auditProfile is not null)
                    await CheckQualificationAsync(scope.ServiceProvider, db, auditProfile, checkpoint!, saveToMemory, paired, token);
                return;
            }
        }

        var wrongFile = TypedWorksheetFixture.Create(packing: true, wrongQuantity: true);
        var rejected = await PrepareAsync(returnedFile: wrongFile);
        Require(!(bool)Call(deliveries, "VerifyWorkbookFile", rejected.Goal, wrongFile)!,
            "a workbook with an authenticated incorrect quantity passed independent readback");
        var rejectedAttempt = (ZergAttempt)Call(deliveries, "ReadRejectedGoalWorkbook", rejected.Goal, Peer, session)!;
        Require(rejectedAttempt is { Stage: "readback", State: "rejected", FinishedUtc: not null } &&
            rejectedAttempt.Id == rejected.Goal && rejectedAttempt.DecisionId == rejected.Goal &&
            Call(deliveries, "ReadRejectedGoalWorkbook", rejected.Goal, "wrong", session) is null &&
            Call(deliveries, "ReadRejectedGoalWorkbook", rejected.Goal, Peer, Guid.NewGuid()) is null &&
            Call(deliveries, "ReadWorkbookForReconciliation", rejected.Goal, null) is OneWireWorkItem
                { Status: OneWireWorkStatus.Failed, Error.Length: > 0 },
            "rejected readback lost its owner, failure or recovery state");
        await using (var scope = services.CreateAsyncScope())
        {
            var goals = scope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
            var before = await goals.GetCheckpointAsync(rejected.Goal, token);
            Require(before!.Receipts.Single().Evidence.All(item => item.Kind != "WorkbookReadbackRejected"),
                "rejection was attributed before dispatch");
            await MarkDispatchedAsync(rejected.Deferred, rejected.Goal);
            for (var i = 0; i < 2; i++)
            {
                var inspected = (await goals.GetCheckpointAsync(rejected.Goal, token))!;
                var receipt = inspected.Receipts.Single();
                var failure = receipt.Evidence.Single(item => item.Kind == "WorkbookReadbackRejected");
                Require(inspected.State == GoalExecutionState.NeedsVerification && !failure.Succeeded &&
                    failure.DeliveryDispatch?.RequestMessageId == rejected.Goal && failure.CouncilRunId == receipt.CouncilRunId &&
                    receipt.Evidence.All(item => item.WorkbookExecution is null && item.Kind != "PublisherDocumentCreationOutcome"),
                    "the failed readback was duplicated, misattributed or credited as delivery");
            }
        }
        Require(!(bool)Call(deliveries, "VerifyWorkbookFile", rejected.Goal, wrongFile)! &&
            rejectedAttempt == (ZergAttempt)Call(deliveries, "ReadRejectedGoalWorkbook", rejected.Goal, Peer, session)!,
            "replaying a rejected file changed the original attempt");
        Console.WriteLine("Passed rejected worksheet recovery before and after the matching dispatch, without a verified Goal.");

        var unreadable = await PrepareAsync();
        await MarkDispatchedAsync(unreadable.Deferred, unreadable.Goal);
        VerifyBytes(unreadable.Goal);
        var userData = services.GetRequiredService<ILocalGptApplicationPathService>().GetLayout().UserDataRoot;
        var proofFile = Path.Combine(userData, "OneWire", "PublisherDocumentDeliveries", $"{unreadable.Goal:N}.delivery");
        var protectedProof = await File.ReadAllBytesAsync(proofFile, token);
        var damagedProof = protectedProof.ToArray();
        damagedProof[^1] ^= 0x80;

        await using (var scope = services.CreateAsyncScope())
        {
            var goals = scope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
            var controller = new GoalExecutionController(goals, NullLogger<GoalExecutionController>.Instance);
            async Task ConfirmPendingAsync(string control)
            {
                var response = await controller.InspectAsync(unreadable.Goal, token);
                Require(response is IStatusCodeHttpResult { StatusCode: 200 } &&
                    response is IValueHttpResult { Value: GoalExecutionCheckpoint { State: GoalExecutionState.NeedsVerification } checkpoint } &&
                    checkpoint.Receipts.Single().Evidence is [{ Kind: "ApprovalGatedRequestPending" }],
                    $"{control} did not retain the old pending checkpoint with HTTP 200");
            }

            try
            {
                await File.WriteAllBytesAsync(proofFile, damagedProof, token);
                await ConfirmPendingAsync("Invalid ciphertext");
                File.Delete(proofFile);
                Directory.CreateDirectory(proofFile);
                await ConfirmPendingAsync("Unreadable file path");
            }
            finally
            {
                if (Directory.Exists(proofFile))
                    Directory.Delete(proofFile);
                await File.WriteAllBytesAsync(proofFile, protectedProof, CancellationToken.None);
            }
            var completed = (await goals.GetCheckpointAsync(unreadable.Goal, token))!;
            Require(completed.State == GoalExecutionState.Completed,
                "restored readable proof did not complete the exact pending goal");
            var savedExecution = completed.Receipts.Single().Evidence.Single(item => item.WorkbookExecution is not null).WorkbookExecution;
            completed.State = completed.Receipts.Single().State = GoalExecutionState.NeedsVerification;
            try
            {
                await File.WriteAllBytesAsync(proofFile, damagedProof, token);
                await (Task)Call(goals, "RefreshApprovalGatedRequestsAsync", completed, token, null)!;
                Require(completed.State == GoalExecutionState.NeedsVerification,
                    "a retained execution without a readable protected receipt completed a pending Goal");
            }
            finally
            {
                await File.WriteAllBytesAsync(proofFile, protectedProof, CancellationToken.None);
            }
            await (Task)Call(goals, "RefreshApprovalGatedRequestsAsync", completed, token, null)!;
            Require(completed.State == GoalExecutionState.Completed &&
                completed.Receipts.Single().Evidence.Single(item => item.WorkbookExecution is not null).WorkbookExecution == savedExecution,
                "rechecking the restored receipt changed or duplicated the saved execution");
        }

        var firstFile = await PrepareAsync();
        var firstDispatch = await PrepareAsync();
        var wrongPeer = await PrepareAsync("unrelated-peer");
        var other = await PrepareAsync();
        var wrongDispatch = await PrepareAsync(otherDispatch: other.Goal);
        await hosted.StartAsync(token);
        try
        {
            VerifyBytes(firstFile.Goal);
            await MarkDispatchedAsync(firstDispatch.Deferred, firstDispatch.Goal);
            Require((await ledger.LoadAsync(firstFile.Goal, token))?.State == GoalExecutionState.NeedsVerification &&
                    (await ledger.LoadAsync(firstDispatch.Goal, token))?.State == GoalExecutionState.NeedsVerification,
                "a single half of the exact evidence completed a Goal");
            await MarkDispatchedAsync(firstFile.Deferred, firstFile.Goal);
            VerifyBytes(firstDispatch.Goal);
            VerifyBytes(wrongPeer.Goal);
            await MarkDispatchedAsync(wrongPeer.Deferred, wrongPeer.Goal);
            VerifyBytes(wrongDispatch.Goal);
            VerifyBytes(other.Goal);
            await MarkDispatchedAsync(wrongDispatch.Deferred, other.Goal);
            await WaitForCompletedAsync(firstFile.Goal);
            await WaitForCompletedAsync(firstDispatch.Goal);

            await using var scope = services.CreateAsyncScope();
            var goals = scope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
            // Normal refresh must not claim another Goal's genuine protected receipt on the same editor.
            var unrelated = (await ledger.LoadAsync(wrongDispatch.Goal, token))!;
            await (Task)Call(goals, "RefreshApprovalGatedRequestsAsync", unrelated, token, null)!;
            Require(unrelated.State == GoalExecutionState.NeedsVerification &&
                unrelated.Receipts.Single().Evidence.All(item => item.WorkbookExecution is null &&
                    item.Kind != "PublisherDocumentCreationOutcome"), "a different verified operation was claimed");
            await MarkDispatchedAsync(other.Deferred, other.Goal);
            await WaitForCompletedAsync(other.Goal);
            foreach (var goal in new[] { firstFile.Goal, firstDispatch.Goal, cold.Goal, other.Goal })
            {
                var checkpoint = await goals.GetCheckpointAsync(goal, token);
                Require(checkpoint?.Receipts.Single().Evidence.Count(item => item.Kind == "PublisherDocumentCreationOutcome") == 1 &&
                    checkpoint.Receipts.Single().State == GoalExecutionState.Completed &&
                    checkpoint.Receipts.Single().Evidence.All(item => item.Kind != "ApprovalGatedRequestPending"),
                    "verified Goal lost exact or duplicate-free evidence");
                var step = checkpoint!.Receipts.Single();
                var execution = step.Evidence.Single(item => item.Kind == "PublisherDocumentCreationOutcome").WorkbookExecution;
                Require(execution is { Decision: { AttemptLimit: 1 }, Attempt: { Stage: "readback", State: "verified", FinishedUtc: not null } } &&
                    execution.Decision.Id == goal && execution.Decision.Contract.Id == goal && execution.Attempt.Id == goal &&
                    execution.Attempt.DecisionId == execution.Decision.Id && execution.Attempt.CouncilRunId == step.CouncilRunId &&
                    execution.Decision.Contract.Consumer == Peer && execution.Decision.Contract.Capability == Capability &&
                    execution.Decision.Contract.ExpectedWorksheetSha256?.Length == 64 &&
                    execution.Decision.Contract.InputSha256 == (string)Call(new AcornWorkbookPolicy(), "Hash", workbook)! &&
                    execution.FileSha256 == Convert.ToHexString(SHA256.HashData(workbookBytes)) && execution.ObjectId == objectIds[goal],
                    "the Goal lost the ACORN decision, ZERG attempt or native delivery binding");
                var reopened = (await ledger.LoadAsync(goal, token))!;
                Require(reopened.Receipts.Single().Evidence.Single(item => item.WorkbookExecution is not null).WorkbookExecution == execution &&
                    !JsonSerializer.Serialize(execution).Contains("Cedar", StringComparison.Ordinal),
                    "the reopened Goal changed the execution or retained cell text");
            }
            Require((await goals.GetCheckpointAsync(wrongPeer.Goal, token))?.State == GoalExecutionState.NeedsVerification &&
                    (await goals.GetCheckpointAsync(wrongDispatch.Goal, token))?.State == GoalExecutionState.NeedsVerification,
                "unrelated receipts must not complete a workbook Goal");
        }
        finally
        {
            await hosted.StopAsync(CancellationToken.None);
        }
        Console.WriteLine("Passed cold workbook Goal read, both exact verification/dispatch orders, unreadable-proof HTTP 200, and wrong peer and operation controls.");
        Console.WriteLine("Passed durable ACORN decision, ZERG attempt and exact workbook receipt linkage across Goal recovery.");
    }

    private object? Call(object target, string name, params object?[] args) =>
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

    private void Require(bool expected, string message)
    {
        if (!expected) throw new InvalidOperationException(message);
    }
}
