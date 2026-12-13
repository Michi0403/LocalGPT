using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

// Disposable application host. Only development labels, approval inputs and model replies are scripted.
// The role selector, draft gateway, parser, protected journal and cold inspection use the production services.
internal sealed partial class CouncilPlanningOutcome
{
    internal async Task VerifyTrialAsync(IServiceProvider root, string profile, string mode)
    {
        var replay = mode != "--draft-trial";
        await using var lifetime = root.CreateAsyncScope();
        var services = lifetime.ServiceProvider;
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = factory.CreateDbContext();
        var file = Path.Combine(profile, "qa.db");
        if (Path.GetFullPath(db.Database.GetDbConnection().DataSource) != file ||
            !Path.GetFileName(profile).StartsWith("nuts-draft-test-", StringComparison.Ordinal) ||
            new DirectoryInfo(profile).LinkTarget != null || new FileInfo(file).LinkTarget != null)
            throw new InvalidOperationException("Use an isolated nuts-draft-test-* profile with its own qa.db.");
        await services.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        if (mode.StartsWith("--handoff-", StringComparison.Ordinal))
        {
            await VerifyApprovalHandoffAsync(services, db, mode);
            return;
        }
        var runtime = services.GetRequiredService<ILocalGptRuntimePolicyDataService>();
        var policy = runtime.GetJson<CouncilFileWorkRuntimeParameters>("CouncilFileWorkRuntimeParametersJson");
        var team = await services.GetRequiredService<ICouncilTeamConfigurationService>().FindTeamAsync(policy.TeamKey)
            ?? throw new InvalidOperationException("Missing compiler team.");
        var steps = team.WorkflowSteps.Where(x => x.IsEnabled).ToList();
        var role = steps.Single(x => x.Key == policy.PlanStepKey).Role;
        steps.Single(x => x.Key == policy.GenerationStepKey).Role = role;
        team.Roles = [new() { Role = role, AiSelectionMode = CouncilRoleAiSelectionMode.NeuralRankedRange }];
        policy.MaximumFileAttempts = 1;
        policy.MaximumDraftRecoveryPasses = 1;
        policy.DraftRecoveryAdditionalAttempts = 1;
        var scope = new NutsPolicyScope(team.Key, role, null, null, "council.source-manifest.json", "1");
        var handlers = services.GetServices<IDxAiFunctionHandler>().ToList();
        var policies = services.GetRequiredService<NutsNeuralPolicyService>();
        const string comment = "# Fixture under review.\n";
        var digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(comment)));

        async Task CheckPending(Guid? expectedRun)
        {
            var review = db.CodeGenerationChangeReviews.AsNoTracking().Single(x =>
                x.Status == CodeGenerationReviewStatuses.AwaitingUserDecision);
            var runId = review.Id;
            var inbox = services.GetRequiredService<IDeferredDxAiInvocationService>();
            var vocabulary = services.GetRequiredService<ILocalGptVocabularyService>().Get();
            var deferred = db.DeferredDxAiInvocations.AsNoTracking().Single(x => x.CouncilRunId == runId);
            var human = db.HumanCollaborationRequests.AsNoTracking().Single(x => x.Id == deferred.ApprovalRequestId);
            if (deferred.Status != vocabulary.DeferredPendingApproval || deferred.AttemptCount != 0 ||
                deferred.LastAttemptAtUtc != null || deferred.CompletedAtUtc != null ||
                deferred.ProjectId != review.ProjectId || deferred.ProjectVersionId != review.ProjectRevisionId ||
                human.CouncilRunId != runId || human.CorrelationId != deferred.CorrelationId ||
                human.Status != vocabulary.HumanStatusPending || human.DecidedAtUtc != null || human.ConsumedAtUtc != null)
                throw new InvalidDataException("Execution or decision activity appeared on an unanswered test review.");
            var evidence = db.CouncilLearningEvidence.AsNoTracking().Where(x => x.RunId == runId &&
                x.RelatedSourceSha256 == digest && x.ProjectId == review.ProjectId &&
                x.ProjectRevisionId == review.ProjectRevisionId && x.Passed == null).ToList();
            var committed = evidence.Single(x => x.EvidenceKind == "CommittedSource");
            var inspected = evidence.Single(x => x.EvidenceKind == "IndependentReview");
            if (review.ApprovalConsumed || review.CouncilRunId != runId || expectedRun.HasValue && expectedRun != runId ||
                committed.RouteKey == inspected.RouteKey || inspected.RelatedRouteKey != committed.RouteKey ||
                (await inbox.GetForRunAsync(runId)) is not [{ FunctionName: "codegen.review.execute" }] ||
                !await inbox.HasPendingApprovalForRunAsync(runId, functionName: "codegen.review.execute") ||
                db.NutsNeuralRecords.Any(x => x.Key == "council-terminal:" + runId || x.Key == "claim:" + runId))
                throw new InvalidDataException("A pending review changed ownership, approval state or attribution.");
            var proof = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                runId, review.ReviewHash, deferred.Id, deferred.OperationId, deferred.ConfirmationSummaryHash,
                deferred.ApprovalRequestId, human.ParameterFingerprint, human.DecisionVersion
            }));
            var proofFile = Path.Combine(profile, "pending.sha256");
            if (replay)
            {
                var previous = await File.ReadAllBytesAsync(proofFile);
                if (!proof.SequenceEqual(previous))
                    throw new InvalidDataException("Restart changed the exact pending request.");
                return;
            }
            await using var saved = new FileStream(proofFile, FileMode.CreateNew);
            await saved.WriteAsync(proof);
        }

        async Task<JsonElement> Inspect(Guid trialId, int page)
        {
            var answer = await (Task<object>)typeof(NutsNeuralPolicyService).GetMethod("InspectAsync", Internal)!
                .Invoke(policies, [scope, page, CancellationToken.None, null, trialId])!;
            var detail = JsonSerializer.SerializeToElement(answer).GetProperty("StrategyEvidence");
            if (page > 0) return detail.GetProperty("Export");
            var all = detail.GetProperty("Paths").EnumerateArray().ToArray();
            if (all.Length != 4 || all.Count(x => x.GetProperty("Delivery").GetString() == "Unmeasured" &&
                x.GetProperty("Actions").GetInt32() == 0) != 1)
                throw new InvalidDataException("A pending review supplied a score.");
            var paths = all.Where(x => x.GetProperty("Delivery").GetString() != "Unmeasured").ToArray();
            if (detail.GetProperty("ReceiptCount").GetInt32() != 3 || paths.Length != 3 ||
                paths.Select(x => x.GetProperty("Strategy").GetString()).Distinct().Count() != 3 ||
                paths.Any(x => x.GetProperty("PlanningFailure").GetString() != "AuthorExhausted" ||
                    x.GetProperty("Delivery").GetString() != "Exhausted" || x.GetProperty("Actions").GetInt32() != 1 ||
                    x.GetProperty("PlanningAttempts").GetInt32() != 1 || x.GetProperty("AuthorAttempts").GetInt32() != 3 ||
                    x.GetProperty("AuthorAssignments").GetInt32() != 2 || x.GetProperty("DraftSha256").GetString()?.Length != 64))
                throw new InvalidDataException("The draft trial lost its paths or effort.");
            return detail.GetProperty("Export");
        }

        async Task CheckPages(Guid id, string? approvedDigest = null)
        {
            var pages = Path.Combine(profile, "pages");
            if (!replay && Directory.Exists(pages)) throw new IOException("An empty test profile is required.");
            if (!replay) Directory.CreateDirectory(pages);
            var first = await Inspect(id, 0);
            var count = first.GetProperty("PageCount").GetInt32();
            if (count != 2) throw new InvalidDataException("Expected 51 families in two pages.");
            for (var index = 0; index < count; index++)
            {
                var export = index == 0 ? first : await Inspect(id, index);
                var page = Path.Combine(pages, index + ".json");
                if (replay)
                {
                    if (export.GetRawText() != await File.ReadAllTextAsync(page))
                        throw new InvalidDataException("Restart changed the exported receipts.");
                    continue;
                }
                if (approvedDigest == null || export.GetProperty("EvidenceSha256").GetString() != approvedDigest)
                    throw new InvalidDataException("Export differs from the assessed evidence.");
                await using var stream = new FileStream(page, FileMode.CreateNew);
                await JsonSerializer.SerializeAsync(stream, export);
            }
        }
        if (replay)
        {
            if (mode != "--draft-trial-declined") await CheckPending(null);
            if (mode is "--draft-trial-decline" or "--draft-trial-declined")
                await VerifyDeclineAsync(services, db, profile, mode == "--draft-trial-decline");
            var trial = db.NutsNeuralRecords.AsNoTracking().Single(x => x.Kind == "trial");
            await CheckPages(Guid.Parse(trial.Key["trial:".Length..]));
            Console.WriteLine("Passed cold inspection of all three exhausted drafts after rollback.");
            return;
        }

        if (db.NutsNeuralRecords.Any() || db.CouncilLearningEvidence.Any() || db.CodeGenerationChangeReviews.Any())
            throw new InvalidOperationException("A fresh, empty test database is required.");
        var create = handlers.Single(x => x.Descriptor.Name == "codegen.review.create");
        var function = handlers.Single(x => x.Descriptor.Name == "localgpt.nuts.policy");
        if (create.Descriptor is not { IsCoordinationOnly: true, SupportsAutomaticInvocation: true, RequiresHumanConfirmation: false } ||
            function.Descriptor is not { RequiresHumanConfirmation: true, SupportsAutomaticInvocation: false })
            throw new InvalidOperationException("Unexpected permission contract.");

        // Test both branches of the handler with one exact synthetic command, as in tests/NutsNeural.
        async Task<JsonElement> Exercise(object command)
        {
            var operation = Guid.NewGuid();
            var parameters = JsonSerializer.SerializeToElement(command, JsonSerializerOptions.Web);
            Task<DxAiFunctionInvocationResult> Invoke(bool confirmed) => function.InvokeAsync(new()
            {
                OperationId = operation, Parameters = parameters, UserConfirmed = confirmed, RequestedBy = "Draft trial fixture"
            });
            var prior = db.NutsNeuralRecords.Count();
            if ((await Invoke(false)).Succeeded || db.NutsNeuralRecords.Count() != prior)
                throw new InvalidDataException("A policy operation was accepted without confirmation.");
            var result = await Invoke(true);
            return result.Succeeded ? JsonSerializer.SerializeToElement(result.Value) :
                throw new InvalidDataException("Test policy operation failed.");
        }

        var candidates = new[] { author, author with { ModelName = "Other", RevisionDigest = "fixture-v2" } };
        var routes = candidates.Select(x => x.SelectionKey).ToArray();
        var learning = services.GetRequiredService<CouncilLearningCandidateService>();
        string Digest(string text) => learning.ComputePromptSha256(text);
        var dataset = new List<NutsDatasetSelection>();
        for (var index = 0; index < 12; index++)
        {
            var id = "development-" + index;
            db.CouncilLearningEvidence.Add(new()
            {
                Id = id, RunId = Guid.NewGuid(), CandidateId = "fixture", TeamKey = team.Key, Role = role,
                RouteKey = routes[index % 2], ModelRevision = candidates[index % 2].RevisionDigest,
                Evaluator = scope.Evaluator, EvaluatorRevision = "1", EvidenceKind = "StructuredResponse",
                Passed = index % 2 == 0, PromptSha256 = Digest("development task " + index),
                SourceSha256 = Digest(id), ObservedUtc = DateTime.UtcNow
            });
            dataset.Add(new(id, id, index >= 10));
        }
        await db.SaveChangesAsync();
        var trained = await Exercise(new { action = "train", scope, recipe = new NutsTrainingRecipe(6, 50, .08, 94), dataset });
        var revision = trained.GetProperty("Revision").GetString();
        var config = services.GetRequiredService<ICouncilRunConfigurationService>();
        // A separate family reaches review with a comment-only file. No execution is approved.
        var pending = false;
        var acceptance = JsonSerializer.Serialize(new { accepted = true, sha256 = digest, path = "app.py" });
        var providers = GuestTransport.For<IProviderModelRuntimeService>((m, args) => m.Name switch
        {
            "ResolveAsync" => Task.FromResult(candidates.Single(x => x.SelectionKey == (string?)args[0]).ToReference()),
            "CreateChatClient" when args[9] is CouncilContextDelivery delivery && Equals(args[5], false)
                => GuestTransport.For<IChatClient>((operation, call) => operation.Name switch
                {
                    "Dispose" => null,
                    // Fail the first author send and retry it under the original tool restrictions.
                    "GetStreamingResponseAsync" => StreamAsync(delivery, !pending && sends == 1 ? 503 : 200, true,
                        (IEnumerable<ChatMessage>)call[0]!, ((ProviderModelReference)args[0]!).ModelName,
                        !pending ? null : sends == 1 ? "```python\n" + comment + "```" : acceptance),
                    _ => throw new InvalidOperationException(operation.Name)
                }),
            _ => throw new InvalidOperationException("Unexpected provider operation or scope " + m.Name)
        });
        var recovery = GuestTransport.For<IGoalRecoveryHelperService>((m, _) => m.Name switch
        {
            "AdmitHostAsync" => Task.FromResult(new GoalHostAdmission { Kind = GoalHostAdmissionKind.Allowed }),
            "HandleHostFailureAsync" => Task.FromResult(new GoalHostFailureDecision { RetryNow = true }),
            "GetHostStatus" => new GoalHostRunStatus(),
            _ => throw new InvalidOperationException(m.Name)
        });
        var council = ActivatorUtilities.CreateInstance<MultiModelCouncilService>(services, providers, recovery);
        MethodInfo Method(string name) => typeof(MultiModelCouncilService).GetMethod(name, Internal)!;
        var run = Method("RunCoordinatedFileWorkAsync");
        var assignmentType = run.GetParameters().Single(x => x.Name == "roleAssignments").ParameterType;
        var trialId = Guid.Empty;
        for (var slot = -1; slot < 4; slot++)
        {
            pending = slot == 3;
            var request = new MultiModelCouncilRequest
            {
                CouncilTeamKey = team.Key, Prompt = slot < 0 ? "Settings probe" : pending ? "Held task 1" : "Held task 0",
                IncludeMemory = true,
                SaveToMemory = true, ModelSelections = candidates.Select(x => x.ToReference()).ToList(), MaxOutputTokens = 1024
            };
            var result = new MultiModelCouncilResult
            {
                RunId = request.RunId, CouncilTeamKey = team.Key, Prompt = request.Prompt, ModelSelections = request.ModelSelections
            };
            var assignments = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(assignmentType.GetGenericArguments()));
            Method("ResolveConfiguredRoleAssignment").Invoke(council, [result, request, team, role, routes,
                team.Roles.ToDictionary(x => x.Role), assignments, new HashSet<string>()]);
            if (slot < 0)
            {
                var probe = db.NutsNeuralRecords.AsNoTracking().Single(x => x.Kind == "selection");
                using var settings = JsonDocument.Parse(probe.Payload);
                var conditions = settings.RootElement.GetProperty("ConditionsSha256").GetString()!;
                var families = Enumerable.Range(0, 51).Select(i => new NutsFunctionalFamily("held-" + i,
                    Digest("Held task " + i), i == 50, Digest("oracle-" + i))).ToArray();
                var trial = new NutsTrialSpecification(conditions, .25, 3, "hyperlight-unikraft", "hyperlight-python", "python", families)
                    { Comparison = "guest-revision-v3", StrategyAuthorAssignments = 2, StrategyMaxMilliseconds = 600000 };
                var frozen = await Exercise(new { action = "freeze", scope, policy = revision, trial });
                trialId = frozen.GetProperty("TrialId").GetGuid();
                continue;
            }

            sends = 0;
            config.Ensure(request, routes);
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                Task Execute() => (Task)run.Invoke(council, [result, request, team, steps, policy, author.Endpoint, routes,
                    new Dictionary<string, CouncilHardwareRoadPlan>(), 1, "0", null, 8192, 20, 1, assignments, false,
                    new { Kind = "CoordinatorTechnicalEvidence" }, deadline.Token])!;
                if (pending)
                {
                    var paused = false;
                    request.StepCompleted = step =>
                    {
                        if (step.ModelName != "LocalGPT: approval-gated research") return;
                        paused = true;
                        deadline.Cancel();
                    };
                    try { await Execute(); }
                    catch (OperationCanceledException) when (paused) { }
                    if (!paused || sends != 3) throw new InvalidDataException("The Council did not pause after inspection.");
                    await CheckPending(result.RunId);
                    Console.WriteLine("Passed independent source inspection, pending execution and cancellation without a score.");
                    continue;
                }
                await Execute();
                result.CompletedAtUtc = DateTime.UtcNow;
                for (int i = 0; i < 2; i++)
                    Method("RecordPlanningStop").Invoke(council, [request, result, deadline.Token]);
                if (sends != 4 || result.Steps.Count(x => x.Role == "Source recovery") != 1 ||
                    !db.NutsNeuralRecords.Any(x => x.Key == "council-terminal:" + result.RunId) ||
                    db.NutsNeuralRecords.Any(x => x.Key == "claim:" + result.RunId))
                    throw new InvalidDataException($"Slot {slot} had {sends} sends or lost its isolated draft outcome.");
            }
            finally { config.Complete(request.RunId); }
        }
        var assessment = await Exercise(new { action = "assess", scope, trialId });
        var report = assessment.GetProperty("StrategyEvaluation");
        if (report.GetProperty("Observed").GetInt32() != 3 || report.GetProperty("MeetsThresholds").GetBoolean() ||
            report.GetProperty("LearnedMinusFixed").ValueKind != JsonValueKind.Null ||
            assessment.GetProperty("ExhaustedDrafts").GetInt32() != 3 || assessment.GetProperty("FirstMeasurements").GetInt32() != 0)
            throw new InvalidDataException("Unexpected score for an incomplete block.");
        await CheckPages(trialId, assessment.GetProperty("StrategyEvidenceSha256").GetString());
        await Exercise(new { action = "rollback", scope, trialId });
        Console.WriteLine("Fixture plan " + assessment.GetProperty("StrategyPlanSha256").GetString());
        Console.WriteLine("Fixture evidence " + assessment.GetProperty("StrategyEvidenceSha256").GetString());
        Console.WriteLine("Passed configured NUTS selection, three live draft stops, replay, incomplete assessment and rollback.");
    }
}
