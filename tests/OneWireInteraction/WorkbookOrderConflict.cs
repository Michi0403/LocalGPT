using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    // Use PublisherStudio's unmodified editor context. Reverse only the author's data rows.
    private async Task<(Guid Goal, NutsWorkbookFamily Control)> ExerciseOrderConflictAsync(
        IServiceProvider services, ReceiverFixture paired, bool memory, CancellationToken token)
    {
        using var context = JsonDocument.Parse(paired.BalanceContext!);
        var movements = context.RootElement.GetProperty("WorkbookBalanceRows");
        Require(movements.GetArrayLength() == 2 && movements[0][0].ValueEquals("Acorn North") &&
            movements[1][0].ValueEquals("Chipmunk"), "unexpected editor fixture");
        var prompt = "Keep exactly this order [\"Chipmunk\",\"Acorn North\"]. Ask if the orders conflict.\n" + movements.GetRawText();
        var rows = paired.Workbook.GetProperty("rows");
        var answer = JsonSerializer.Serialize(new
        {
            sheetName = paired.Workbook.GetProperty("sheetName"),
            rows = new[] { rows[0], rows[2], rows[1], rows[3] }
        });
        var goal = Guid.NewGuid();
        var input = new GoalExecutionRequest
        {
            RequiredCapabilities = [Capability],
            CouncilRequest = new MultiModelCouncilRequest
            {
                RunId = goal, Prompt = prompt, GoalText = prompt, SaveToMemory = memory, IncludeMemory = false,
                ExternalProjectContextJson = paired.BalanceContext!
            }
        };
        typeof(GoalExecutionRequest).GetProperty("RequestingPeerId", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(input, Peer);
        await HoldOrderAsync(services, input, answer, Peer, token);
        return (goal, new("order-control", DigestOrder(prompt.Replace('\n', ' ').ToUpperInvariant()), true, null,
            Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(movements)))));
    }

    private static string DigestOrder(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private async Task HoldOrderAsync(IServiceProvider services, GoalExecutionRequest input, string answer,
        string expectedPeer, CancellationToken token)
    {
        var goal = input.CouncilRequest.RunId;
        var prompt = input.CouncilRequest.Prompt;
        var run = Guid.NewGuid();
        var capture = new ReviewCapture(services.GetRequiredService<IAmbientLocalGptContext>(), run, goal);
        await using var review = new ServiceCollection()
            .AddSingleton(services.GetRequiredService<AcornWorkbookPolicy>())
            .AddSingleton(services.GetRequiredService<CouncilLearningCandidateService>())
            .AddSingleton(services.GetRequiredService<IAmbientLocalGptContext>())
            .AddSingleton<IDxAiFunctionRegistry>(capture).BuildServiceProvider();
        var goals = ActivatorUtilities.CreateInstance<GoalExecutionService>(services, review.GetRequiredService<IServiceScopeFactory>());
        var plan = new GoalExecutionResult { GoalText = prompt, PlanSteps = [new GoalExecutionPlanStep { Key = "workbook" }] };
        var checkpoint = (GoalExecutionCheckpoint)Call(goals, "CreateCheckpoint", input, plan)!;
        checkpoint.Receipts.Add(new GoalExecutionStepReceipt
        {
            StepKey = "workbook", CouncilRunId = run, State = GoalExecutionState.Running, Answer = answer
        });
        var result = new MultiModelCouncilResult { RunId = run, FinalAnswer = answer };
        Task<bool> Handoff(GoalExecutionCheckpoint record) => (Task<bool>)Call(goals, "RequestWorkbookHandoffAsync",
            record, input.CouncilRequest, result, token)!;
        Require(!await Handoff(checkpoint), "conflicting order requested approval");
        var ledger = services.GetRequiredService<IGoalExecutionLedgerService>();
        var restored = await ledger.LoadAsync(goal, token) ?? throw new InvalidDataException("missing order conflict");
        var step = restored.Receipts.Single();
        var evidence = step.Evidence.Single();
        Require(restored.RequestingPeerId == expectedPeer && restored.ExternalProjectContextJson == input.CouncilRequest.ExternalProjectContextJson &&
            restored.OneWireCorrelationId == input.CouncilRequest.OneWireCorrelationId && step.Answer == answer &&
            evidence is { Kind: "WorkbookBalanceCheck", Succeeded: false, DeliveryDispatch: null, WorkbookExecution: null,
                BalanceCheck: { ReviewSha256: null, ChangedCells.Length: 0 } check } &&
            evidence.CouncilRunId == run && check.ContextSha256 == DigestOrder(restored.ExternalProjectContextJson) &&
            check.AnswerSha256 == DigestOrder(answer),
            "the hold did not bind the editor context and original answer");
        var state = new GoalKeyaccountReview { Complete = true, NextObjective = "repeat" };
        Call(goals, "ApplyApprovalGatedDeliveryRule", restored, state);
        Require(state.NeedsHumanReview && !state.Complete && state.NextObjective.Length == 0 &&
            !await Handoff(restored) && capture.Payload.ValueKind == JsonValueKind.Undefined &&
            (await ledger.LoadAsync(goal, token))!.Receipts.Single().Evidence.Count == 1,
            "a hold allowed a retry or generated duplicate evidence");
    }
}
