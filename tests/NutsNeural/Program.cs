using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

// Test-only event fixtures exercise the application service/EF journal. They measure no Council or guest capability.
var path = Path.Combine(Path.GetTempPath(), $"codex-testing-nuts-{Guid.NewGuid():N}.sqlite");
try
{
    var factory = new TestFactory(path);
    using (var creation = factory.CreateDbContext()) creation.Database.EnsureCreated();
    var runtime = DispatchProxy.Create<ILocalGptRuntimePolicyDataService, TestRuntime>();
    var evidence = new CouncilLearningCandidateService(factory, runtime, NullLogger<CouncilLearningCandidateService>.Instance);
    NutsNeuralPolicyService Open() => new(factory, evidence, new NutsNeuralRanker(), new NutsTransferEvaluation());
    var policies = Open();
    var json = DispatchProxy.Create<IDxAiFunctionJsonService, TestJson>();
    var scope = new NutsPolicyScope("Codex testing", "Author", Guid.NewGuid(), Guid.NewGuid(), "council.source-manifest.json", "1");
    var team = new OrganicCouncilTeamDefinition { Key = scope.TeamKey };
    var models = new[] { "A", "B" }.Select(name => new ProviderModelReference
    {
        ModelName = name, ProviderName = "Codex testing", Endpoint = "http://localhost:55102",
        IsReachable = true, RevisionDigest = "fixture-" + name
    }).ToList();
    var routes = models.Select(x => x.SelectionKey).ToArray();
    string Digest(string value) => evidence.ComputePromptSha256(value);
    CouncilLearningEvidence Source(string id, Guid run, int route, bool? passed, string task) => new()
    {
        Id = id, RunId = run, CandidateId = "test", TeamKey = scope.TeamKey, Role = scope.Role, RouteKey = routes[route],
        ModelRevision = models[route].RevisionDigest, ProjectId = scope.ProjectId, ProjectRevisionId = scope.ProjectRevisionId,
        Evaluator = scope.Evaluator, EvaluatorRevision = "1", EvidenceKind = "StructuredResponse", Passed = passed,
        PromptSha256 = Digest(task), SourceSha256 = Digest(id), ObservedUtc = DateTime.UtcNow
    };
    void Persist(CouncilLearningEvidence receipt)
    {
        using var db = factory.CreateDbContext();
        db.CouncilLearningEvidence.Add(receipt);
        db.SaveChanges();
    }
    void Check(bool success, string reason) { if (!success) throw new InvalidOperationException(reason); }
    var prompts = new CouncilTextService(null!, null!, runtime, NullLogger<CouncilTextService>.Instance);
    foreach (var compact in new[] { false, true })
    {
        string Introduction(string member, bool governed) => prompts.MultiModelCouncilServiceCreateCouncilSystemPrompt(
            member, [member], NullLogger.Instance, compact, governed);
        Check(Introduction(routes[0], true) == Introduction(routes[1], true) &&
            Introduction(routes[0], false) != Introduction(routes[1], false), "Role blinding changed the ordinary introduction or revealed the trial route.");
    }
    Task<DxAiFunctionInvocationResult> Act(object command, Guid? id = null, bool confirmed = true) =>
        new NutsNeuralPolicyFunction(policies, json).InvokeAsync(new()
        {
            Parameters = JsonSerializer.SerializeToElement(command, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            OperationId = id ?? Guid.NewGuid(), UserConfirmed = confirmed, RequestedBy = "Codex testing"
        });
    JsonElement Value(DxAiFunctionInvocationResult result) => result.Succeeded ? (JsonElement)result.Value! : throw new Exception(result.Error);
    async Task<JsonElement> Inspect(object query)
    {
        var result = await new NutsNeuralInspectFunction(policies, json).InvokeAsync(new()
        {
            Parameters = JsonSerializer.SerializeToElement(query, new JsonSerializerOptions(JsonSerializerDefaults.Web))
        });
        return result.Succeeded ? JsonSerializer.SerializeToElement(result.Value) : throw new InvalidOperationException(result.Error);
    }
    var rows = new List<NutsDatasetSelection>();
    for (int i = 0; i < 12; i++)
    {
        var id = "source-" + i;
        Persist(Source(id, Guid.NewGuid(), i % 2, i % 2 == 0, "Training task " + i));
        rows.Add(new(id, "training-" + i, i >= 10));
    }
    var recipe = new NutsTrainingRecipe(6, 50, .08, 94);
    var train = new { action = "train", scope, recipe, dataset = rows };
    Check(!(await Act(train, confirmed:false)).Succeeded, "Training proceeded without the approved request.");
    var approval = Guid.NewGuid();
    var candidate = Value(await Act(train, approval)).GetProperty("Revision").GetString()!;
    var manifest = await Inspect(new { scope, policy = candidate });
    Check(manifest.GetProperty("Examples").GetArrayLength() == rows.Count && manifest.GetProperty("Routes").GetArrayLength() == 2 &&
        manifest.GetProperty("OutputWeights").GetArrayLength() == recipe.HiddenUnits, "Operator could not inspect training provenance and persisted weights.");
    Check(Value(await Act(train, approval)).GetProperty("Revision").GetString() == candidate &&
        Value(await Act(train)).GetProperty("Revision").GetString() == candidate, "Training or replay was nondeterministic.");
    var crossed = rows.ToArray();
    crossed[^1] = crossed[^1] with { Family = crossed[0].Family };
    Check(!(await Act(new { action = "train", scope, recipe, dataset = crossed })).Succeeded, "Family leaked across splits.");
    crossed[^1] = crossed[^1] with { Family = "ＴＲＡＩＮＩＮＧ-0" };
    Check(!(await Act(new { action = "train", scope, recipe, dataset = crossed })).Succeeded, "Unicode-equivalent family crossed splits.");
    var resplit = rows.Select(x => x with { Validation = !x.Validation }).ToArray();
    Check(!(await Act(new { action = "train", scope, recipe, dataset = resplit })).Succeeded, "Historical partitions were reversed.");
    var invented = rows.Append(new("unattested", "missing", false)).ToArray();
    Check(!(await Act(new { action = "train", scope, recipe, dataset = invented })).Succeeded, "Invented receipt was accepted.");
    var request = new MultiModelCouncilRequest { ProjectId = scope.ProjectId, ProjectRevisionId = scope.ProjectRevisionId,
        ModelSelections = models, IncludeMemory = true, SaveToMemory = true };
    var selectionMethod = typeof(NutsNeuralPolicyService).GetMethod("Select", BindingFlags.Instance | BindingFlags.NonPublic)!;
    var sandboxMethod = typeof(NutsNeuralPolicyService).GetMethod("ObserveSandbox", BindingFlags.Instance | BindingFlags.NonPublic)!;
    (IReadOnlyList<string> Models, string Reason) Select(Guid id, string task)
    {
        request.Prompt = task;
        return ((IReadOnlyList<string>, string))selectionMethod.Invoke(policies, [request,
            new MultiModelCouncilResult { RunId = id }, team, scope.Role, routes, new[] { routes[1] }])!;
    }
    void Issue(SessionSandboxRunSnapshot packet) => sandboxMethod.Invoke(policies, [packet]);
    var probe = Guid.NewGuid();
    Select(probe, "Settings only");
    string conditions;
    using (var db = factory.CreateDbContext())
        conditions = JsonDocument.Parse(db.NutsNeuralRecords.Single(x => x.Kind == "selection").Payload).RootElement
            .GetProperty("ConditionsSha256").GetString()!;
    var families = Enumerable.Range(0,51).Select(i => new NutsFunctionalFamily("held-" + i, Digest("task " + i),
        i == 50, Digest("expected " + i))).ToArray();
    var trial = new NutsTrialSpecification(conditions, .25, 3, "fixture-issuer", "fixture-language", "fixture-runtime", families);
    var trialId = Guid.NewGuid();
    var freeze = new { action = "freeze", scope, policy = candidate, trial };
    Check(Value(await Act(freeze, trialId)).GetProperty("PlannedRuns").GetInt32() == 306, "Incomplete plan.");
    Check((await Inspect(new { scope, trialId, page = 1 })).GetProperty("Families").GetArrayLength() == 1, "Frozen trial contracts were not inspectable.");
    Check(!Value(await Act(new { action = "activate", scope, trialId })).GetProperty("Activated").GetBoolean(), "Missing trial activated.");
    var optOut = Guid.NewGuid();
    request.IncludeMemory = false;
    Check(Select(optOut, "task 0").Models.Single() == routes[1], "Opt-out used learned ranking.");
    request.IncludeMemory = true;
    using (var db = factory.CreateDbContext())
        Check(db.NutsNeuralRecords.Count(x => x.Kind == "selection") == 1, "Opt-out was journaled.");

    for (int family = 0; family < families.Length; family++)
    {
        for (int slot = 0; slot < 6; slot++)
        {
            var run = Guid.NewGuid();
            var task = "task " + family;
            var selected = Select(run, task);
            Check(Select(run, task).Reason == selected.Reason, "Replay allocated another slot.");
            var index = Array.IndexOf(routes, selected.Models.Single());
            var commit = Source("commit-" + run, run, index, null, task);
            commit.EvidenceKind = "CommittedSource";
            commit.Evaluator = "council.source.commit";
            commit.RelatedRouteKey = routes[index];
            commit.RelatedSourceSha256 = Digest("file " + run);
            commit.ExecutionConditionsSha256 = Digest("wire " + family);
            Persist(commit);
            var queue = new SessionSandboxRunSnapshot
            {
                RunId = Guid.NewGuid(), SessionId = run, ProjectId = scope.ProjectId,
                ProviderId = trial.SandboxProviderId, LanguageKey = trial.LanguageKey, Runtime = trial.Runtime, Status = "Queued",
                StartedUtc = DateTimeOffset.UtcNow, SourceSha256 = commit.RelatedSourceSha256,
                ExpectedOutputSha256 = families[family].ExpectedOutputSha256, OutputEvaluatorRevision = SessionSandboxRunSnapshot.StdoutEvaluatorRevision
            };
            if (family == 0 && slot == 0)
            {
                Issue(queue with { RunId = Guid.NewGuid(), SourceSha256 = Digest("unrelated") });
                Issue(queue with { RunId = Guid.NewGuid(), ExpectedOutputSha256 = Digest("oracle chosen after generation") });
                using var db = factory.CreateDbContext();
                Check(!db.NutsNeuralRecords.Any(x => x.Kind == "claim"), "A different source was admitted to a trial.");
            }
            Issue(queue);
            var terminal = queue with { Status = "Completed", CompletedUtc = DateTimeOffset.UtcNow, ExitCode = 0,
                ObservedOutputSha256 = index == 0 || families[family].NegativeControl ? queue.ExpectedOutputSha256 : Digest("incorrect") };
            Issue(terminal);
            Issue(terminal);
            if (family == 15 && slot == 0) policies = Open();
        }
    }
    // Introduce wire-input drift on one synthetic arm, then restore the unchanged positive control fixture.
    using (var db = factory.CreateDbContext())
    {
        var fixture = db.NutsNeuralRecords.First(x => x.Kind == "effect");
        var original = fixture.Payload;
        var changed = System.Text.Json.Nodes.JsonNode.Parse(original)!;
        changed["Binding"]!["InputConditionsSha256"] = Digest("changed provider inputs");
        fixture.Payload = changed.ToJsonString();
        await db.SaveChangesAsync();
        var drift = Value(await Act(new { action = "activate", scope, trialId }));
        Check(!drift.GetProperty("Activated").GetBoolean() && drift.GetProperty("FamiliesWithInputDrift").GetInt32() == 1,
            "The gate accepted arms with different authoring prompts.");
        fixture.Payload = original;
        await db.SaveChangesAsync();
    }
    var activated = Value(await Act(new { action = "activate", scope, trialId }));
    Check(activated.GetProperty("Activated").GetBoolean(), "The complete test-only comparison failed: " + activated);
    policies = Open();
    Check(Select(Guid.NewGuid(), "Unseen future task").Models.Single() == routes[0], "Activated weights did not survive reloading.");
    models[0].RevisionDigest += "-changed";
    Check(Select(Guid.NewGuid(), "Revision changed").Models.Single() == routes[1], "Stale route was ranked.");
    models[0].RevisionDigest = "fixture-A";
    var changedSource = Digest("replacement");
    using (var db = factory.CreateDbContext())
        await db.CouncilLearningEvidence.Where(x => x.Id == rows[0].EvidenceId).ExecuteUpdateAsync(set => set.SetProperty(x => x.SourceSha256, changedSource));
    Check(Select(Guid.NewGuid(), "Training source changed").Models.Single() == routes[1], "Superseded training source remained usable.");
    var rollbackId = Guid.NewGuid();
    var rollback = new { action = "rollback", scope, trialId };
    var first = Value(await Act(rollback, rollbackId));
    Check(first.GetRawText() == Value(await Act(rollback, rollbackId)).GetRawText(), "Rollback replay changed history.");
    policies = Open();
    Check(Select(Guid.NewGuid(), "After rollback").Models.Single() == routes[1], "Rollback did not persist.");
    Console.WriteLine("PASS Codex testing: SQLite trained weights, exact admission, held-out leakage, idempotency, opt-out, frozen trial, source/guest binding, activation, restart, invalidation and rollback. Fixture events only.");
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    File.Delete(path);
}

public class TestRuntime : DispatchProxy
{
    protected override object Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
    {
        "GetInt" => 1,
        "GetString" when (string?)args![0] == "CouncilParticipantSystemPromptTemplate" => "Your model is __LOCALGPT_MODEL_NAME__. Council roster: __LOCALGPT_COUNCIL_MEMBERS__.",
        "GetString" => "",
        _ => throw new NotSupportedException()
    };
}

public class TestJson : DispatchProxy
{
    protected override object Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
    {
        "Success" => new DxAiFunctionInvocationResult { Succeeded = true, Value = args![0] },
        "InvalidParameters" => new DxAiFunctionInvocationResult { Error = (string)args![0]! },
        _ => throw new NotSupportedException()
    };
}

sealed class TestFactory(string path) : IDbContextFactory<LocalGptMemoryDbContext>
{
    public LocalGptMemoryDbContext CreateDbContext() => new(new DbContextOptionsBuilder<LocalGptMemoryDbContext>()
        .UseSqlite($"Data Source={path}").Options);
}
