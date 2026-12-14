using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

internal sealed class CouncilMemoryPreferences : IGoalExecutionService
{
    private GoalExecutionRequest? captured;

    internal async Task VerifyAsync(IServiceProvider services, string peerId)
    {
        using var scope = services.CreateScope();
        var source = scope.ServiceProvider;
        var codec = source.GetRequiredService<IOneWireEnvelopeCodec>();
        var security = source.GetRequiredService<IOneWireRuntimeSecurityService>();
        var goals = source.GetRequiredService<IGoalExecutionService>();
        var create = goals.GetType().GetMethod("CreateCheckpoint", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var ledger = source.GetRequiredService<IGoalExecutionLedgerService>();
        foreach (var (json, include, save) in new[]
        {
            ("""{"IncludeMemory":true,"SaveToMemory":false}""", true, false),
            ("""{"includeMemory":false,"saveToMemory":true}""", false, true),
            ("""{"IncludeMemory":true,"SaveToMemory":true}""", true, true),
            ("""{"IncludeMemory":false,"SaveToMemory":false}""", false, false),
            ("""{"SaveToMemory":true}""", false, true),
            ("""{"IncludeMemory":true}""", true, false),
            ("{}", false, false)
        })
        {
            var envelope = new OneWireEnvelope
            {
                SourcePeerId = peerId, TargetPeerId = peerId, MessageType = OneWireMessageType.CouncilRequest,
                CapabilityKey = "council.run", Properties = new() { ["CouncilRequest"] = JsonSerializer.Deserialize<JsonElement>(json) }
            };
            await security.ProtectOutgoingAsync(envelope);
            var received = codec.DeserializeAndValidate(codec.Serialize(envelope));
            await security.UnprotectIncomingAsync(received);
            await CaptureAsync(source, received, CancellationToken.None);
            if (captured is null || captured.CouncilRequest.IncludeMemory != include || captured.CouncilRequest.SaveToMemory != save)
                throw new InvalidOperationException("The receiver changed the signed memory preferences.");
            var checkpoint = (GoalExecutionCheckpoint)create.Invoke(goals, [captured, new GoalExecutionResult()])!;
            await ledger.SaveAsync(checkpoint);
            var reopened = await ledger.LoadAsync(checkpoint.GoalId);
            if (reopened is not { PeerMemoryPreferencesCaptured: true } || reopened.SaveToMemory != save || reopened.IncludeMemory != include)
                throw new InvalidOperationException("Goal recovery lost the original memory preferences.");
        }

        foreach (var (peer, correlation, expected) in new[] { (peerId, "", false), ("", Guid.NewGuid().ToString(), false), ("", "", true) })
        {
            var legacy = new GoalExecutionCheckpoint { GoalId = Guid.NewGuid(), RequestingPeerId = peer, OneWireCorrelationId = correlation };
            await ledger.SaveAsync(legacy);
            var reopened = await ledger.LoadAsync(legacy.GoalId);
            if (reopened is null || reopened.IncludeMemory != expected || reopened.SaveToMemory != expected)
                throw new InvalidOperationException("A legacy checkpoint restored an incorrect memory preference.");
        }
        Console.WriteLine("Passed seven signed remote memory choices and three legacy goal recovery cases.");
    }

    internal async Task<GoalExecutionRequest> CaptureAsync(IServiceProvider source, OneWireEnvelope received,
        CancellationToken token)
    {
        var codec = source.GetRequiredService<IOneWireEnvelopeCodec>();
        var dependencies = new ServiceCollection();
        dependencies.AddSingleton<IGoalExecutionService>(this);
        dependencies.AddSingleton(source.GetRequiredService<PublisherMediaDeliveryService>());
        dependencies.AddSingleton(source.GetRequiredService<ICouncilLiveSessionService>());
        using var testScope = dependencies.BuildServiceProvider();
        var executor = new OneWireOperationExecutor(testScope.GetRequiredService<IServiceScopeFactory>(),
            codec, source.GetRequiredService<ILocalGptVocabularyService>(), source.GetRequiredService<ILogger<OneWireOperationExecutor>>());
        captured = null;
        await executor.ExecuteAsync(new OneWireWorkItem
        {
            Request = received, SourcePeerId = received.SourcePeerId, CorrelationId = received.CorrelationId,
            RequestType = received.MessageType, CapabilityKey = received.CapabilityKey
        }, token);
        return captured ?? throw new InvalidOperationException("The signed request did not reach Goal capture.");
    }

    public Task<GoalExecutionResult> ExecuteAsync(GoalExecutionRequest request, CancellationToken cancellationToken = default)
    {
        captured = request;
        return Task.FromResult(new GoalExecutionResult { CouncilResult = new MultiModelCouncilResult() });
    }

    public Task<GoalExecutionResult> PlanAsync(GoalExecutionRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<NutsWorkbookReport> CheckWorkbookAsync(NutsWorkbookCheck request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<WorkbookDeliveryEvidence?> GetWorkbookEvidenceAsync(Guid goalId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<GoalExecutionCheckpoint?> GetCheckpointAsync(Guid goalId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<GoalExecutionResult> ResumeAsync(Guid goalId, bool confirmInterruptedRetry, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<GoalExecutionResult> ContinueWithNewObjectiveAsync(Guid goalId, string? objective, int additionalRounds, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
