using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

internal static class ManifestAdmissionReceipts
{
    internal static async Task VerifyAsync(TestFactory factory, CouncilLearningCandidateService learning,
        ILocalGptRuntimePolicyDataService runtime)
    {
        const string evaluator = "council.source-manifest.admission";
        const string role = "Architect";
        var scope = new NutsPolicyScope("Codex testing", role, Guid.NewGuid(), Guid.NewGuid(), evaluator, "1");
        var projects = new ProjectArchitectureService(factory, DispatchProxy.Create<IDatabaseInitializationService, ManifestTestContext>(),
            NullLogger<ProjectArchitectureService>.Instance);
        var workflow = new CodeGenerationWorkflowService(factory, null!, null!, null!, projects,
            DispatchProxy.Create<IHumanCollaborationService, ManifestTestContext>(), null!, runtime,
            null!, null!, null!, NullLogger<CodeGenerationWorkflowService>.Instance);
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var jsonType = typeof(CodeGenerationWorkflowService).Assembly.GetType("LocalGPT.Services.Helpers.DxAiFunctionJsonService", true)!;
        var json = (IDxAiFunctionJsonService)ActivatorUtilities.CreateInstance(services, jsonType);
        var ambient = DispatchProxy.Create<IAmbientLocalGptContext, ManifestTestContext>();
        var begin = new CreateCodeGenerationReviewFunction(json, workflow, ambient, services, NullLogger<CreateCodeGenerationReviewFunction>.Instance);
        var observe = typeof(CouncilLearningCandidateService).GetMethod("ObserveManifestAdmissionAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var dataset = new List<NutsDatasetSelection>();
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        for (var index = 0; index < 3; index++)
        {
            var route = new ProviderModelReference { ModelName = index == 1 ? "B" : "A", ProviderName = "Fixture",
                Endpoint = "http://localhost:3001", IsReachable = true, RevisionDigest = "tested-" + (index == 1 ? "B" : "A") };
            var run = new MultiModelCouncilResult { RunId = Guid.NewGuid(), ProjectId = scope.ProjectId, ProjectRevisionId = scope.ProjectRevisionId,
                CouncilTeamKey = scope.TeamKey, ModelSelections = [route] };
            var family = "Codex testing admission " + index;
            var request = new MultiModelCouncilRequest { Prompt = family, SaveToMemory = true };
            ((ManifestTestContext)(object)ambient).RunId = run.RunId;
            // Both inputs are JSON objects. Only one proposes a valid review output kind.
            var input = new DxAiFunctionInvocationRequest { Parameters = JsonSerializer.SerializeToElement(new
            {
                draftOperation = "begin", goal = family, title = family, draftWorkspaceMode = "ReviewedSourceDraft",
                draftManifest = new Dictionary<string, string> { ["app.py"] = "Create the requested file." },
                outputs = new[] { new { kind = index == 1 ? "Unsupported" : "SourceFiles", relativeDirectory = "." } }
            }) };
            var step = new MultiModelCouncilStep { Role = role, Phase = "Plan", Round = 1, ModelName = route.SelectionKey,
                ProviderName = route.ProviderName, ProviderEndpoint = route.Endpoint, ProviderModelName = route.ModelName,
                VisibleContent = input.Parameters.GetRawText() };
            async Task<CouncilLearningEvidence> ObserveAsync(DxAiFunctionInvocationResult outcome, CodeGenerationDraftProgress? saved,
                bool? expected, bool dispatched = true)
            {
                // Supply the outer registry metadata to this isolated handler-level test.
                outcome.FunctionName = "codegen.review.create";
                outcome.HandlerDispatched = dispatched;
                await (Task)observe.Invoke(learning, [request, run, step, outcome, saved, CancellationToken.None])!;
                var row = (await learning.GetEvidenceAsync()).Single(item => item.RunId == run.RunId &&
                    item.Round == step.Round && item.Evaluator == evaluator);
                if (row.Passed != expected || row.EvaluatorRevision != "1" || row.ProjectId != scope.ProjectId ||
                    row.ProjectRevisionId != scope.ProjectRevisionId || row.RouteKey != route.SelectionKey ||
                    row.ModelRevision != route.RevisionDigest)
                    throw new InvalidOperationException($"Unexpected manifest admission at round {step.Round}.");
                step.Round++;
                return row;
            }
            var created = await begin.InvokeAsync(input);
            var saved = await workflow.GetCouncilDraftProgressAsync(run.RunId, default);
            var row = await ObserveAsync(created, saved, index != 1);
            dataset.Add(new(row.Id, family, index == 2));
            if (index != 0) continue;

            var replay = await begin.InvokeAsync(input);
            if (replay.Value is not CodeGenerationDraftWorkStatus { CreatedManifestSha256: null } ||
                JsonSerializer.Serialize(created.Value).Contains("CreatedManifestSha256", StringComparison.Ordinal))
                throw new InvalidOperationException("The private insertion receipt leaked or a replay claimed a new insertion.");
            await ObserveAsync(replay, saved, null);
            await ObserveAsync(created, saved! with { ManifestSha256 = new string('0', 64) }, null);
            await ObserveAsync(created, saved with { ReviewId = Guid.NewGuid() }, null);
            await ObserveAsync(created, null, null);
            await ObserveAsync(new() { Status = "InvalidParameters" }, saved, null);
            await ObserveAsync(new() { Status = "ApprovalPending" }, null, null, dispatched: false);
            await ObserveAsync(new() { Status = "Failed" }, null, null);
        }
        var candidates = await learning.GetCandidatesAsync();
        if (!candidates.Any(candidate => candidate.Evidence.Any(row => row.Evaluator == evaluator && row.Passed == false)))
            throw new InvalidOperationException("An attributable draft rejection did not reach the candidate panel.");
        var policies = new NutsNeuralPolicyService(factory, learning, new NutsNeuralRanker(), new NutsTransferEvaluation(), new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        var train = new NutsNeuralPolicyFunction(policies, json);
        var command = new DxAiFunctionInvocationRequest { RequestedBy = "Codex testing", OperationId = Guid.NewGuid(),
            Parameters = JsonSerializer.SerializeToElement(new { action = "train", scope, dataset,
                recipe = new NutsTrainingRecipe(3, 5, .1, 25) }, options) };
        if ((await train.InvokeAsync(command)).Succeeded)
            throw new InvalidOperationException("An unconfirmed training command succeeded.");
        command.UserConfirmed = true;
        var trained = await train.InvokeAsync(command);
        if (!trained.Succeeded || trained.Value is not JsonElement value || value.GetProperty("Status").GetString() != "Trained candidate")
            throw new InvalidOperationException("The ordinary training command rejected the versioned admission receipts: " + trained.Error);
    }
}

public class ManifestTestContext : DispatchProxy
{
    public Guid RunId { get; set; }
    protected override object Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
    {
        "InitializeAsync" => Task.CompletedTask,
        "GetSourcePlanningDecisionsAsync" => Task.FromResult<IReadOnlyList<CouncilSourceHumanDecision>>([]),
        "get_Current" => new AmbientLocalGptContextSnapshot("fixture", "Test", "Codex testing", CouncilRunId: RunId),
        _ => throw new NotSupportedException(method?.Name)
    };
}
