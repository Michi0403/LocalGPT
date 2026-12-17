using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace LocalGPT.Validation.Neural;

internal sealed class NeuralChecks
{
    internal async Task RunAsync(string[] args)
    {
        // Test-only event fixtures exercise the application service/EF journal. They measure no Council or guest capability.
        var plannerComparison = args is ["--planner-comparison"];
        var nativeGuest = args is ["--native-guest-proof"];
        var mixedRuntime = args is ["--mixed-runtime"];
        var strategyMode = args.Length is 1 or 2 && args[0] is "--guest-strategies" or "--native-guest-strategies" or
            "--native-guest-strategies-v2" or "--strategy-stops" or "--strategy-limits" or
            "--native-guest-strategies-v3" or "--strategy-drafts";
        if (args.Length != 0 && !plannerComparison && !nativeGuest && !mixedRuntime && !strategyMode ||
            args.Length == 2 && (string.IsNullOrWhiteSpace(args[1]) || args[1].StartsWith("--", StringComparison.Ordinal)))
        {
            Console.Error.WriteLine("Choose one neural check. Only strategy checks accept an optional export directory.");
            Environment.ExitCode = 2;
            return;
        }
        var path = Path.Combine(Path.GetTempPath(), $"codex-testing-nuts-{Guid.NewGuid():N}.sqlite");
        var keyDirectory = Directory.CreateTempSubdirectory("nuts-issuer-");
        try
        {
            var factory = new TestFactory(path);
            using (var creation = factory.CreateDbContext()) creation.Database.EnsureCreated();
            var runtime = DispatchProxy.Create<ILocalGptRuntimePolicyDataService, TestRuntime>();
            var evidence = new CouncilLearningCandidateService(factory, runtime, NullLogger<CouncilLearningCandidateService>.Instance);
            NutsNeuralPolicyService Open() => new(factory, evidence, new NutsNeuralRanker(), new NutsTransferEvaluation(), DataProtectionProvider.Create(keyDirectory));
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
            var modelProjection = typeof(CouncilTextService).GetMethod("FileWorkAuthorityForModel", BindingFlags.Instance | BindingFlags.NonPublic)!;
            string ForModel(string source, bool governed, bool wrapper = false) => (string)modelProjection.Invoke(prompts, [source, governed, wrapper])!;
            string Authority(string collection, string observation) => JsonSerializer.Serialize(new
            {
                Kind = "CoordinatorTechnicalEvidence", CapturedAtUtc = collection, Observations = new[] { new { CapturedAtUtc = observation } }
            });
            string Contract(string authority, string architecture) => JsonSerializer.Serialize(new
            {
                TechnicalAuthority = JsonDocument.Parse(authority).RootElement, HumanDecisions = new[] { "preserve" }, Architecture = architecture
            });
            var firstAuthority = Authority("clock one", "external source time");
            var nextAuthority = Authority("clock two", "external source time");
            var firstContract = Contract(firstAuthority, "independent architect decision");
            Check(ForModel(firstAuthority, false) == firstAuthority && firstContract.Contains("clock one") &&
                ForModel(firstAuthority, true) == ForModel(nextAuthority, true) &&
                ForModel(firstAuthority, true) != ForModel(Authority("clock two", "changed external time"), true) &&
                ForModel(firstContract, true, true) == ForModel(Contract(nextAuthority, "independent architect decision"), true, true) &&
                ForModel(firstContract, true, true) != ForModel(Contract(nextAuthority, "changed work decision"), true, true) &&
                ForModel(firstContract, false, true) == firstContract && ForModel("plain contract", true, true) == "plain contract",
                "Governed prompt projection lost evidence or leaked the coordinator audit clock.");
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
            var review = new DatasetReview(factory, json);
            var settings = (TestRuntime)(object)runtime;
            settings.LearningEnabled = false;
            await review.RejectAsync(policies, new { scope, recipe, dataset = rows }, "enable Council learning");
            settings.LearningEnabled = true;
            var previewDigest = await review.CheckAsync(policies, scope, recipe, rows, controls: true);
            var train = new { action = "train", scope, recipe, dataset = rows };
            Check(!(await Act(train, confirmed:false)).Succeeded, "Training proceeded without the approved request.");
            var approval = Guid.NewGuid();
            var candidate = Value(await Act(train, approval)).GetProperty("Revision").GetString()!;
            var manifest = await Inspect(new { scope, policy = candidate });
            Check(manifest.GetProperty("DatasetSha256").GetString() == previewDigest, "Training changed the reviewed dataset.");
            Check(manifest.GetProperty("Examples").GetArrayLength() == rows.Count && manifest.GetProperty("Routes").GetArrayLength() == 2 &&
                manifest.GetProperty("OutputWeights").GetArrayLength() == recipe.HiddenUnits, "Operator could not inspect training provenance and persisted weights.");
            Check(Value(await Act(train, approval)).GetProperty("Revision").GetString() == candidate &&
                Value(await Act(train)).GetProperty("Revision").GetString() == candidate, "Training or replay was nondeterministic.");
            var crossed = rows.ToArray();
            crossed[^1] = crossed[^1] with { Family = crossed[0].Family };
            Check(!(await Act(new { action = "train", scope, recipe, dataset = crossed })).Succeeded, "Family leaked across splits.");
            crossed[^1] = crossed[^1] with { Family = "ＴＲＡＩＮＩＮＧ-0" };
            Check(!(await Act(new { action = "train", scope, recipe, dataset = crossed })).Succeeded, "Unicode-equivalent family crossed splits.");
            await review.RejectAsync(policies, new { scope, recipe, dataset = crossed }, "historical");
            var resplit = rows.Select(x => x with { Validation = !x.Validation }).ToArray();
            Check(!(await Act(new { action = "train", scope, recipe, dataset = resplit })).Succeeded, "Historical partitions were reversed.");
            await review.RejectAsync(policies, new { scope, recipe, dataset = resplit }, "historical");
            var invented = rows.Append(new("unattested", "missing", false)).ToArray();
            Check(!(await Act(new { action = "train", scope, recipe, dataset = invented })).Succeeded, "Invented receipt was accepted.");
            var request = new MultiModelCouncilRequest { ProjectId = scope.ProjectId, ProjectRevisionId = scope.ProjectRevisionId,
                ModelSelections = models, IncludeMemory = true, SaveToMemory = true };
            var selectionMethod = typeof(NutsNeuralPolicyService).GetMethod("Select", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var sandboxMethod = typeof(NutsNeuralPolicyService).GetMethod("ObserveSandbox", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var draftMethod = typeof(NutsNeuralPolicyService).GetMethod("ObserveDraftProject", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var planningMethod = typeof(NutsNeuralPolicyService).GetMethod("ObservePlanningInput", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var assignments = Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(typeof(string),
                planningMethod.GetParameters()[5].ParameterType.GetGenericArguments()[1]))!;
            var lastResult = new MultiModelCouncilResult();
            (IReadOnlyList<string> Models, string Reason) Select(Guid id, string task, int baselineRoute = 1)
            {
                request.Prompt = task;
                lastResult = new MultiModelCouncilResult { RunId = id, ProjectId = request.ProjectId, ProjectRevisionId = request.ProjectRevisionId };
                return ((IReadOnlyList<string>, string))selectionMethod.Invoke(policies, [request,
                    lastResult, team, scope.Role, routes, new[] { routes[baselineRoute] }])!;
            }
            void Issue(SessionSandboxRunSnapshot packet) => sandboxMethod.Invoke(policies, [packet]);
            SessionSandboxRunSnapshot Checked(SessionSandboxRunSnapshot packet)
            {
                if (packet.ProviderId != "hyperlight-unikraft") return packet;
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var service = typeof(SessionSandboxExecutionService).Assembly.GetType("LocalGPT.Services.CheckedGuestProtocol")!;
                var protocol = Activator.CreateInstance(service);
                var decision = (AcornDecision)service.GetMethod("DecideGuest", flags)!.Invoke(protocol, [packet])!;
                var attempt = (ZergAttempt)service.GetMethod("GuestAttempt", flags)!.Invoke(protocol, [packet, packet.RunId])!;
                return packet with { GuestExecution = new(decision, attempt) };
            }
            var fixtureRuntime = new SessionSandboxRuntimeIdentity("0.19.1", Digest("guest image"), Digest("guest launcher"));
            string VerifyReplay(string task, int expected, bool learned)
            {
                var probe = Guid.NewGuid();
                Check(Select(probe, task).Models.SequenceEqual([routes[expected]]), "Unexpected initial role choice.");
                using var db = factory.CreateDbContext();
                var prefix = $"selection:{probe}:";
                var saved = db.NutsNeuralRecords.Single(x => x.Key.StartsWith(prefix));
                var original = saved.Payload;
                var conditions = JsonNode.Parse(original)!["ConditionsSha256"]!.GetValue<string>();
                policies = Open();
                void RejectReplay(string field, Action<JsonNode> edit)
                {
                    var data = JsonNode.Parse(original)!;
                    edit(data);
                    saved.Payload = data.ToJsonString();
                    db.SaveChanges();
                    try
                    {
                        Select(probe, task);
                        throw new InvalidDataException($"Replayed a changed {field} in the role journal.");
                    }
                    catch (TargetInvocationException ex) when (ex.InnerException is InvalidOperationException) { }
                    Check(db.NutsNeuralRecords.AsNoTracking().Single(x => x.Key.StartsWith(prefix)).Payload == saved.Payload,
                        "Rejected replay replaced its original evidence.");
                }
                RejectReplay("model revision", data => data["Selected"]![0]!["ModelRevision"] = "different");
                RejectReplay("role winner", data => data["Selected"]![0] = data["Eligible"]!.AsArray()
                    .Single(route => route!["RouteKey"]!.GetValue<string>() != routes[expected])!.DeepClone());
                if (learned)
                {
                    RejectReplay("missing score", data => data["Scores"]!.AsObject().Remove(routes[expected]));
                    RejectReplay("score ordering", data =>
                    {
                        data["Scores"]![routes[0]] = 0.1;
                        data["Scores"]![routes[1]] = 0.9;
                    });
                }
                RejectReplay("run identity", data => data["RunId"] = Guid.NewGuid());
                RejectReplay("eligible revision", data => data["Eligible"]![0]!["ModelRevision"] = "different");
                RejectReplay("missing selection", data => data["Selected"] = null);
                RejectReplay("missing score table", data => data["Scores"] = null);
                saved.Payload = original;
                db.SaveChanges();
                Check(Select(probe, task).Models.SequenceEqual([routes[expected]]), "Unchanged frozen choice failed replay.");
                Console.WriteLine($"Passed frozen role replay, route revision, null record and evidence preservation controls (learned={learned}).");
                return conditions;
            }
            var conditions = VerifyReplay("Settings only", 1, false);
            var families = Enumerable.Range(0,51).Select(i => new NutsFunctionalFamily("held-" + i, Digest("task " + i),
                i == 50, Digest("expected " + i))).ToArray();
            string ExactHash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
            if (nativeGuest) families[0] = families[0] with { ExpectedOutputSha256 = ExactHash("20") };
            var trial = new NutsTrialSpecification(conditions, .25, 3, plannerComparison || nativeGuest ? "hyperlight-unikraft" : "fixture-issuer",
                nativeGuest ? "hyperlight-python" : "fixture-language", nativeGuest ? "python" : "fixture-runtime", families)
                { Comparison = plannerComparison ? "source-planning-input-v1" : null };
            var trialId = Guid.NewGuid();
            if (strategyMode)
            {
                var native = args[0] is "--native-guest-strategies" or "--native-guest-strategies-v2" or "--native-guest-strategies-v3";
                var stops = args[0] is "--strategy-stops" or "--strategy-drafts";
                var version3 = args[0] is "--strategy-drafts" or "--native-guest-strategies-v3";
                var version2 = args[0] is "--strategy-stops" or "--native-guest-strategies-v2";
                var terminalFixture = new PlanningStopFixture(factory);
                var draftFixture = new DraftStopFixture(factory);
                var limits = args[0] == "--strategy-limits";
                var fixture = new GuestStrategyFixture(Path.Combine(keyDirectory.FullName, "strategies"), Open, native);
                families[0] = families[0] with { ExpectedOutputSha256 = ExactHash("20") };
                var spec = trial with { SandboxProviderId = "hyperlight-unikraft", Runtime = "python", LanguageKey = "hyperlight-python",
                    Comparison = version3 ? "guest-revision-v3" : version2 ? "guest-revision-v2" : "guest-revision-v1",
                    StrategyAuthorAssignments = version3 ? 2 : null, StrategyMaxMilliseconds = 600000 };
                object FreezeStrategies(NutsTrialSpecification value) => new { action = "freeze", scope, policy = candidate, trial = value };
                Check(!(await Act(FreezeStrategies(spec), confirmed: false)).Succeeded &&
                    !(await Act(FreezeStrategies(spec with { StrategyAuthorAssignments = version3 ? null : 2 }))).Succeeded &&
                    !(await Act(FreezeStrategies(spec with { StrategyAuthorAssignments = 0 }))).Succeeded &&
                    !(await Act(FreezeStrategies(spec with { StrategyMaxMilliseconds = null }))).Succeeded &&
                    !(await Act(FreezeStrategies(spec with { MinimumGain = .01 }))).Succeeded &&
                    !(await Act(FreezeStrategies(spec with { SandboxProviderId = "unverified" }))).Succeeded &&
                    !(await Act(FreezeStrategies(spec with { Comparison = null }))).Succeeded, "Invalid strategy freeze was accepted.");
                var frozen = Value(await Act(FreezeStrategies(spec), trialId));
                Check(frozen.GetProperty("PlannedRuns").GetInt32() == 459 &&
                    frozen.GetProperty("StrategyPlanSha256").GetString()?.Length == 64 &&
                    frozen.GetRawText() == Value(await Act(FreezeStrategies(spec), trialId)).GetRawText(),
                    "The 459-slot plan changed on approval replay.");
                Check(!(await Act(new { action = "activate", scope, trialId })).Succeeded, "A strategy trial accepted activation.");
                for (int family = 0; family < (native || limits ? 1 : families.Length); family++)
                {
                    var prompt = "task " + family;
                    for (int rep = 1; rep <= (native ? 1 : 3); rep++)
                    {
                        var allocated = new HashSet<string>();
                        for (int slot = 0; slot < 3; slot++)
                        {
                            var run = Guid.NewGuid();
                            var choice = Select(run, prompt);
                            Check(Select(run, prompt).Reason == choice.Reason, "Replay changed a strategy slot.");
                            var arm = new[] { "Ordinary", "Fixed", "Learned" }.Single(x => choice.Reason.Contains($"Assigned {x} strategy"));
                            var index = Array.IndexOf(routes, choice.Models.Single());
                            Check(allocated.Add(arm) && index == (arm == "Learned" ? 0 : 1), "A block reused an arm or served the wrong policy.");
                            var stopped = stops && family == 0 && rep == 1;
                            var status = stopped && !version3 ? arm switch { "Fixed" => 503, "Learned" => 504, _ => 200 } : 200;
                            var route = new NutsRouteRevision(routes[index], models[index].RevisionDigest);
                            var planning = stopped ? await terminalFixture.PlannerAsync(route, status) : new MultiModelCouncilStep
                            {
                                ProjectContext = new("test", [], [new(status, Digest("wire request " + run), [])
                                    { InputConditionsSha256 = Digest(limits && rep == 2 && slot == 1 ? "changed planner inputs" : $"planner input {family}/{rep}") }])
                            };
                            if (!stopped)
                                typeof(MultiModelCouncilStep).GetProperty("ExecutionRoute", BindingFlags.Instance | BindingFlags.NonPublic)!
                                    .SetValue(planning, route);
                            if (version3 && stopped)
                            {
                                planningMethod.Invoke(policies, [request, lastResult, team.Key, scope.Role, planning, assignments, 3L]);
                                using var mismatchDb = factory.CreateDbContext();
                                Check(!mismatchDb.NutsNeuralRecords.Any(x => x.Key == "planning-input:" + run),
                                    "Wrong source assignment limit was admitted.");
                            }
                            planningMethod.Invoke(policies, [request, lastResult, team.Key, scope.Role, planning, assignments, 2L]);
                            if (version3 && stopped)
                            {
                                draftFixture.Exercise(policies, request, lastResult, scope, arm, planning, route);
                                policies = Open();
                                continue;
                            }
                            if (stopped || (!native && !limits && !version2 && family == 0 && rep == 1 && slot == 0))
                            {
                                terminalFixture.Exercise(policies, request, lastResult, scope, stopped ? arm : "Ordinary", !version2, planning);
                                policies = Open();
                                if (stopped) continue;
                            }
                            var commit = Source("strategy-source-" + run, run, index, null, prompt);
                            commit.EvidenceKind = "CommittedSource";
                            commit.Evaluator = "council.source.commit";
                            commit.RelatedRouteKey = routes[index];
                            commit.RelatedSourceSha256 = native ? ExactHash(GuestStrategyFixture.Miss) : Digest("fixture file " + run);
                            commit.ExecutionConditionsSha256 = Digest("wire " + run);
                            Persist(commit);
                            if (native)
                            {
                                await fixture.RunBlockMember(run, scope.ProjectId, prompt, arm, models[index]);
                                policies = Open();
                                continue;
                            }
                            var initial = Checked(new SessionSandboxRunSnapshot
                            {
                                RunId = Guid.NewGuid(), SessionId = run, ProjectId = commit.ProjectId,
                                ProviderId = spec.SandboxProviderId, LanguageKey = spec.LanguageKey, Runtime = spec.Runtime, Status = "Queued",
                                StartedUtc = DateTimeOffset.UtcNow, SourceSha256 = commit.RelatedSourceSha256,
                                ExpectedOutputSha256 = families[family].ExpectedOutputSha256,
                                OutputEvaluatorRevision = SessionSandboxRunSnapshot.StdoutEvaluatorRevision
                            });
                            Issue(initial);
                            var pass = arm == "Learned" || families[family].NegativeControl;
                            var mismatch = limits && rep == 3 && arm == "Fixed";
                            var late = limits && rep == 1 && slot == 1;
                            Issue(Checked(initial with
                            {
                                RuntimeIdentity = fixtureRuntime, Status = pass || mismatch ? "Completed" : "Timed out",
                                CompletedUtc = late ? initial.StartedUtc.AddMinutes(11) : DateTimeOffset.UtcNow,
                                ExitCode = pass || mismatch ? 0 : null, ObservedOutputSha256 = pass ? initial.ExpectedOutputSha256 :
                                    mismatch ? Digest("mismatch") : null,
                                Outcome = pass ? SessionSandboxOutcomeKind.Verified :
                                    mismatch ? SessionSandboxOutcomeKind.OutputMismatch : SessionSandboxOutcomeKind.TimedOut,
                                OutcomeEvaluatorRevision = SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision
                            }));
                            if (family == 0 && slot == 1) policies = Open();
                        }
                    }
                }
                var assessment = Value(await Act(new { action = "assess", scope, trialId }));
                var report = assessment.GetProperty("StrategyEvaluation");
                var detail = (await Inspect(new { scope, trialId })).GetProperty("StrategyEvidence");
                if (limits)
                {
                    Check(assessment.GetProperty("OverBudget").GetInt32() == 1 && assessment.GetProperty("UnmatchedBlocks").GetInt32() == 1 &&
                        assessment.GetProperty("RecordedActions").GetInt32() == 18 && assessment.GetProperty("RecordedMilliseconds").GetInt64() >= 660000 &&
                        report.GetProperty("Observed").GetInt32() == 8 && !report.GetProperty("MeetsThresholds").GetBoolean() &&
                        report.GetProperty("Totals").EnumerateArray().Sum(x => x.GetProperty("Unmeasured").GetInt32()) == 4,
                        "Budget overrun, mismatched planning block or pending preview got credit.");
                    Console.WriteLine("PASS elapsed budget, unmatched planner input and pending revision retained separately.");
                    return;
                }
                Check(report.GetProperty("Observed").GetInt32() == (native ? 3 : 459) &&
                    report.GetProperty("MeetsThresholds").GetBoolean() == !native && !assessment.GetProperty("Activated").GetBoolean() &&
                    assessment.GetProperty("StrategyPlanSha256").GetString() == frozen.GetProperty("StrategyPlanSha256").GetString() &&
                    assessment.GetProperty("UnmatchedBlocks").GetInt32() == 0, "Incorrect assessment or changed plan: " + assessment);
                if (native)
                {
                    var paths = detail.GetProperty("Paths").EnumerateArray().ToDictionary(x => x.GetProperty("Strategy").GetString()!);
                    Check(assessment.GetProperty("ReviewedRevisions").GetInt32() == 2 &&
                        paths["Ordinary"].GetProperty("Actions").GetInt32() == 2 &&
                        paths["Ordinary"].GetProperty("Delivery").GetString() == "Incorrect" &&
                        paths["Fixed"].GetProperty("Actions").GetInt32() == 4 &&
                        paths["Fixed"].GetProperty("Delivery").GetString() == "Incorrect" &&
                        paths["Learned"].GetProperty("Actions").GetInt32() == 4 &&
                        paths["Learned"].GetProperty("Delivery").GetString() == "Verified" &&
                        paths.Values.All(x => x.GetProperty("Milliseconds").GetInt64() > 0),
                        "The native comparison lost the original, revised outcome or effort.");
                }
                else
                {
                    Check(report.GetProperty("ChangedDecisions").GetInt32() == 150 &&
                        report.GetProperty("Totals").EnumerateArray().All(x => x.GetProperty("Actions").GetInt32() == (stops ? 305 : 306)) &&
                        detail.GetProperty("ReceiptCount").GetInt32() == 459 &&
                        (await Inspect(new { scope, trialId, page = 9 })).GetProperty("StrategyEvidence").GetProperty("Export").GetProperty("Receipts").GetArrayLength() == 9,
                        "Wrong action totals, changed decisions or inspection coverage.");
                    Check(Select(Guid.NewGuid(), "task 0").Models.Single() == routes[1], "A completed family allocated another experiment role.");
                }
                Check(!(await Act(new { action = "activate", scope, trialId })).Succeeded, "Assessment bypassed the activation boundary.");
                if (args.Length == 2)
                {
                    var directory = Directory.CreateDirectory(args[1]);
                    if (directory.EnumerateFileSystemInfos().Any()) throw new IOException("Use an empty fixture directory.");
                    var pages = detail.GetProperty("Export").GetProperty("PageCount").GetInt32();
                    for (int page = 0; page < pages; page++)
                    {
                        var export = (await Inspect(new { scope, trialId, page })).GetProperty("StrategyEvidence").GetProperty("Export");
                        Check(export.GetProperty("EvidenceSha256").GetString() == assessment.GetProperty("StrategyEvidenceSha256").GetString(),
                            "Page digest differs from approved assessment.");
                        using var output = new FileStream(Path.Combine(directory.FullName, $"{page}.json"), FileMode.CreateNew);
                        JsonSerializer.Serialize(output, export);
                    }
                    Console.WriteLine("Fixture plan " + frozen.GetProperty("StrategyPlanSha256").GetString());
                    Console.WriteLine("Fixture evidence " + assessment.GetProperty("StrategyEvidenceSha256").GetString());
                }
                if (stops)
                {
                    if (version3) await draftFixture.CheckAssessmentAsync(assessment, detail,
                        async () => Value(await Act(new { action = "assess", scope, trialId })));
                    else terminalFixture.CheckAssessment(assessment, detail);
                    await terminalFixture.CheckConflictsAsync(async () => Value(await Act(new { action = "assess", scope, trialId })));
                }
                using (var db = factory.CreateDbContext())
                {
                    var changed = db.NutsNeuralRecords.First(x => x.Kind == (native ? "guest-revision" : stops ? "council-terminal" : "planning-input"));
                    changed.Payload += " ";
                    db.SaveChanges();
                }
                policies = Open();
                var rejected = Value(await Act(new { action = "assess", scope, trialId }));
                Check(!rejected.GetProperty("StrategyEvaluation").GetProperty("MeetsThresholds").GetBoolean() &&
                    (native ? rejected.GetProperty("ReviewedRevisions").GetInt32() == 1 :
                        rejected.GetProperty("StrategyEvaluation").GetProperty("Observed").GetInt32() < 459),
                    "Replacement evidence was accepted.");
                Value(await Act(new { action = "rollback", scope, trialId }));
                Check(!(await Act(new { action = "assess", scope, trialId })).Succeeded, "A rolled back trial stayed open.");
                Console.WriteLine(stops && version3 ? "PASS v3 exhausted drafts, 456 guest receipts, 915 actions, partial work, approval, consent, late changes and rollback." :
                    stops ? "PASS v2 terminal failures, 456 guest receipts, 915 actions, pending approval, consent, conflicts, tamper and rollback." :
                    native ? "PASS three protected strategies, five native guests, two reviewed fixture drafts, action counts, tamper rejection and rollback." :
                    "PASS 459 protected synthetic slots, timeout costs, matching inputs, approvals, restart, tamper rejection and rollback.");
                return;
            }
            var freeze = new { action = "freeze", scope, policy = candidate, trial };
            Check(Value(await Act(freeze, trialId)).GetProperty("PlannedRuns").GetInt32() == 306, "Incomplete plan.");
            var reserved = rows.ToArray();
            reserved[0] = reserved[0] with { Family = families[0].Id };
            await review.RejectAsync(policies, new { scope, recipe, dataset = reserved }, "reserved held-out family");
            Check((await Inspect(new { scope, trialId, page = 1 })).GetProperty("Families").GetArrayLength() == 1, "Frozen trial contracts were not inspectable.");
            Check(!Value(await Act(new { action = "activate", scope, trialId })).GetProperty("Activated").GetBoolean(), "Missing trial activated.");
            var linkedMethod = typeof(NutsNeuralPolicyService).GetMethod("GetCandidateInterventionsAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
            async Task<JsonElement> CandidateHistory(string receiptId)
            {
                using var db = factory.CreateDbContext();
                var item = db.CouncilLearningEvidence.Single(x => x.Id == receiptId);
                var record = new CouncilLearningCandidate("test", "version", "Reviewed", null, [item]);
                var pending = (Task)linkedMethod.Invoke(policies, [record, CancellationToken.None])!;
                await pending;
                return JsonSerializer.SerializeToElement(pending.GetType().GetProperty("Result")!.GetValue(pending));
            }
            var linked = (await CandidateHistory(rows[0].EvidenceId))[0];
            Check(linked.GetProperty("DatasetSha256").GetString() == manifest.GetProperty("DatasetSha256").GetString() &&
                linked.GetProperty("TrainingExamples").GetInt32() == 10 && linked.GetProperty("ValidationExamples").GetInt32() == 2 &&
                linked.GetProperty("Routes").GetInt32() == 2 && linked.GetProperty("PlannedRuns").GetInt64() == 306 &&
                linked.GetProperty("LastAssessment").GetProperty("AssessedRuns").GetInt32() == 0 &&
                !linked.GetRawText().Contains(families[0].ExpectedOutputSha256), "Operator summary lost provenance or exposed a frozen oracle.");
            var optOut = Guid.NewGuid();
            request.IncludeMemory = false;
            Check(Select(optOut, "task 0").Models.Single() == routes[1], "Opt-out used learned ranking.");
            request.IncludeMemory = true;
            using (var db = factory.CreateDbContext())
                Check(db.NutsNeuralRecords.Count(x => x.Kind == "selection") == 1, "Opt-out was journaled.");

            await ChatSelectionFixture.VerifyAsync(factory, policies, models, routes, selectionMethod, Digest);

            if (nativeGuest)
            {
                // Only the role choice and source commit are fixtures. The live issuer owns both transitions,
                // including the ACORN contract, ZERG attempt, image and launcher identity and complete stdout.
                IPlatformRuntimeService platform = OperatingSystem.IsWindows()
                    ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
                var provider = new HyperlightUnikraftSessionSandboxProvider(platform);
                var constructor = typeof(SessionSandboxExecutionService).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
                    .Single(candidate => candidate.GetParameters().Length == 5);
                var storage = Path.Combine(keyDirectory.FullName, "sandbox");
                async Task<SessionSandboxRunSnapshot> Execute(Guid run, string source, string? expected, Guid? repair = null)
                {
                    using var host = (SessionSandboxExecutionService)constructor.Invoke(
                        [new ISessionSandboxExecutionProvider[] { provider }, NullLogger<SessionSandboxExecutionService>.Instance, platform, policies, storage]);
                    var result = host.Start(new(run, run, scope.ProjectId, trial.LanguageKey, source, UserConfirmed: true)
                        { ExpectedStandardOutput = expected, RepairOfRunId = repair });
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(145));
                    while (result.CompletedUtc == null)
                    {
                        await Task.Delay(50, deadline.Token);
                        result = host.ListRuns(run).Single(x => x.RunId == result.RunId);
                    }
                    await host.StopAsync(deadline.Token);
                    Check(result.RuntimeIdentity != null && result.OutputMatchesExpected.HasValue,
                        $"Native guest was unmeasured ({result.Outcome}).");
                    return result;
                }
                async Task<SessionSandboxRunSnapshot> FirstAttempt(string prompt, int baselineIndex, string source, string expected)
                {
                    var run = Guid.NewGuid();
                    var chosen = Select(run, prompt, baselineIndex);
                    var index = Array.IndexOf(routes, chosen.Models.Single());
                    var commit = Source("native-" + run, run, index, null, prompt);
                    commit.EvidenceKind = "CommittedSource";
                    commit.Evaluator = "council.source.commit";
                    commit.RelatedRouteKey = routes[index];
                    commit.RelatedSourceSha256 = ExactHash(source);
                    commit.ExecutionConditionsSha256 = Digest("inputs " + prompt);
                    Persist(commit);
                    return await Execute(run, source, expected);
                }
                const string correct = "print(sum([9, 8, 3]))";
                var miss = await FirstAttempt("task 0", 1, "print(sum([9, -4, 8, 3]))", "20");
                policies = Open();
                var repair = await Execute(miss.SessionId, correct, null, miss.RunId);
                var hit = await FirstAttempt("task 0", 1, correct, "20");
                policies = Open();
                var page = await Inspect(new { scope, trialId });
                var joined = page.GetProperty("GuestEvidence").EnumerateArray().ToArray();
                Check(repair.GuestExecution?.Previous?.Attempt.Id == miss.RunId && repair.OutputMatchesExpected == true &&
                    page.GetProperty("JoinedGuestRuns").GetInt32() == 2 && joined.Length == 2 &&
                    joined[0].GetProperty("GuestRunId").GetGuid() == miss.RunId && !joined[0].GetProperty("Passed").GetBoolean() &&
                    joined[1].GetProperty("GuestRunId").GetGuid() == hit.RunId && joined[1].GetProperty("Passed").GetBoolean(),
                    "The original measurements changed after restart or the revision was credited.");
                var interim = Value(await Act(new { action = "assess", scope, trialId }));
                Check(interim.GetProperty("Evaluation").GetProperty("AssessedRuns").GetInt32() == 2 &&
                    !interim.GetProperty("Activated").GetBoolean(), "A partial comparison changed activation.");
                Value(await Act(new { action = "rollback", scope, trialId }));
                var development = scope with { Evaluator = "council.guest.stdout", EvaluatorRevision = SessionSandboxRunSnapshot.StdoutEvaluatorRevision };
                var developmentFamilies = Enumerable.Range(1, 3).Select(i => new NutsGuestTrainingFamily("native-" + i,
                    Digest("native fixture " + i), i == 3, ExactHash((i * 2).ToString()))).ToArray();
                var plan = new NutsGuestTrainingSpecification(conditions, trial.SandboxProviderId, trial.LanguageKey, trial.Runtime, developmentFamilies);
                Value(await Act(new { action = "register-guest-training", scope = development, guestTraining = plan }));
                for (int i = 1; i <= 3; i++)
                    await FirstAttempt("native fixture " + i, i % 2, i == 2 ? "print(2)" : $"print({i} * 2)", (i * 2).ToString());
                policies = Open();
                var nativeRows = (await Inspect(new { scope = development })).GetProperty("AdmissionCandidates").EnumerateArray()
                    .Select(x => new NutsDatasetSelection(x.GetProperty("Id").GetString()!, x.GetProperty("Family").GetString()!,
                        x.GetProperty("Validation").GetBoolean())).ToArray();
                Check(nativeRows.Length == 3, "The three isolated training receipts were not recovered.");
                var nativeDigest = await review.CheckAsync(policies, development, recipe, nativeRows);
                var trained = Value(await Act(new { action = "train", scope = development, recipe, dataset = nativeRows }));
                Check(trained.GetProperty("DatasetSha256").GetString() == nativeDigest, "The native guest dataset changed after review.");
                policies = Open();
                Check((await Inspect(new { scope = development, policy = trained.GetProperty("Revision").GetString() }))
                    .GetProperty("ProvenanceCurrent").GetBoolean(), "Native guest training provenance was lost.");
                Console.WriteLine("PASS six native Hyperlight runs with fixture Council sources: two original grades, one separate repair, three development grades, isolated training and reload.");
                return;
            }

            for (int family = 0; family < families.Length; family++)
            {
                for (int slot = 0; slot < 6; slot++)
                {
                    var run = Guid.NewGuid();
                    var task = "task " + family;
                    var selected = Select(run, task);
                    Check(Select(run, task).Reason == selected.Reason, "Replay allocated another slot.");
                    var index = Array.IndexOf(routes, selected.Models.Single());
                    if (plannerComparison)
                    {
                        var step = new MultiModelCouncilStep
                        {
                            ProjectContext = new("test", [], [new(200, Digest("wire request " + run), [])
                                { InputConditionsSha256 = Digest($"planner input {family}/{slot / 2}") }])
                        };
                        var route = typeof(MultiModelCouncilStep).GetProperty("ExecutionRoute", BindingFlags.Instance | BindingFlags.NonPublic)!;
                        route.SetValue(step, new NutsRouteRevision(routes[index], "stale"));
                        planningMethod.Invoke(policies, [request, lastResult, team.Key, scope.Role, step, assignments, 2L]);
                        using (var db = factory.CreateDbContext())
                            Check(!db.NutsNeuralRecords.Any(x => x.Key == "planning-input:" + run),
                                "A planning request from a different model revision was admitted.");
                        route.SetValue(step, new NutsRouteRevision(routes[index], models[index].RevisionDigest));
                        planningMethod.Invoke(policies, [request, lastResult, team.Key, scope.Role, step, assignments, 2L]);
                        planningMethod.Invoke(policies, [request, lastResult, team.Key, scope.Role, step, assignments, 2L]);
                    }
                    var commit = Source("commit-" + run, run, index, null, task);
                    commit.EvidenceKind = "CommittedSource";
                    commit.Evaluator = "council.source.commit";
                    commit.RelatedRouteKey = routes[index];
                    commit.RelatedSourceSha256 = Digest("file " + run);
                    commit.ExecutionConditionsSha256 = Digest("wire " + (plannerComparison ? run.ToString() : family.ToString()));
                    var greenfield = family == 0 && slot == 1;
                    CodeGenerationDraftProgress? output = null;
                    if (greenfield)
                    {
                        commit.ProjectId = Guid.NewGuid();
                        commit.ProjectRevisionId = Guid.NewGuid();
                        output = new(run, commit.ProjectId, commit.ProjectRevisionId, "Draft", "", "", "", "", [],
                            new Dictionary<string, string>(), true, "ReviewedSourceDraft", "");
                        using var db = factory.CreateDbContext();
                        db.CodeGenerationChangeReviews.Add(new() { Id = run, CouncilRunId = run, ProjectId = commit.ProjectId,
                            ProjectRevisionId = commit.ProjectRevisionId });
                        db.SaveChanges();
                    }
                    Persist(commit);
                    var queue = new SessionSandboxRunSnapshot
                    {
                        RunId = Guid.NewGuid(), SessionId = run, ProjectId = commit.ProjectId,
                        ProviderId = trial.SandboxProviderId, LanguageKey = trial.LanguageKey, Runtime = trial.Runtime, Status = "Queued",
                        StartedUtc = DateTimeOffset.UtcNow, SourceSha256 = commit.RelatedSourceSha256,
                        ExpectedOutputSha256 = families[family].ExpectedOutputSha256, OutputEvaluatorRevision = SessionSandboxRunSnapshot.StdoutEvaluatorRevision
                    };
                    queue = Checked(queue);
                    if (output != null)
                    {
                        void Bind(CodeGenerationDraftProgress target) => draftMethod.Invoke(policies, [request, lastResult, team.Key, target]);
                        bool Has(string key)
                        {
                            using var db = factory.CreateDbContext();
                            return db.NutsNeuralRecords.Any(x => x.Key == key + run);
                        }
                        Issue(queue);
                        Check(!Has("claim:"), "An existing draft was backfilled without a live binding.");
                        Bind(output with { ReviewId = Guid.NewGuid() });
                        Bind(output with { ProjectRevisionId = Guid.NewGuid() });
                        request.SaveToMemory = false;
                        Bind(output);
                        request.SaveToMemory = true;
                        request.ProjectId = Guid.NewGuid();
                        Bind(output);
                        request.ProjectId = scope.ProjectId;
                        Check(!Has("draft-project:"), "A different run, revision, or origin, or an opted-out request, issued a binding.");
                        Bind(output);
                        Bind(output);
                        Bind(output with { ProjectId = Guid.NewGuid() });
                        Check(Has("draft-project:"), "The live coordinator target was lost.");
                        Issue(queue with { RunId = Guid.NewGuid(), ProjectId = scope.ProjectId });
                        var differentRevision = Guid.NewGuid();
                        using (var db = factory.CreateDbContext())
                            db.CouncilLearningEvidence.Where(x => x.Id == commit.Id).ExecuteUpdate(set => set.SetProperty(x => x.ProjectRevisionId, differentRevision));
                        Issue(queue);
                        Check(!Has("claim:"), "Wrong output project or source revision was admitted.");
                        using (var db = factory.CreateDbContext())
                            db.CouncilLearningEvidence.Where(x => x.Id == commit.Id).ExecuteUpdate(set => set.SetProperty(x => x.ProjectRevisionId, commit.ProjectRevisionId));
                    }
                    if (family == 0 && slot == 0)
                    {
                        if (plannerComparison)
                            Issue(queue with { GuestExecution = null });
                        Issue(queue with { RunId = Guid.NewGuid(), SourceSha256 = Digest("unrelated") });
                        Issue(queue with { RunId = Guid.NewGuid(), ExpectedOutputSha256 = Digest("oracle chosen after generation") });
                        // Even if a later edit matches a committed file, it cannot become the trial's first attempt.
                        var previous = Guid.NewGuid();
                        var revision = Guid.NewGuid();
                        Issue(queue with
                        {
                            RunId = revision,
                            GuestExecution = new(new(previous, "acorn/checked-guest-v1", "execute", "reviewed-source-repair", "Fixture",
                                new(previous, "session.sandbox.run", run.ToString("D"), SessionSandboxRunSnapshot.StdoutEvaluatorRevision,
                                    Digest("binding")), 2), new(revision, previous, null, "execution", "Queued", queue.StartedUtc),
                                new(new(previous, previous, null, "stdout", "OutputMismatch", queue.StartedUtc.AddSeconds(-2),
                                    queue.StartedUtc.AddSeconds(-1)), Digest("first"), Digest("wrong"),
                                    new("0.19.1", Digest("guest image"), Digest("guest launcher"))))
                        });
                        using var db = factory.CreateDbContext();
                        Check(!db.NutsNeuralRecords.Any(x => x.Kind == "claim"), "A different source was admitted to a trial.");
                    }
                    Issue(queue);
                    var terminal = queue with { Status = "Completed", CompletedUtc = DateTimeOffset.UtcNow, ExitCode = 0,
                        ObservedOutputSha256 = index == 0 || families[family].NegativeControl ? queue.ExpectedOutputSha256 : Digest("incorrect") };
                    var identity = mixedRuntime && family == 0 && slot == 1
                        ? fixtureRuntime with { GuestImageSha256 = Digest("another verified image") } : fixtureRuntime;
                    terminal = terminal with
                    {
                        RuntimeIdentity = identity,
                        Outcome = terminal.OutputMatchesExpected == true ? SessionSandboxOutcomeKind.Verified : SessionSandboxOutcomeKind.OutputMismatch,
                        OutcomeEvaluatorRevision = SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision
                    };
                    terminal = Checked(terminal);
                    if (family == 0 && slot == 0)
                    {
                        Issue(Checked(terminal with { StartedUtc = queue.StartedUtc.AddSeconds(-1) }));
                        Issue(Checked(terminal with { Runtime = "different-runtime" }));
                        Issue(Checked(terminal with { CompletedUtc = queue.StartedUtc.AddSeconds(-1) }));
                        if (plannerComparison) Issue(terminal with { GuestExecution = queue.GuestExecution });
                        using var db = factory.CreateDbContext();
                        Check(!db.NutsNeuralRecords.Any(x => x.Kind == "effect"), "A different launch completed an existing claim.");
                    }
                    Issue(terminal);
                    Issue(terminal with { RuntimeIdentity = identity with { GuestImageSha256 = Digest("changed guest image") } });
                    using (var db = factory.CreateDbContext())
                    using (var observed = JsonDocument.Parse(db.NutsNeuralRecords.Single(x => x.Key == "effect:" + queue.RunId).Payload))
                    {
                        var effect = observed.RootElement;
                        Check(effect.GetProperty("RuntimeIdentity").GetProperty("GuestImageSha256").GetString() == identity.GuestImageSha256 &&
                            effect.GetProperty("Outcome").GetString() == terminal.Outcome.ToString() &&
                            effect.GetProperty("EvaluatorRevision").GetString() == SessionSandboxRunSnapshot.StdoutEvaluatorRevision &&
                            effect.GetProperty("OutcomeEvaluatorRevision").GetString() == SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision,
                            "The live observation lost its runtime or evaluator identity, or a duplicate changed the record.");
                    }
                    if (greenfield)
                    {
                        using var db = factory.CreateDbContext();
                        var effect = JsonDocument.Parse(db.NutsNeuralRecords.Single(x => x.Key == "effect:" + queue.RunId).Payload).RootElement;
                        var target = effect.GetProperty("Binding").GetProperty("DraftProject");
                        Check(target.GetProperty("CouncilRunId").GetGuid() == run && target.GetProperty("TrialId").GetGuid() == trialId &&
                            target.GetProperty("OriginProjectId").GetGuid() == scope.ProjectId && target.GetProperty("OriginRevisionId").GetGuid() == scope.ProjectRevisionId &&
                            target.GetProperty("OutputProjectId").GetGuid() == commit.ProjectId && target.GetProperty("OutputRevisionId").GetGuid() == commit.ProjectRevisionId,
                            "The effect did not retain both authoritative scopes.");
                    }
                    if (family == 15 && slot == 0) policies = Open();
                }
            }
            if (mixedRuntime)
            {
                var result = Value(await Act(new { action = "activate", scope, trialId }));
                Check(result.GetProperty("RuntimeChanged").GetBoolean() && result.GetProperty("JoinedGuestRuns").GetInt32() == 0 &&
                    !result.GetProperty("Activated").GetBoolean(), "A trial combined measurements from different guest images.");
                Console.WriteLine("PASS mixed runtime identities blocked qualification of 306 otherwise valid fixture observations.");
                return;
            }
            // Introduce wire-input drift on one synthetic arm, then restore the unchanged positive control fixture.
            using (var db = factory.CreateDbContext())
            {
                var fixture = db.NutsNeuralRecords.First(x => x.Kind == (plannerComparison ? "planning-input" : "effect"));
                var original = fixture.Payload;
                var changed = System.Text.Json.Nodes.JsonNode.Parse(original)!;
                if (plannerComparison)
                    changed["OtherRolesSha256"] = Digest("changed comparison assignments");
                else
                    changed["Binding"]!["InputConditionsSha256"] = Digest("changed provider inputs");
                fixture.Payload = changed.ToJsonString();
                await db.SaveChangesAsync();
                var drift = Value(await Act(new { action = "activate", scope, trialId }));
                Check(!drift.GetProperty("Activated").GetBoolean() && drift.GetProperty("FamiliesWithInputDrift").GetInt32() == 1,
                    "The gate accepted different comparison inputs.");
                if (plannerComparison)
                    Check(drift.GetProperty("ComparablePairs").GetInt32() == 152 &&
                        drift.GetProperty("Evaluation").GetProperty("AssessedRuns").GetInt32() == 304,
                        "A changed pair also invalidated unrelated repetitions.");
                if (plannerComparison)
                {
                    db.NutsNeuralRecords.Remove(fixture);
                    await db.SaveChangesAsync();
                    var missing = Value(await Act(new { action = "assess", scope, trialId }));
                    Check(missing.GetProperty("PairsMissingPlanningInput").GetInt32() == 1 &&
                        missing.GetProperty("ComparablePairs").GetInt32() == 152 &&
                        missing.GetProperty("Evaluation").GetProperty("AssessedRuns").GetInt32() == 304,
                        "A missing planner receipt was counted or invalidated unrelated repetitions.");
                    db.NutsNeuralRecords.Add(fixture);
                }
                fixture.Payload = original;
                await db.SaveChangesAsync();
            }
            var lastPage = await Inspect(new { scope, trialId, page = 6 });
            Check(lastPage.GetProperty("JoinedGuestRuns").GetInt32() == 306 &&
                lastPage.GetProperty("GuestEvidence").GetArrayLength() == 6 &&
                !lastPage.GetProperty("GuestEvidence").GetRawText().Contains("ObservedOutputSha256"),
                "The joined trial was incomplete or disclosed observed answers.");
            using (var db = factory.CreateDbContext())
            {
                var fixture = db.NutsNeuralRecords.First(x => x.Kind == "effect");
                var binding = JsonDocument.Parse(fixture.Payload).RootElement.GetProperty("Binding");
                var run = binding.GetProperty("CouncilRunId").GetGuid();
                var claim = db.NutsNeuralRecords.Single(x => x.Key == "claim:" + run);
                var selection = db.NutsNeuralRecords.Single(x => x.Key == $"selection:{run}:{claim.Scope}");
                var commit = db.CouncilLearningEvidence.Single(x => x.RunId == run && x.EvidenceKind == "CommittedSource");
                async Task Reject(string reason)
                {
                    await db.SaveChangesAsync();
                    policies = Open();
                    var result = Value(await Act(new { action = "activate", scope, trialId }));
                    Check(!result.GetProperty("Activated").GetBoolean() && !result.GetProperty("Evaluation").GetProperty("Qualified").GetBoolean()
                        && result.GetProperty("JoinedGuestRuns").GetInt32() < 306, "Accepted " + reason);
                }
                async Task Alter(NutsNeuralRecord row, string reason, Action<System.Text.Json.Nodes.JsonNode> edit)
                {
                    var original = row.Payload;
                    var data = System.Text.Json.Nodes.JsonNode.Parse(original)!;
                    edit(data);
                    row.Payload = data.ToJsonString();
                    await Reject(reason);
                    row.Payload = original;
                    await db.SaveChangesAsync();
                }
                await Alter(fixture, "a different claim", x => x["Binding"]!["SourceReceiptId"] = "unrelated");
                await Alter(fixture, "a reversed grade", x => x["Passed"] = !x["Passed"]!.GetValue<bool>());
                await Alter(fixture, "a missing observation", x => x["ObservedOutputSha256"] = null);
                await Alter(fixture, "a truncated result", x => x["Outcome"] = (int)SessionSandboxOutcomeKind.OutputTruncated);
                await Alter(fixture, "an older evaluator", x => x["OutcomeEvaluatorRevision"] = "outdated");
                await Alter(fixture, "a substituted finish time", x => x["CompletedUtc"] = DateTimeOffset.UtcNow);
                await Alter(fixture, "a missing finish time", x => x["CompletedUtc"] = null);
                await Alter(fixture, "a runtime switch", x => x["RuntimeIdentity"]!["GuestImageSha256"] = Digest("other image"));
                await Alter(fixture, "an unknown launcher", x => x["RuntimeIdentity"]!["LauncherSha256"] = null);
                await Alter(selection, "a different route", x => x["Selected"]![0]!["ModelRevision"] = "stale");
                await Alter(db.NutsNeuralRecords.Single(x => x.Kind == "trial"), "a changed frozen threshold",
                    x => x["Manifest"]!["MinimumGain"] = 0.1);
                var proof = db.NutsNeuralRecords.Single(x => x.Key == "guest-proof:" + fixture.Key);
                var originalProof = proof.Payload;
                proof.Payload = db.NutsNeuralRecords.First(x => x.Key == "guest-proof:" + claim.Key).Payload;
                await Reject("a proof for another journal entry");
                proof.Payload = originalProof;
                claim.Kind = "missing";
                await Reject("a missing queue claim");
                claim.Kind = "claim";
                var originalSource = commit.RelatedSourceSha256;
                commit.RelatedSourceSha256 = Digest("superseded");
                await Reject("changed source bytes");
                commit.RelatedSourceSha256 = originalSource;
                var orphan = System.Text.Json.Nodes.JsonNode.Parse(fixture.Payload)!;
                orphan["Binding"]!["CouncilRunId"] = Guid.NewGuid();
                var extra = new NutsNeuralRecord { Key = "effect:" + Guid.NewGuid(), Scope = fixture.Scope, Kind = "effect", Payload = orphan.ToJsonString() };
                db.NutsNeuralRecords.Add(extra);
                await Reject("an unallocated guest effect");
                db.NutsNeuralRecords.Remove(extra);
                await db.SaveChangesAsync();
            }
            var activated = Value(await Act(new { action = "activate", scope, trialId }));
            Check(activated.GetProperty("Activated").GetBoolean(), "The complete test-only comparison failed: " + activated);
            if (plannerComparison)
                Check(activated.GetProperty("PairsChangingModel").GetInt32() == 153, "Exact route changes were not counted.");
            policies = Open();
            VerifyReplay("Unseen future task", 0, true);
            using (var db = factory.CreateDbContext())
            {
                var receipt = db.NutsNeuralRecords.First(x => x.Kind == "effect");
                var original = receipt.Payload;
                var changed = System.Text.Json.Nodes.JsonNode.Parse(original)!;
                changed["CompletedUtc"] = DateTimeOffset.UtcNow;
                receipt.Payload = changed.ToJsonString();
                await db.SaveChangesAsync();
                policies = Open();
                Check(Select(Guid.NewGuid(), "Changed qualification").Models.Single() == routes[1],
                    "A different but internally consistent measurement replaced the activated comparison.");
                receipt.Payload = "{";
                await db.SaveChangesAsync();
                Check(Select(Guid.NewGuid(), "Unreadable qualification").Models.Single() == routes[1],
                    "An unreadable receipt prevented fallback to configured routing.");
                receipt.Payload = original;
                await db.SaveChangesAsync();
                Check(Select(Guid.NewGuid(), "Restored qualification").Models.Single() == routes[0], "The original approval was lost.");
            }
            policies = new(factory, evidence, new NutsNeuralRanker(), new NutsTransferEvaluation(), new EphemeralDataProtectionProvider());
            Check(Select(Guid.NewGuid(), "Different profile").Models.Single() == routes[1] &&
                !(await Act(new { action = "activate", scope, trialId })).Succeeded,
                "An unrelated key ring served or approved a copied trial.");
            policies = Open();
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

            var guestScope = scope with { Evaluator = "council.guest.stdout", EvaluatorRevision = SessionSandboxRunSnapshot.StdoutEvaluatorRevision };
            var guestFamilies = Enumerable.Range(0, 4).Select(i => new NutsGuestTrainingFamily("guest-dev-" + i,
                Digest("Guest development prompt " + i), i == 2, Digest("Guest oracle " + i))).ToArray();
            var trainingPlan = new NutsGuestTrainingSpecification(conditions, "fixture-issuer", "fixture-language", "fixture-runtime", guestFamilies);
            var registration = new { action = "register-guest-training", scope = guestScope, guestTraining = trainingPlan };
            var registrationId = Guid.NewGuid();
            var beforeReservation = rows.ToArray();
            beforeReservation[0] = beforeReservation[0] with { Family = "ＧＵＥＳＴ-ＤＥＶ-２" };
            await review.CheckAsync(policies, scope, recipe, beforeReservation);
            var conflictsWithPriorPolicy = trainingPlan with
            {
                Families = guestFamilies.Select((f, index) => f with
                {
                    Id = index == 2 ? "ＴＲＡＩＮＩＮＧ-０" : $"distinct-family-{index}",
                    PromptSha256 = Digest($"Different guest input {index}")
                }).ToArray()
            };
            Check(!(await Act(registration, confirmed: false)).Succeeded, "Guest training was registered without approval.");
            Check(Value(await Act(registration, registrationId)).GetProperty("GuestTrainingPlanId").GetGuid() == registrationId &&
                !(await Act(registration)).Succeeded, "Frozen guest-training families could be registered again.");
            policies = Open();
            int journalBefore;
            await using (var snapshot = factory.CreateDbContext())
                journalBefore = await snapshot.NutsNeuralRecords.CountAsync();
            await review.RejectAsync(policies, new { scope, recipe, dataset = beforeReservation }, "historical");
            Check(!(await Act(train with { dataset = beforeReservation.ToList() })).Succeeded,
                "An earlier review overrode a guest validation reservation after restart.");
            var sameSplit = rows.ToArray();
            sameSplit[^1] = sameSplit[^1] with { Family = guestFamilies[2].Id };
            await review.CheckAsync(policies, scope, recipe, sameSplit);
            var reusedPrompt = Source("guest-prompt-alias", Guid.NewGuid(), 0, true, "Guest development prompt 3");
            reusedPrompt.PromptSha256 = reusedPrompt.PromptSha256.ToLowerInvariant();
            Persist(reusedPrompt);
            var relabelledGuestPrompt = rows.Append(new NutsDatasetSelection(reusedPrompt.Id, "unrelated-label", true)).ToArray();
            await review.RejectAsync(policies, new { scope, recipe, dataset = relabelledGuestPrompt }, "historical");
            Check(!(await Act(train with { dataset = relabelledGuestPrompt.ToList() })).Succeeded,
                "An aliased guest training prompt entered validation.");
            Check(!(await Act(registration with { guestTraining = conflictsWithPriorPolicy })).Succeeded,
                "A guest validation reservation crossed an existing training family.");
            await using (var snapshot = factory.CreateDbContext())
                Check(await snapshot.NutsNeuralRecords.CountAsync() == journalBefore, "A rejected split left a journal entry.");
            Console.WriteLine("Passed guest and ordinary split reservations in both orders, restart, stale review and prompt alias controls.");
            for (var index = 0; index < guestFamilies.Length; index++)
            {
                var family = guestFamilies[index];
                var run = Guid.NewGuid();
                var route = index % 2;
                Select(run, "Guest development prompt " + index, route);
                var commit = Source("guest-commit-" + index, run, route, null, "Guest development prompt " + index);
                commit.Evaluator = "council.source.commit";
                commit.EvidenceKind = "CommittedSource";
                commit.ExecutionConditionsSha256 = Digest("provider inputs " + index);
                commit.RelatedSourceSha256 = Digest("actual committed source " + index);
                commit.RelatedRouteKey = routes[route];
                Persist(commit);
                var queued = new SessionSandboxRunSnapshot { RunId = Guid.NewGuid(), SessionId = run, ProjectId = scope.ProjectId,
                    ProviderId = trainingPlan.SandboxProviderId, LanguageKey = trainingPlan.LanguageKey, Runtime = trainingPlan.Runtime,
                    StartedUtc = DateTimeOffset.UtcNow, Status = "Queued", OutputEvaluatorRevision = guestScope.EvaluatorRevision,
                    ExpectedOutputSha256 = family.ExpectedOutputSha256, SourceSha256 = commit.RelatedSourceSha256 };
                var complete = queued with { CompletedUtc = DateTimeOffset.UtcNow, Status = "Completed", ExitCode = index == 3 ? 1 : 0,
                    RuntimeIdentity = fixtureRuntime, OutcomeEvaluatorRevision = SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision,
                    Outcome = index == 1 ? SessionSandboxOutcomeKind.OutputMismatch : SessionSandboxOutcomeKind.Verified,
                    ObservedOutputSha256 = index == 3 ? null : index == 1 ? Digest("wrong stdout") : family.ExpectedOutputSha256 };
                if (index == 0)
                {
                    Issue(complete);
                    Issue(queued with { ExpectedOutputSha256 = Digest("wrong oracle") });
                    Issue(queued with { SourceSha256 = Digest("wrong source") });
                    using var db = factory.CreateDbContext();
                    Check(!db.NutsNeuralRecords.Any(x => x.Key == "claim:" + run), "A guest was admitted without the frozen oracle and source.");
                }
                Issue(queued);
                policies = Open();
                Issue(queued with { RunId = Guid.NewGuid() });
                Issue(complete);
                Issue(complete);
            }
            var admitted = (await Inspect(new { scope = guestScope })).GetProperty("AdmissionCandidates");
            Check(admitted.GetArrayLength() == 3 && admitted.EnumerateArray().Count(x => x.GetProperty("Passed").GetBoolean()) == 2,
                "Expected exact and wrong guest stdout, with no exception label or duplicate.");
            var guestDataset = admitted.EnumerateArray().Select(x => new NutsDatasetSelection(x.GetProperty("Id").GetString()!,
                x.GetProperty("Family").GetString()!, x.GetProperty("Validation").GetBoolean())).ToArray();
            var relabelled = guestDataset.Select(x => x with { Validation = !x.Validation }).ToArray();
            Check(!(await Act(new { action = "train", scope = guestScope, recipe, dataset = relabelled })).Succeeded,
                "Training accepted a split that differed from the preregistration.");
            await review.RejectAsync(policies, new { scope = guestScope, recipe, dataset = relabelled }, "preregistered");
            var guestDigest = await review.CheckAsync(policies, guestScope, recipe, guestDataset);
            var guestRevision = Value(await Act(new { action = "train", scope = guestScope, recipe, dataset = guestDataset }))
                .GetProperty("Revision").GetString();
            policies = Open();
            var guestManifest = await Inspect(new { scope = guestScope, policy = guestRevision });
            Check(guestManifest.GetProperty("DatasetSha256").GetString() == guestDigest && guestManifest.GetProperty("ProvenanceCurrent").GetBoolean(),
                "Guest training provenance did not survive reloading.");
            using (var db = factory.CreateDbContext())
            {
                var receipt = db.NutsNeuralRecords.First(x => x.Kind == "guest-training-effect" && x.Payload.Contains("\"Passed\":true"));
                var original = receipt.Payload;
                var changed = System.Text.Json.Nodes.JsonNode.Parse(original)!;
                changed["RuntimeIdentity"]!["LauncherSha256"] = Digest("another launcher");
                receipt.Payload = changed.ToJsonString();
                await db.SaveChangesAsync();
                await review.RejectAsync(policies, new { scope = guestScope, recipe, dataset = guestDataset }, "preregistered");
                Check(!(await Inspect(new { scope = guestScope, policy = guestRevision })).GetProperty("ProvenanceCurrent").GetBoolean() &&
                    !(await Act(new { action = "train", scope = guestScope, recipe, dataset = guestDataset })).Succeeded,
                    "Changed launch evidence was admitted to guest training.");
                receipt.Payload = original;
                await db.SaveChangesAsync();
            }
            var overlap = trial with { Families = families.Select((x, i) => i == 0
                ? x with { Id = guestFamilies[3].Id, PromptSha256 = guestFamilies[3].PromptSha256 } : x with
                { Id = "fresh-" + i, PromptSha256 = Digest("fresh held-out " + i) }).ToArray() };
            Check(!(await Act(new { action = "freeze", scope = guestScope, policy = guestRevision, trial = overlap })).Succeeded,
                "A training family with no usable guest verdict leaked into the holdout.");
            const string terminalMode = "terminal-single-file-v1";
            var seal = typeof(NutsNeuralPolicyService).GetMethod("ObserveTerminalDraftSource", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var assignmentId = typeof(MultiModelCouncilStep).GetProperty("CommittedFileAssignmentId", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var terminalFamilies = Enumerable.Range(0, 3).Select(i => new NutsGuestTrainingFamily("terminal-dev-" + i,
                Digest("Terminal development prompt " + i), i == 2, Digest("Terminal oracle " + i))).ToArray();
            var terminalPlan = trainingPlan with { Families = terminalFamilies, SourceSelection = terminalMode };
            Check(Value(await Act(new { action = "register-guest-training", scope = guestScope, guestTraining = terminalPlan }))
                .GetProperty("GuestTrainingPlanId").GetGuid() != Guid.Empty, "Terminal source training was not registered.");
            for (var index = 0; index < terminalFamilies.Length; index++)
            {
                var family = terminalFamilies[index];
                var run = Guid.NewGuid();
                var route = index % 2;
                var task = "Terminal development prompt " + index;
                Select(run, task, route);
                const string relativePath = "app.py";
                const string terminalBytes = "print('terminal revision')";
                const string previousBytes = "print('superseded revision')";
                var archived = index == 1;
                var previous = new CodeGenerationDraftAssignment
                    { DraftId = run, RelativePath = relativePath, ModelName = routes[route], Attempt = 1, Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(previousBytes))) };
                var terminal = new CodeGenerationDraftAssignment
                    { DraftId = run, RelativePath = relativePath, ModelName = routes[route], Attempt = 2, Sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(terminalBytes))) };
                foreach (var assignment in new[] { previous, terminal })
                {
                    var commit = Source("terminal-commit-" + assignment.Id, run, route, null, task);
                    commit.Evaluator = "council.source.commit";
                    commit.EvidenceKind = "CommittedSource";
                    commit.Round = assignment.Attempt;
                    commit.ExecutionConditionsSha256 = Digest("prepared inputs " + assignment.Attempt);
                    commit.RelatedSourceSha256 = assignment.Sha256;
                    commit.RelatedRouteKey = routes[route];
                    Persist(commit);
                    var step = new MultiModelCouncilStep { Round = assignment.Attempt };
                    assignmentId.SetValue(step, assignment.Id);
                    lastResult.Steps.Add(step);
                }
                lastResult.CoordinatedSourceWork = true;
                var draft = new CreateCodeGenerationReviewRequest
                {
                    DraftManifest = new() { [relativePath] = "one source file" },
                    DraftAssignments = [previous, terminal],
                };
                if (archived)
                {
                    draft.DraftRepairSources[relativePath] = previousBytes;
                    draft.DraftAssignments.Add(new()
                    {
                        DraftId = run, RelativePath = relativePath, ModelName = routes[route], Attempt = 3,
                        Diagnostic = "The repair returned no complete source file.",
                    });
                    draft.DraftAssignments.Add(new()
                        { DraftId = run, RelativePath = relativePath, ModelName = routes[route], Attempt = 4 });
                }
                else draft.Files.Add(new() { RelativePath = relativePath, Content = terminalBytes });
                using (var db = factory.CreateDbContext())
                {
                    db.CodeGenerationChangeReviews.Add(new()
                    {
                        Id = run, CouncilRunId = run, ProjectId = scope.ProjectId, ProjectRevisionId = scope.ProjectRevisionId,
                        PayloadJson = JsonSerializer.Serialize(draft, JsonSerializerOptions.Web),
                    });
                    db.SaveChanges();
                }
                var queued = new SessionSandboxRunSnapshot
                {
                    RunId = Guid.NewGuid(), SessionId = run, ProjectId = scope.ProjectId,
                    ProviderId = terminalPlan.SandboxProviderId, LanguageKey = terminalPlan.LanguageKey, Runtime = terminalPlan.Runtime,
                    StartedUtc = DateTimeOffset.UtcNow, Status = "Queued", OutputEvaluatorRevision = guestScope.EvaluatorRevision,
                    ExpectedOutputSha256 = family.ExpectedOutputSha256, SourceSha256 = terminal.Sha256,
                };
                Issue(queued);
                if (archived)
                {
                    seal.Invoke(policies, [request, lastResult, team.Key]);
                    using var db = factory.CreateDbContext();
                    Check(!db.NutsNeuralRecords.Any(x => x.Key == "terminal-source:" + run),
                        "A superseded source was sealed after an incomplete repair.");
                    draft.DraftRepairSources[relativePath] = terminalBytes;
                    db.CodeGenerationChangeReviews.Single(x => x.Id == run).PayloadJson =
                        JsonSerializer.Serialize(draft, JsonSerializerOptions.Web);
                    db.SaveChanges();
                }
                seal.Invoke(policies, [request, lastResult, team.Key]);
                seal.Invoke(policies, [request, lastResult, team.Key]);
                policies = Open();
                Issue(queued);
                Issue(queued with { StartedUtc = DateTimeOffset.UtcNow, SourceSha256 = previous.Sha256 });
                using (var db = factory.CreateDbContext())
                {
                    var receipt = JsonDocument.Parse(db.NutsNeuralRecords.Single(x => x.Key == "terminal-source:" + run).Payload).RootElement;
                    Check(receipt.GetProperty("AssignmentId").GetGuid() == terminal.Id &&
                        receipt.GetProperty("SourceReceiptId").GetString() == "terminal-commit-" + terminal.Id &&
                        receipt.GetProperty("ArchivedForRepair").GetBoolean() == archived &&
                        !db.NutsNeuralRecords.Any(x => x.Key == "claim:" + run),
                        "The terminal source was not bound to the exact assignment before guest launch.");
                }
                queued = queued with { StartedUtc = DateTimeOffset.UtcNow };
                Issue(queued);
                Issue(queued with
                {
                    CompletedUtc = DateTimeOffset.UtcNow, Status = "Completed", ExitCode = 0,
                    RuntimeIdentity = fixtureRuntime, OutcomeEvaluatorRevision = SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision,
                    Outcome = index == 1 ? SessionSandboxOutcomeKind.OutputMismatch : SessionSandboxOutcomeKind.Verified,
                    ObservedOutputSha256 = index == 1 ? Digest("measured wrong terminal stdout") : family.ExpectedOutputSha256,
                });
            }
            var terminalRows = (await Inspect(new { scope = guestScope })).GetProperty("AdmissionCandidates").EnumerateArray()
                .Where(x => x.GetProperty("Family").GetString()!.StartsWith("terminal-dev-", StringComparison.Ordinal))
                .Select(x => new NutsDatasetSelection(x.GetProperty("Id").GetString()!, x.GetProperty("Family").GetString()!,
                    x.GetProperty("Validation").GetBoolean())).ToArray();
            Check(terminalRows.Length == 3, "The fixture lost a terminal guest verdict.");
            Check(!(await Act(new { action = "train", scope = guestScope, recipe, dataset = terminalRows.Concat(guestDataset) })).Succeeded,
                "Training accepted receipts from different source contracts.");
            await review.RejectAsync(policies, new { scope = guestScope, recipe, dataset = terminalRows.Concat(guestDataset) }, "source selection");
            var terminalDigest = await review.CheckAsync(policies, guestScope, recipe, terminalRows);
            var terminalRevision = Value(await Act(new { action = "train", scope = guestScope, recipe, dataset = terminalRows }))
                .GetProperty("Revision").GetString();
            policies = Open();
            var terminalManifest = await Inspect(new { scope = guestScope, policy = terminalRevision });
            Check(terminalManifest.GetProperty("DatasetSha256").GetString() == terminalDigest && terminalManifest.GetProperty("ProvenanceCurrent").GetBoolean(),
                "Terminal source training provenance did not survive reloading.");
            var terminalHoldout = trial with { Families = overlap.Families.Select((x, i) => x with
                { Id = "terminal-holdout-" + i, PromptSha256 = Digest("terminal holdout " + i) }).ToArray() };
            Check(!(await Act(new { action = "freeze", scope = guestScope, policy = terminalRevision, trial = terminalHoldout })).Succeeded,
                "A model trained with a terminal source contract was frozen under a different contract.");
            terminalHoldout = terminalHoldout with { SourceSelection = terminalMode };
            Check(Value(await Act(new { action = "freeze", scope = guestScope, policy = terminalRevision, trial = terminalHoldout }))
                .GetProperty("PlannedRuns").GetInt32() == 306, "The matching terminal source holdout did not freeze.");
            var comparison = plannerComparison ? "planner input" : "legacy author input";
            Console.WriteLine($"PASS Codex testing ({comparison}): SQLite trained weights, guest verdict training, exact admission, held-out leakage, idempotency, opt-out, frozen trial, profile-bound guest receipts, replay, activation, key loss, invalidation and rollback. Fixture events only.");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(path);
            keyDirectory.Delete(recursive: true);
        }
    }
}

public class TestRuntime : DispatchProxy
{
    internal bool LearningEnabled { get; set; } = true;
    protected override object Invoke(MethodInfo? method, object?[]? args) => method?.Name switch
    {
        "GetInt" when (string?)args![0] == "CouncilLearningEnabled" => LearningEnabled ? 1 : 0,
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
