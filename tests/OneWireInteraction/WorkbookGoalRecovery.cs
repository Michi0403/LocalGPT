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

internal sealed class WorkbookGoalRecovery
{
    private const string Capability = "publisher.document.create";
    private const string Peer = "publisher-workbook-test";
    private const string Broker = "organic.plugin.invoke";

    public async Task VerifyAsync(IServiceProvider services)
    {
        await using (var startup = services.CreateAsyncScope())
            await startup.ServiceProvider.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        var deferred = (DeferredDxAiInvocationService)services.GetRequiredService<IDeferredDxAiInvocationService>();
        var deliveries = services.GetRequiredService<PublisherDocumentDeliveryStore>();
        var ledger = services.GetRequiredService<IGoalExecutionLedgerService>();
        var hosted = services.GetRequiredService<WorkbookGoalReconciliationService>();
        var vocabulary = services.GetRequiredService<ILocalGptVocabularyService>().Get();
        var session = Guid.NewGuid();
        var workbook = JsonSerializer.SerializeToElement(new { sheetName = "Packing", rows = new object[][] { ["Item", "Quantity"], ["Cedar", 9] } });
        var workbookBytes = "isolated workbook bytes"u8.ToArray();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var token = limit.Token;

        async Task<(Guid Goal, Guid Deferred)> PrepareAsync(string checkpointPeer = Peer, Guid? otherDispatch = null)
        {
            var goal = Guid.NewGuid();
            var run = Guid.NewGuid();
            var payload = JsonSerializer.SerializeToElement(new { kind = "spreadsheet", sessionId = session, title = "Packing", page = 1, workbook });
            var parameters = JsonSerializer.Serialize(new { peerId = Peer, capabilityKey = Capability, payload });
            var request = new OneWireEnvelope
            {
                MessageId = goal, CorrelationId = goal, SourcePeerId = "localgpt", TargetPeerId = Peer,
                CapabilityKey = Capability, MessageType = OneWireMessageType.Invoke, Properties = new() { ["Parameters"] = payload }
            };
            Call(deliveries, "RecordApprovedWorkbook", Peer, request, null);
            var contentHash = (string)Call(new AcornWorkbookPolicy(), "Hash", workbook)!;
            var receipt = JsonSerializer.SerializeToElement(new
            {
                RequestMessageId = goal, CorrelationId = goal, PeerId = "localgpt",
                RequestedSessionId = session, SessionId = session, PublicationId = Guid.NewGuid(),
                PageId = Guid.NewGuid(), ObjectId = Guid.NewGuid(), Kind = "spreadsheet", Page = 1, Presentation = "visible",
                Workbook = new
                {
                    Verifier = "publisherstudio.xlsx-typed-v1", SheetName = "Packing", RowCount = 2,
                    ColumnCount = 2, PopulatedCellCount = 4, FormulaCount = 0, ContentSha256 = contentHash,
                    Sha256 = Convert.ToHexString(SHA256.HashData(workbookBytes))
                }
            });
            var response = new OneWireEnvelope
            {
                SourcePeerId = Peer, TargetPeerId = "localgpt", MessageType = OneWireMessageType.WorkResult,
                CorrelationId = goal, ReplyToMessageId = goal, CapabilityKey = Capability,
                SecurityMode = OneWireSecurityMode.EncryptedAndSigned
            };
            Require((bool)Call(deliveries, "TryRecordResult", Peer, response, receipt)!, "could not record isolated verified-workbook receipt");
            await ledger.SaveAsync(new GoalExecutionCheckpoint
            {
                GoalId = goal, RequestingPeerId = checkpointPeer, RequiredCapabilities = [Capability],
                ExternalProjectContextJson = JsonSerializer.Serialize(new { SessionId = session, WorkbookDeliveryBoundary = "VerifiedTypedWorkbook" }),
                State = GoalExecutionState.NeedsVerification, Steps = [new GoalExecutionPlanStep { Key = "workbook" }],
                Receipts = [new GoalExecutionStepReceipt
                {
                    StepKey = "workbook", CouncilRunId = run, State = GoalExecutionState.NeedsVerification, Answer = "Packing",
                    Evidence = [new GoalExecutionEvidence { Kind = "ApprovalGatedRequestPending", CapabilityKey = Capability, CouncilRunId = run }]
                }]
            }, token);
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
        VerifyBytes(cold.Goal);
        await using (var scope = services.CreateAsyncScope())
        {
            var goals = scope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
            Require((await goals.GetCheckpointAsync(cold.Goal, token))?.State == GoalExecutionState.Completed, "cold checkpoint read did not reconcile");
        }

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
            Require((await goals.GetCheckpointAsync(unreadable.Goal, token))?.State == GoalExecutionState.Completed,
                "restored readable proof did not complete the exact pending goal");
        }

        var firstFile = await PrepareAsync();
        var firstDispatch = await PrepareAsync();
        var wrongPeer = await PrepareAsync("unrelated-peer");
        var wrongOperation = Guid.NewGuid();
        var wrongDispatch = await PrepareAsync(otherDispatch: wrongOperation);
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
            await MarkDispatchedAsync(wrongDispatch.Deferred, wrongOperation);
            await WaitForCompletedAsync(firstFile.Goal);
            await WaitForCompletedAsync(firstDispatch.Goal);

            await using var scope = services.CreateAsyncScope();
            var goals = scope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
            foreach (var goal in new[] { firstFile.Goal, firstDispatch.Goal, cold.Goal })
            {
                var checkpoint = await goals.GetCheckpointAsync(goal, token);
                Require(checkpoint?.Receipts.Single().Evidence.Count(item => item.Kind == "PublisherDocumentCreationOutcome") == 1 &&
                    checkpoint.Receipts.Single().State == GoalExecutionState.Completed &&
                    checkpoint.Receipts.Single().Evidence.All(item => item.Kind != "ApprovalGatedRequestPending"),
                    "verified Goal lost exact or duplicate-free evidence");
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
    }

    private object? Call(object target, string name, params object?[] args) =>
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

    private void Require(bool expected, string message)
    {
        if (!expected) throw new InvalidOperationException(message);
    }
}
