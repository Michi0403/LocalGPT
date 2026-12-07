using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.Council;
using Microsoft.Extensions.DependencyInjection;

internal static class CouncilResultDisposition
{
    public static async Task VerifyAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var council = scope.ServiceProvider.GetRequiredService<IMultiModelCouncilService>();
        var result = await council.RunAsync(new MultiModelCouncilRequest
        {
            Prompt = "Codex testing. Check the disposition of an unavailable route.",
            SaveToMemory = false,
            ModelSelections = [new ProviderModelReference
            {
                ProviderKind = "Ollama", Endpoint = "http://127.0.0.1:1", ModelName = "fixture-missing"
            }]
        });
        var received = JsonSerializer.Deserialize<MultiModelCouncilResult>(JsonSerializer.Serialize(result))!;
        if (received.FailureCode != MultiModelCouncilResult.ParticipantSelectionFailed ||
            received.Steps.Count != 0 || !received.FinalAnswer.Contains("fixture-missing", StringComparison.Ordinal))
            throw new InvalidOperationException("The native failure did not survive the result payload.");
        Expect(received, GoalExecutionState.Failed);
        var spool = scope.ServiceProvider.GetRequiredService<ICouncilSpoolerService>();
        if (result.MemoryConversationId.HasValue || spool.GetSnapshot(result.RunId) is null)
            throw new InvalidOperationException("Chat could not rejoin a memory-off Council from its spool.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (true)
        {
            using var reopened = ActivatorUtilities.CreateInstance<CouncilSpoolerService>(scope.ServiceProvider);
            if (reopened.GetSnapshot(result.RunId) is not null) break;
            await Task.Delay(150, deadline.Token);
        }
        Expect(received, GoalExecutionState.Failed, verifiedArtifact: true);

        var legacy = JsonSerializer.Deserialize<MultiModelCouncilResult>("""{"FinalAnswer":"QA answer"}""")!;
        Expect(legacy, GoalExecutionState.Completed);
        Expect(legacy, GoalExecutionState.NeedsVerification, needsVerification: true);
        legacy.Steps.Add(new MultiModelCouncilStep { Error = "QA participant failure" });
        Expect(legacy, GoalExecutionState.Failed);
        Console.WriteLine("Passed native unavailable-route rejection, result serialization, and goal receipt disposition including legacy controls.");
    }

    private static void Expect(MultiModelCouncilResult result, GoalExecutionState expected,
        bool verifiedArtifact = false, bool needsVerification = false)
    {
        var actual = result.GetGoalReceiptState(verifiedArtifact, verifiedArtifact, needsVerification);
        if (actual != expected)
            throw new InvalidOperationException($"Expected {expected} for the Council result, received {actual}.");
    }
}
