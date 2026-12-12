using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

var file = Path.Combine(Path.GetTempPath(), $"localgpt-council-learning-{Guid.NewGuid():N}.sqlite");
try
{
    var factory = new TestFactory(file);
    await using (var creation = factory.CreateDbContext())
        await creation.Database.MigrateAsync();
    var policy = DispatchProxy.Create<ILocalGptRuntimePolicyDataService, TestPolicy>();
    var controls = (TestPolicy)(object)policy;
    CouncilLearningCandidateService Open() => new(factory, policy, NullLogger<CouncilLearningCandidateService>.Instance);
    var service = Open();
    var editor = new SqliteTableEditorService(null!, null!, NullLogger<SqliteTableEditorService>.Instance, null!, policy);
    async Task AssertProtected(Task write)
    {
        try { await write; }
        catch (InvalidOperationException exception) when (exception.Message.Contains("Council and Human Collaboration", StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException("The generic editor allowed an evidence or approval journal mutation.");
    }
    foreach (var journal in new[] { "CouncilLearningEvidence", "councillearningdecisions", "NUTSNEURALRECORDS" })
    {
        Require(editor.IsLearningJournal(journal), "Learning journals must be read only in generic editing surfaces.");
        await AssertProtected(editor.UpdateRowAsync(journal, 1, []));
        await AssertProtected(editor.InsertRowAsync(journal, new Dictionary<string, string?>()));
        await AssertProtected(editor.DeleteRowAsync(journal, 1));
    }
    Require(!editor.IsLearningJournal("LocalGptRuntimePolicies"), "Unrelated tables lost their existing edit behavior.");
    var codegen = new CodeGenerationWorkflowService(factory, null!, null!, null!, null!, null!, null!, policy,
        null!, null!, null!, NullLogger<CodeGenerationWorkflowService>.Instance);
    async Task VerifyAuthorResponseAsync(string response, bool valid)
    {
        var draft = new CodeGenerationChangeReview { CouncilRunId = Guid.NewGuid(), Status = "SourceDraft" };
        var assignment = new CodeGenerationDraftAssignment { DraftId = draft.Id, RelativePath = "README.txt", ModelName = "author" };
        var plan = new CreateCodeGenerationReviewRequest { DraftAssignments = [assignment],
            DraftManifest = new() { [assignment.RelativePath] = "Codex testing" } };
        draft.PayloadJson = JsonSerializer.Serialize(plan, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await using (var db = factory.CreateDbContext())
        {
            db.CodeGenerationChangeReviews.Add(draft);
            await db.SaveChangesAsync();
        }
        var receipt = await codegen.CompleteDraftFileAsync(draft.CouncilRunId!.Value, assignment, "author", response, null, default);
        Require(receipt.FencedResponseValid == valid && string.IsNullOrEmpty(receipt.Sha256),
            "The author schema verdict must survive an independent file-size rejection.");
        var replay = await codegen.CompleteDraftFileAsync(draft.CouncilRunId.Value, assignment, "author", "another response", null, default);
        Require(replay.FencedResponseValid == null, "Replayed assignments cannot score a new author's response.");
    }
    await VerifyAuthorResponseAsync("text missing fence", false);
    await VerifyAuthorResponseAsync("```text\nsource larger than four bytes\n```", true);
    var route = new ProviderModelReference { ProviderName = "Fixture", Endpoint = "http://localhost:3001",
        ModelName = "duplicate-name", IsReachable = true, RevisionDigest = "observed-revision" };
    var result = new MultiModelCouncilResult { RunId = Guid.NewGuid(), ChatRunId = Guid.NewGuid(), ProjectId = Guid.NewGuid(),
        ProjectRevisionId = Guid.NewGuid(), CouncilTeamKey = "Codex testing", ModelSelections = [route] };
    var request = new MultiModelCouncilRequest { Prompt = "  evaluate  schema  ", SaveToMemory = true };
    var step = new MultiModelCouncilStep { Role = "Architect", Phase = "Plan", Round = 1, ModelName = route.SelectionKey,
        ProviderName = route.ProviderName, ProviderEndpoint = route.Endpoint, ProviderModelName = route.ModelName,
        VisibleContent = "&lt;invalid&gt;", VisibleContentHtmlEncoded = true };
    Task Call(string method, params object?[] values) =>
        (Task)typeof(CouncilLearningCandidateService).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(service, values)!;
    Task Observe(bool? passed, string evaluator = "council.source-manifest.json") =>
        Call("ObserveAsync", request, result, step, passed.HasValue ? "StructuredResponse" : "PeerReview", evaluator,
            passed, CancellationToken.None, "", "");
    Task Decide(CouncilLearningCandidate candidate, string state) => Call("DecideAsync", candidate, state, CancellationToken.None);
    Task Backfill() => Call("BackfillAsync", (Guid?)result.RunId, CancellationToken.None);
    async Task<CouncilLearningCandidate> Current() => (await service.GetCandidatesAsync()).Single();
    void Require(bool expected, string message)
    {
        if (!expected) throw new InvalidOperationException(message);
    }

    await Observe(null, "council.role-peer-review");
    Require((await service.GetCandidatesAsync()).Count == 0, "Subjective feedback created a candidate.");
    await Observe(false);
    var candidate = await Current();
    var failure = candidate.Evidence.Single();
    Require(failure.RouteKey == route.SelectionKey && failure.ModelRevision == route.RevisionDigest &&
        failure.RunId == result.RunId && failure.ChatRunId == result.ChatRunId &&
        failure.PromptSha256 == service.ComputePromptSha256("EVALUATE\tschema") &&
        failure.SourceSha256 == Convert.ToHexString(System.Security.Cryptography.SHA256.HashData("<invalid>"u8)),
        "Route, revision, request correlation or payload fingerprint did not match.");
    await Decide(candidate, "Dismissed");
    service = Open();
    await Observe(false);
    Require((await Current()).State == "Dismissed" && (await Current()).Evidence.Count == 1,
        "A replay or process restart reopened the dismissed failure.");
    step.StartedAtUtc = step.StartedAtUtc.AddMinutes(1);
    await Observe(true);
    Require((await Current()).State == "Dismissed", "A later pass reopened a dismissed failure.");
    step.StartedAtUtc = step.StartedAtUtc.AddMinutes(1);
    await Observe(false);
    Require((await Current()).State == "Open" && (await Current()).EvidenceVersion != candidate.EvidenceVersion,
        "A genuinely new failure did not reopen the candidate.");
    await Decide(candidate, "Reviewed");
    Require((await Current()).State == "Open", "A stale action swallowed new evidence.");
    await Decide(await Current(), "Snoozed");
    Require((await Current()).State == "Snoozed" && (await Current()).RemindUtc > DateTime.UtcNow, "Missing reminder.");
    await using (var db = factory.CreateDbContext())
        await db.CouncilLearningDecisions.Where(item => item.State == "Snoozed")
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.RemindUtc, DateTime.UtcNow.AddMinutes(-1)));
    Require((await Current()).State == "Open", "An expired reminder stayed hidden.");
    var count = (await service.GetEvidenceAsync()).Count;
    step.ProviderEndpoint = "http://localhost:3002";
    await Observe(false);
    step.ProviderEndpoint = route.Endpoint;
    request.SaveToMemory = false;
    await Observe(false);
    controls.Enabled = false;
    request.SaveToMemory = true;
    await Observe(false);
    Require((await service.GetCandidatesAsync()).Count == 0, "Disabled learning exposed candidates.");
    controls.Enabled = true;
    Require((await service.GetEvidenceAsync()).Count == count, "Disabled capture or an unbound route wrote evidence.");

    await using (var db = factory.CreateDbContext())
    {
        db.HumanCouncilContributions.Add(new HumanCouncilContribution { CouncilRunId = result.RunId,
            Content = "Codex testing feedback", InjectedAtUtc = DateTime.UtcNow });
        db.CodeGenerationChangeReviews.Add(new CodeGenerationChangeReview { CouncilRunId = result.RunId, ReviewHash = "approved-content",
            ApprovalConsumed = true, Status = CodeGenerationReviewStatuses.BuildFailed, DecidedAtUtc = DateTime.UtcNow,
            CompletedAtUtc = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }
    await Backfill();
    Require((await service.GetEvidenceAsync()).Count == count, "A legacy record without learning consent was imported.");
    var dispatch = new DeferredDeliveryDispatch(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    Task ObservePublisher(DeferredDeliveryDispatch requestDispatch) =>
        Call("ObservePublisherEffectAsync", result.RunId, requestDispatch, "publisher.document.created",
            "fixture-object", DateTime.UtcNow, CancellationToken.None);
    await ObservePublisher(dispatch);
    Require((await service.GetEvidenceAsync()).Count == count, "A receiver effect with no consent was imported.");
    await Call("RememberRunAsync", request, result, CancellationToken.None);
    await Backfill();
    service = Open();
    await Backfill();
    var records = await service.GetEvidenceAsync();
    Require(records.Count == count + 4 && records.Single(row => row.EvidenceKind == "CompilerResult").Passed is null &&
        records.Single(row => row.EvidenceKind == "HumanFeedback").RouteKey == "", "Recovery duplicated or mislabeled an aggregate receipt.");
    await ObservePublisher(dispatch with { RequestMessageId = null });
    await ObservePublisher(dispatch);
    await ObservePublisher(dispatch);
    var effects = (await service.GetEvidenceAsync()).Where(item => item.EvidenceKind == "BusinessEffect").ToList();
    Require(effects is [{ RouteKey: "", Passed: null }], "Publisher readbacks require correlation, deduplication and team-level attribution.");
    step.ProjectContext = new CouncilContextReceipt("enabled", [], [new(400, "failed", []),
        new(200, "wire", []) { InputConditionsSha256 = new string('A', 64) }]);
    await Observe(null, "council.source.commit");
    var commit = (await service.GetEvidenceAsync()).Single(item => item.Evaluator == "council.source.commit");
    Require(commit.ExecutionConditionsSha256 == new string('A', 64), "A successful author request lost its wire-bound input fingerprint.");
    step.ProjectContext.OllamaResponses.Add(new(200, "retry", []) { InputConditionsSha256 = new string('B', 64) });
    step.StartedAtUtc = step.StartedAtUtc.AddMinutes(1);
    await Observe(null, "council.source.commit");
    Require((await service.GetEvidenceAsync()).Count(item => item.Evaluator == "council.source.commit" &&
        item.ExecutionConditionsSha256 == null) == 1, "An ambiguous author transmission qualified.");
    await NativeToolReceipts.VerifyAsync(factory, service, controls, result, route);
    await ManifestAdmissionReceipts.VerifyAsync(factory, service, policy);
    await WorkbookProposalReceipts.VerifyAsync(factory, service);
    Console.WriteLine("PASS Codex testing: persisted draft admission, idempotent replay, uncertain gateway results, candidate attribution and scoped ranker training.");
    Console.WriteLine("PASS Codex testing: SQLite journal ownership, attribution, restart/deduplication, triage/reminders, consent-bound reconciliation, receiver readback, input-fingerprint admission, native DX schema recovery and rendered evidence digest labels.");
}
finally
{
    Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    File.Delete(file);
}

public class TestPolicy : DispatchProxy
{
    public bool Enabled { get; set; } = true;
    protected override object Invoke(MethodInfo? method, object?[]? args) =>
        (method?.Name, args?[0]) switch
        {
            ("GetInt", "CouncilLearningEnabled") => Enabled ? 1 : 0,
            ("GetText", string source) => source,
            ("GetInt", "CouncilLearningReminderHours") => 24,
            ("GetInt", "CouncilLearningSummaryEvidenceCount") => 5,
            ("GetLong", "MaxSingleFileBytes") => 4L,
            ("GetPattern", "runtime.codegen.explicit-dotnet-target") => new System.Text.RegularExpressions.Regex(@"net\d+\.\d+"),
            ("GetPattern", "runtime.project.solution-file-extension") => new System.Text.RegularExpressions.Regex(@"\.sln$"),
            ("GetPattern", "runtime.path.windows-reserved-device-name") => new System.Text.RegularExpressions.Regex(@"^(COM|LPT)[1-9]$", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
            ("GetJson", "CouncilFileWorkRuntimeParametersJson") => new CouncilFileWorkRuntimeParameters { MaximumCommitConflicts = 1 },
            _ => throw new NotSupportedException(method?.Name)
        };
}

sealed class TestFactory(string path) : IDbContextFactory<LocalGptMemoryDbContext>
{
    public LocalGptMemoryDbContext CreateDbContext() => new(new DbContextOptionsBuilder<LocalGptMemoryDbContext>()
        .UseSqlite($"Data Source={path}").Options);
}
