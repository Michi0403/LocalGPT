using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Validation.Neural;

internal sealed class DraftStopFixture(TestFactory factory)
{
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly Type collector = typeof(NutsNeuralPolicyService).Assembly.GetType("LocalGPT.Services.SourceDraftAttempts")!;

    internal void Exercise(NutsNeuralPolicyService policies, MultiModelCouncilRequest request, MultiModelCouncilResult result,
        NutsPolicyScope scope, string arm, MultiModelCouncilStep planner, NutsRouteRevision route)
    {
        const string path = "answer.py";
        var run = result.RunId;
        request.RunId = run;
        result.CoordinatedSourceWork = true;
        result.CouncilTeamKey = scope.TeamKey;
        result.Prompt = request.Prompt;
        var project = arm == "Ordinary" ? request.ProjectId!.Value : Guid.NewGuid();
        var revision = arm == "Ordinary" ? request.ProjectRevisionId!.Value : Guid.NewGuid();
        var plan = new CreateCodeGenerationReviewRequest
        {
            ProjectId = project, ProjectRevisionId = revision, DraftManifest = new() { [path] = "fixture" }
        };
        var review = new CodeGenerationChangeReview
        {
            Id = run, CouncilRunId = run, ProjectId = project, ProjectRevisionId = revision, Status = "SourceDraft",
            PayloadJson = JsonSerializer.Serialize(plan, JsonSerializerOptions.Web)
        };
        using var db = factory.CreateDbContext();
        db.CodeGenerationChangeReviews.Add(review);
        db.SaveChanges();
        var start = new CodeGenerationDraftProgress(run, project, revision, review.Status, "", "", "", "", [path],
            new Dictionary<string, string>(), true, "ReviewedSourceDraft", "")
            { ManifestWorkOrders = plan.DraftManifest, ManifestSha256 = new string('A', 64) };
        typeof(NutsNeuralPolicyService).GetMethod("ObserveDraftProject", Internal)!.Invoke(policies,
            [request, result, scope.TeamKey, start]);
        result.ProjectId = project;
        result.ProjectRevisionId = revision;
        var observe = collector.GetMethod("Observe", Internal)!;
        var finish = collector.GetMethod("Finish", Internal)!;
        object Begin(CodeGenerationDraftProgress progress) =>
            Activator.CreateInstance(collector, Internal, null, [progress, planner], null)!;
        object? Close(object history, CodeGenerationDraftProgress progress, int allowance = 2) =>
            finish.Invoke(history, [scope.TeamKey, scope.Role, progress, 2L, allowance]);
        var rejects = Enumerable.Range(1, 2).Select(i => new CodeGenerationDraftAssignment
        {
            DraftId = run, Attempt = i, ModelName = route.RouteKey, RelativePath = path, FencedResponseValid = false,
            Diagnostic = "rejected"
        }).ToArray();
        var history = Begin(start);
        observe.Invoke(history, [planner, rejects[0]]);
        Require(Close(history, start) == null, "A partial budget counted as exhausted.");
        observe.Invoke(history, [planner, rejects[1]]);
        Require(Close(history, start, 1) == null && Close(history, start with { AmendmentCount = 1 }) == null &&
            Close(history, start with { ProjectRevisionId = Guid.NewGuid() }) == null &&
            Close(history, start with { CompletedFiles = new Dictionary<string, string> { [path] = "stored" } }) == null,
            "A partial or edited draft counted as exhausted.");
        foreach (var progress in new[] { start with { MissingPaths = [path, "other.py"] },
                     start with { WorkspaceMode = "HyperlightSourceDraft" } })
        {
            var other = Begin(progress);
            foreach (var rejection in rejects) observe.Invoke(other, [planner, rejection]);
            Require(Close(other, progress) == null, "Another draft route got an author failure.");
        }
        foreach (var uncertain in new bool?[] { null, true })
        {
            var other = Begin(start);
            rejects[0].FencedResponseValid = uncertain;
            foreach (var rejection in rejects) observe.Invoke(other, [planner, rejection]);
            Require(Close(other, start) == null, "A replay or successful response became a rejection.");
        }
        rejects[0].FencedResponseValid = false;

        var stop = Close(history, start) ?? throw new InvalidOperationException("No draft stop.");
        typeof(MultiModelCouncilResult).GetProperty("PlanningStop", Internal)!.SetValue(result, stop);
        var issue = typeof(NutsNeuralPolicyService).GetMethod("ObserveCouncilTerminal", Internal)!;
        var vocabulary = new LocalGptVocabularySnapshot { HumanStatusAnswered = "Answered", DeferredCompleted = "Completed" };
        void Issue(bool cancelled = false)
        {
            result.CompletedAtUtc = DateTime.UtcNow;
            issue.Invoke(policies, [request, result, vocabulary, new CancellationToken(cancelled)]);
        }
        void Store()
        {
            review.PayloadJson = JsonSerializer.Serialize(plan, JsonSerializerOptions.Web);
            review.UpdatedAtUtc = DateTime.UtcNow;
            db.SaveChanges();
        }
        void Missing() => Require(!db.NutsNeuralRecords.Any(x => x.Key == "council-terminal:" + run),
            "An uncertain or pending draft was scored.");
        Issue();
        Missing();
        plan.DraftAssignments = [.. rejects];
        Store();
        Issue(true);
        request.IncludeMemory = false;
        Issue();
        request.IncludeMemory = true;
        var pending = new HumanCollaborationRequest { CouncilRunId = run, Status = "Pending" };
        db.HumanCollaborationRequests.Add(pending);
        db.SaveChanges();
        Issue();
        Missing();
        pending.Status = "Answered";
        var deferred = new DeferredDxAiInvocation { CouncilRunId = run, ApprovalRequestId = pending.Id,
            OperationId = Guid.NewGuid(), Status = "Executing" };
        db.DeferredDxAiInvocations.Add(deferred);
        db.SaveChanges();
        Issue();
        Missing();
        deferred.Status = "Completed";
        db.SaveChanges();
        Issue();
        Issue();
        var receipt = db.NutsNeuralRecords.Single(x => x.Key == "council-terminal:" + run);
        Require(!receipt.Payload.Contains(path) && !receipt.Payload.Contains("rejected") &&
            !db.CouncilLearningEvidence.Any(x => x.RunId == run && x.Passed != null), "Draft content or grade was recorded.");
    }

    internal async Task CheckAssessmentAsync(JsonElement assessment, JsonElement detail, Func<Task<JsonElement>> assess)
    {
        var stops = detail.GetProperty("Paths").EnumerateArray().Where(x =>
            x.TryGetProperty("DraftSha256", out var pin) && pin.ValueKind == JsonValueKind.String).ToArray();
        Require(stops.Length == 3 && assessment.GetProperty("ExhaustedDrafts").GetInt32() == 3 &&
            assessment.GetProperty("FirstMeasurements").GetInt32() == 456 && assessment.GetProperty("RecordedActions").GetInt64() == 915 &&
            stops.All(x => x.GetProperty("Delivery").GetString() == "Exhausted" && x.GetProperty("PlanningAttempts").GetInt32() == 1 &&
                x.GetProperty("AuthorAttempts").GetInt32() == 2 && x.GetProperty("AuthorAssignments").GetInt32() == 2 &&
                x.GetProperty("Actions").GetInt32() == 1 && x.GetProperty("Milliseconds").GetInt64() > 0),
            "Incorrect exhausted draft assessment.");
        using var db = factory.CreateDbContext();
        var run = stops[0].GetProperty("RunId").GetGuid();
        var review = db.CodeGenerationChangeReviews.Single(x => x.Id == run);
        var original = review.PayloadJson;
        var binding = db.NutsNeuralRecords.Single(x => x.Key == "guest-proof:draft-project:" + run);
        var proof = binding.Payload;
        async Task Incomplete()
        {
            db.SaveChanges();
            var changed = await assess();
            var report = changed.GetProperty("StrategyEvaluation");
            Require(!report.GetProperty("MeetsThresholds").GetBoolean() && report.GetProperty("Observed").GetInt32() == 0 &&
                changed.GetProperty("UnmatchedRecords").GetInt32() > 0 && changed.GetProperty("ExhaustedDrafts").GetInt32() == 0,
                "A changed draft retained an exhausted score.");
        }
        binding.Payload = "invalid";
        await Incomplete();
        binding.Payload = proof;
        review.PayloadJson = original + " ";
        await Incomplete();
        var plan = JsonSerializer.Deserialize<CreateCodeGenerationReviewRequest>(original, JsonSerializerOptions.Web)!;
        plan.Files.Add(new CodeGenerationFileSpec { RelativePath = "answer.py", Content = "fixture" });
        review.PayloadJson = JsonSerializer.Serialize(plan, JsonSerializerOptions.Web);
        await Incomplete();
        review.PayloadJson = original;
        review.Status = "AwaitingUserDecision";
        await Incomplete();
        review.Status = "SourceDraft";
        db.SaveChanges();
        Require((await assess()).GetProperty("StrategyEvaluation").GetProperty("MeetsThresholds").GetBoolean(),
            "Restored test data did not reproduce its assessment.");
    }

    private void Require(bool good, string description)
    {
        if (!good) throw new InvalidOperationException(description);
    }
}
