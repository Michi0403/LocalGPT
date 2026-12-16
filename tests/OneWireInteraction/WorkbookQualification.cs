using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Controller;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed partial class WorkbookGoalRecovery
{
    private sealed class WorkbookRequestBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }

    private async Task<NutsWorkbookPlan?> CheckMvcResponseAsync(IServiceProvider services, NutsWorkbookCheck request,
        NutsWorkbookReport expected, CancellationToken token)
    {
        const string route = "api/goals/workbook-qualification";
        var action = services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>().Single(x => x.AttributeRouteInfo?.Template == route &&
                x.ControllerTypeInfo.AsType() == typeof(GoalExecutionController));
        Require(action.MethodInfo.GetCustomAttribute<HttpPostAttribute>()?.Template == "workbook-qualification",
            "expected the registered POST endpoint");
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        NutsWorkbookPlan? proposal = null;
        foreach (var forged in new[] { false, true })
        {
            await using var lifetime = services.CreateAsyncScope();
            var http = new DefaultHttpContext { RequestServices = lifetime.ServiceProvider, RequestAborted = token };
            http.Features.Set<IHttpRequestBodyDetectionFeature>(new WorkbookRequestBody());
            var body = JsonSerializer.SerializeToNode(request, options)!;
            if (forged)
            {
                if (request.Comparison is null) body["userConfirmed"] = true;
                else body["comparison"]!["frozenAtUtc"] = DateTimeOffset.UnixEpoch;
            }
            var bytes = JsonSerializer.SerializeToUtf8Bytes(body);
            http.Request.Method = HttpMethods.Post;
            http.Request.Path = "/" + route;
            http.Request.ContentType = "application/json";
            http.Request.ContentLength = bytes.Length;
            using var input = new MemoryStream(bytes);
            using var output = new MemoryStream();
            http.Request.Body = input;
            http.Response.Body = output;
            var context = new ActionContext(http, new RouteData(), action);
            var invoker = http.RequestServices.GetRequiredService<IActionInvokerFactory>().CreateInvoker(context)!;
            await invoker.InvokeAsync();
            if (forged)
            {
                Require(http.Response.StatusCode == 400, "accepted a caller-supplied confirmation or freeze time");
                continue;
            }
            Require(http.Response.StatusCode == 200 &&
                http.Response.Headers.CacheControl.ToString().Contains("no-store", StringComparison.OrdinalIgnoreCase),
                "MVC response missing or cacheable");
            var actual = JsonSerializer.Deserialize<JsonElement>(output.ToArray(), options);
            if (request.Comparison is not null)
            {
                proposal = actual.GetProperty("comparisonPlan").Deserialize<NutsWorkbookPlan>(options);
                expected = expected with { ComparisonPlan = proposal };
            }
            Require(JsonElement.DeepEquals(actual, JsonSerializer.SerializeToElement(expected, options)),
                "unexpected workbook response fields or values");
        }
        return proposal;
    }

    // Only --paired-workbook-audit uses a second disposable profile with synthetic training examples.
    private async Task CheckQualificationAsync(IServiceProvider services, LocalGptMemoryDbContext db, string profile,
        GoalExecutionCheckpoint checkpoint, bool saved, ReceiverFixture paired, CancellationToken token)
    {
        var revised = paired.Revised;
        var file = Path.Combine(profile, "qa.db");
        Require(Path.GetFullPath(db.Database.GetDbConnection().DataSource) == file &&
            Path.GetFileName(profile).StartsWith("workbook-audit-", StringComparison.Ordinal) &&
            new DirectoryInfo(profile).LinkTarget is null && new FileInfo(file).LinkTarget is null, "isolated workbook audit profile required");
        var learning = services.GetRequiredService<CouncilLearningCandidateService>();
        var goals = services.GetRequiredService<IGoalExecutionService>();
        var controller = new GoalExecutionController(goals, NullLogger<GoalExecutionController>.Instance);
        var trainer = ActivatorUtilities.CreateInstance<NutsNeuralPolicyFunction>(services);
        var scope = new NutsPolicyScope("spreadsheet-team", "Author", null, null, "acorn.workbook.balance-v1", "1");
        string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        async Task<string> Train(string revision, List<NutsDatasetSelection> dataset)
        {
            for (var i = 0; i < 3; i++)
            {
                var model = i == 1 ? "other" : "paired";
                var route = new ProviderModelReference { ModelName = model, ProviderName = "Fixture", Endpoint = "http://localhost:3001",
                    IsReachable = true, RevisionDigest = i == 1 ? "other-v1" : revision };
                var step = new MultiModelCouncilStep { Role = scope.Role, Phase = "Consensus", ModelName = route.SelectionKey,
                    ProviderName = route.ProviderName, ProviderEndpoint = route.Endpoint, ProviderModelName = model,
                    VisibleContent = JsonSerializer.Serialize(new { sheetName = "Test", rows = new[] { new[] { i } } }),
                    CompletedAtUtc = DateTime.UtcNow };
                var result = new MultiModelCouncilResult { RunId = Guid.NewGuid(), CouncilTeamKey = scope.TeamKey,
                    ModelSelections = [route], Steps = [step], FinalAnswer = step.VisibleContent };
                var label = revision + " training " + i;
                var input = new MultiModelCouncilRequest { Prompt = label, SaveToMemory = true };
                typeof(MultiModelCouncilRequest).GetProperty("PrepareVerifiedWorkbook", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(input, true);
                await (Task)Call(learning, "ObserveWorkbookBalanceAsync", input, result, Digest("facts " + i), i != 1, token)!;
                var row = await db.CouncilLearningEvidence.AsNoTracking().SingleAsync(x => x.RunId == result.RunId, token);
                dataset.Add(new(row.Id, "training " + i, i == 2));
            }
            var training = new DxAiFunctionInvocationRequest { RequestedBy = "Workbook QA", OperationId = Guid.NewGuid(),
                Parameters = JsonSerializer.SerializeToElement(new { action = "train", scope, dataset,
                    recipe = new NutsTrainingRecipe(3, 5, .1, 25) }, new JsonSerializerOptions(JsonSerializerDefaults.Web)) };
            Require(!(await trainer.InvokeAsync(training, token)).Succeeded, "unconfirmed training succeeded");
            training.UserConfirmed = true;
            var trained = await trainer.InvokeAsync(training, token);
            Require(trained.Succeeded, "synthetic balance training failed");
            return ((JsonElement)trained.Value!).GetProperty("Revision").GetString()!;
        }
        var dataset = new List<NutsDatasetSelection>();
        var policy = await Train("fixture-inventory-v1", dataset);
        var otherRevision = await Train("changed-inventory-v2", []);
        async Task<string> Snapshot() => Digest(JsonSerializer.Serialize(new
        {
            Journal = await db.NutsNeuralRecords.AsNoTracking().OrderBy(x => x.Sequence).ToArrayAsync(token),
            Labels = await db.CouncilLearningEvidence.AsNoTracking().OrderBy(x => x.Id).ToArrayAsync(token),
            Checkpoint = await services.GetRequiredService<IGoalExecutionLedgerService>().LoadAsync(checkpoint.GoalId, token)
        }));
        var before = await Snapshot();
        var families = Enumerable.Range(0, 51).Select(i => new NutsWorkbookFamily("assessment " + i, Digest("input " + i),
            i == 50, i == 50 ? null : Digest("worksheet " + i), Digest("stock " + i))).ToArray();
        var plan = new NutsWorkbookCheck(scope, policy, families);
        async Task<NutsWorkbookReport> Check(NutsWorkbookCheck input, string expected, GoalExecutionController? alternate = null)
        {
            var response = await (alternate ?? controller).CheckWorkbookAsync(input, token);
            var report = (response as IValueHttpResult)?.Value as NutsWorkbookReport;
            Require(response is IStatusCodeHttpResult { StatusCode: 200 } && report?.Finding == expected &&
                !report.CanDispatch && !report.CanActivate &&
                (report.ComparisonPlan is not null) == (expected == "ReadyForReview" && input.Comparison is not null),
                $"expected {expected}, got {report?.Finding ?? "no report"}");
            return report!;
        }
        async Task Invalid(NutsWorkbookCheck input) =>
            Require(await controller.CheckWorkbookAsync(input, token) is IStatusCodeHttpResult { StatusCode: 400 },
                "invalid workbook assessment was admitted");
        Func<Task>? checkReservation = null;
        var references = Path.Combine(profile, "review-families.json");
        if (File.Exists(references))
        {
            var prepared = JsonSerializer.Deserialize<NutsWorkbookFamily[]>(await File.ReadAllBytesAsync(references, token),
                JsonSerializerOptions.Web)!;
            var review = plan with { Families = prepared };
            var report = await Check(review, "ReadyForReview");
            Require(report is { AssessmentFamilies: 50, RefusalControls: 1, CanDispatch: false, CanActivate: false },
                "unexpected independent worksheet reference screening");
            await CheckMvcResponseAsync(services, review, report, token);
            var settings = new NutsWorkbookComparison(Digest("private file"),
                "45383CA2DC7D05B62A9238F922AA000F17973840B25821AD6B7FA6E8952DDCAB",
                Digest("matched author roles and budgets"), Digest("ordinary"), Digest("fixed"), 4, 60000, 3, 0.1);
            var prospective = review with { Comparison = settings };
            var start = DateTimeOffset.UtcNow;
            var preview = await CheckMvcResponseAsync(services, prospective, report, token);
            var firstPlan = CheckStockComparison(preview!, prospective, start);
            var repeat = await Check(prospective, "ReadyForReview");
            var secondPlan = CheckStockComparison(repeat.ComparisonPlan!, prospective, start);
            Require(firstPlan.GetProperty("TrialId").GetGuid() != secondPlan.GetProperty("TrialId").GetGuid() &&
                firstPlan.GetProperty("ConditionsSha256").GetString() == secondPlan.GetProperty("ConditionsSha256").GetString(),
                "repeated comparison lost its conditions or reused an identifier");
            var otherSource = await Check(prospective with { Comparison = settings with { ReferenceSourceSha256 = Digest("other") } },
                "ReadyForReview");
            Require(JsonSerializer.Deserialize<JsonElement>(otherSource.ComparisonPlan!.PlanBytes).GetProperty("ConditionsSha256").GetString()
                != firstPlan.GetProperty("ConditionsSha256").GetString(), "changed reference source reused the same conditions");
            await Check(prospective with { Families = prepared.Reverse().ToArray() }, "ReferenceMismatch");
            await Check(prospective with { Families = [prepared[0] with { ExpectedWorksheetSha256 = Digest("altered") }, .. prepared[1..]] },
                "ReferenceMismatch");
            NutsWorkbookCheck Repin(NutsWorkbookFamily replacement)
            {
                NutsWorkbookFamily[] edited = [replacement, .. prepared[1..]];
                var pin = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(edited, JsonSerializerOptions.Web)));
                return prospective with { Families = edited, Comparison = settings with { FamiliesSha256 = pin } };
            }
            await Check(Repin(prepared[0] with { Id = "Training 0" }), "TrainingOverlap");
            await Check(Repin(prepared[0] with { MovementsSha256 = Digest("facts 0") }), "MovementOverlap");
            await Invalid(Repin(prepared[0] with { ExpectedWorksheetSha256 = prepared[1].ExpectedWorksheetSha256 }));
            await Check(prospective with { Policy = Digest("missing") }, "CandidateUnavailable");
            await Invalid(prospective with { GoalId = checkpoint.GoalId, Families = [prepared[0]] });
            await Invalid(prospective with { Comparison = settings with { FixedSha256 = policy.ToUpperInvariant() } });
            await Invalid(prospective with { Comparison = settings with { OrdinarySha256 = settings.FixedSha256 } });
            await Invalid(prospective with { Comparison = settings with { ConditionsSha256 = "absent" } });
            await Invalid(prospective with { Comparison = settings with { MaxMilliseconds = 0 } });
            await Invalid(prospective with { Comparison = settings with { MaxActions = 0 } });
            await Invalid(prospective with { Comparison = settings with { Repetitions = 2 } });
            await Invalid(prospective with { Comparison = settings with { MinimumGain = 0.09 } });
            Require(before == await Snapshot(), "preparing comparison plans changed the checkpoint or learning journal");
            await using (var output = new FileStream(Path.Combine(profile, "comparison.json"), FileMode.CreateNew, FileAccess.Write))
                await output.WriteAsync(preview!.PlanBytes, token);
            Console.WriteLine($"Passed stock comparison plan for {preview!.PlannedRuns} prospective runs. SHA-256 {preview.Sha256}.");
            checkReservation = () => CheckWorkbookReservationAsync(services, db, prospective, preview, dataset, token);
            var conflict = await ExerciseOrderConflictAsync(services, paired, saved, token);
            var unverified = await Check(plan with { GoalId = conflict.Goal, Families = [conflict.Control] }, "Unverified");
            Require(unverified.MatchesExpectedWorksheet is null && !unverified.CanDispatch && !unverified.CanActivate,
                "a held workbook was graded as a successful refusal");
            Console.WriteLine("Passed independent worksheet references through EF and MVC without dispatch.");
            Console.WriteLine("Passed conflicting row order, cold hold, no retry and no terminal credit.");
        }
        var first = families[0];
        Require(await Check(plan, "ReadyForReview") is { AssessmentFamilies: 50, RefusalControls: 1 }, "incorrect counts");
        await Check(plan with { Families = families[..50] }, "InsufficientFamilies");
        await Check(plan with { Families = families[1..] }, "InsufficientFamilies");
        await Check(plan with { Policy = Digest("unknown") }, "CandidateUnavailable");
        await Check(plan with { Scope = scope with { Evaluator = "acorn.workbook.typed-cells" } }, "ScopeMismatch");
        await Check(plan with { Families = [first with { Id = "Ｔraining  2" }] }, "TrainingOverlap");
        var source = await db.CouncilLearningEvidence.SingleAsync(x => x.Id == dataset[0].EvidenceId, token);
        await Check(plan with { Families = [first with { PromptSha256 = source.PromptSha256.ToLowerInvariant() }] }, "TrainingOverlap");
        await Check(plan with { Families = [first with { MovementsSha256 = Digest("facts 2").ToLowerInvariant() }] }, "MovementOverlap");
        await Invalid(plan with { GoalId = checkpoint.GoalId });
        await Invalid(plan with { Families = [first, families[1] with { Id = "Ａssessment   0" }] });
        await Invalid(plan with { Families = [first, families[1] with { PromptSha256 = first.PromptSha256.ToLowerInvariant() }] });
        await Invalid(plan with { Families = [first, families[1] with { MovementsSha256 = first.MovementsSha256!.ToLowerInvariant() }] });
        await Invalid(plan with { Families = [first with { MovementsSha256 = null }] });
        await Invalid(plan with { Families = [first with { ExpectedWorksheetSha256 = null }] });
        await Invalid(plan with { Families = [first with { NegativeControl = true }] });
        var test = plan with { GoalId = checkpoint.GoalId, Families = [first] };
        await Check(test with { GoalId = Guid.NewGuid(), Families = [families[^1]] }, "Unverified");
        if (!saved) await CheckMvcResponseAsync(services, test, await Check(test, "Unverified"), token);
        else
        {
            var run = checkpoint.Receipts.Single().CouncilRunId;
            var balance = await db.CouncilLearningEvidence.AsNoTracking().SingleAsync(x => x.RunId == run && x.Evaluator == scope.Evaluator, token);
            // Independently computed from the fixture's typed XML cells, never from the sender evidence.
            const string worksheet = "EDEEF1838AC9C0E22C5E0BE6D4731AAFBF15627C27EF23F7E9F3CC4A431BDDDA";
            var target = first with { PromptSha256 = balance.PromptSha256, MovementsSha256 = balance.RelatedSourceSha256,
                ExpectedWorksheetSha256 = worksheet };
            test = test with { Families = [target] };
            await Check(test with { Policy = otherRevision }, "AuthorMismatch");
            await Check(test with { GoalId = null }, "PreviousObservation");
            await Check(test with { Families = [target with { PromptSha256 = Digest("wrong") }] }, "InputMismatch");
            await Check(test with { Families = [target with { MovementsSha256 = Digest("wrong") }] }, "InputMismatch");
            var match = await Check(test, "WorksheetMatch");
            await Check(test with { Families = [target with { Id = "Training 0" }] }, "TrainingOverlap");
            await CheckMvcResponseAsync(services, test, match, token);
            Require(match.MatchesExpectedWorksheet == true && match.OriginalBalancesMatched == !revised &&
                match.CorrectedCellCount == (revised ? 3 : 0), "the team result replaced the original arithmetic grade");
            if (revised)
            {
                var policies = services.GetRequiredService<NutsNeuralPolicyService>();
                var authorScope = (string)Call(policies, "ScopeKey", scope.TeamKey, scope.Role, scope.ProjectId, scope.ProjectRevisionId)!;
                var selection = await db.NutsNeuralRecords.SingleAsync(x => x.Key == $"selection:{run}:{authorScope}", token);
                var original = selection.Payload;
                async Task ChangedChoice(Action<JsonNode> edit, string expected)
                {
                    var payload = JsonNode.Parse(original)!;
                    edit(payload);
                    selection.Payload = payload.ToJsonString();
                    await db.SaveChangesAsync(token);
                    await Check(test, expected);
                }
                await ChangedChoice(x => x["Selected"]![0]!["ModelRevision"] = "changed", "AuthorMismatch");
                await ChangedChoice(x => x["Eligible"]![0]!["RouteKey"] = "elsewhere", "AuthorMismatch");
                await ChangedChoice(x =>
                {
                    var eligible = x["Eligible"]!.AsArray();
                    var conflicting = eligible[0]!.DeepClone();
                    conflicting["ModelRevision"] = "another revision";
                    eligible.Add(conflicting);
                }, "AuthorMismatch");
                await ChangedChoice(x => x["Baseline"] = null, "AuthorMismatch");
                await ChangedChoice(x => x["Baseline"]![0] = "different author", "AuthorMismatch");
                await ChangedChoice(x => x["PromptSha256"] = Digest("changed"), "InputMismatch");
                await ChangedChoice(x => x["RunId"] = Guid.NewGuid(), "HistoryUnavailable");
                await ChangedChoice(x => x["TrainingPlanId"] = Guid.NewGuid(), "ReservedFamily");
                selection.Payload = original;
                await db.SaveChangesAsync(token);

                var otherRun = Guid.NewGuid();
                var prior = JsonNode.Parse(original)!;
                prior["RunId"] = otherRun;
                prior["PromptSha256"] = target.PromptSha256.ToLowerInvariant();
                var other = new NutsNeuralRecord { Key = $"selection:{otherRun}:{authorScope}", Scope = authorScope,
                    Kind = "selection", Payload = prior.ToJsonString() };
                db.NutsNeuralRecords.Add(other);
                await db.SaveChangesAsync(token);
                await Check(test, "PreviousObservation");
                db.NutsNeuralRecords.Remove(other);
                await db.SaveChangesAsync(token);
                await Check(test, "WorksheetMatch");
                Require(before == await Snapshot(), "role selection checks changed the original evidence");
                Console.WriteLine("Passed workbook role selection, author and prompt mismatches, other runs and reservations.");
            }
            Require((await Check(test with { Families = [target with { ExpectedWorksheetSha256 = Digest("wrong") }] },
                "WorksheetMismatch")).MatchesExpectedWorksheet == false, "incorrect reference passed");
            var negative = test with { Families = [target with { ExpectedWorksheetSha256 = null, NegativeControl = true }] };
            Require((await Check(negative, "DeliveredDespiteRefusal")).MatchesExpectedWorksheet is null, "refusal counted as match");
            var copy = JsonSerializer.Deserialize<GoalExecutionCheckpoint>(JsonSerializer.Serialize(checkpoint))!;
            var reader = ActivatorUtilities.CreateInstance<GoalExecutionService>(services, new InspectionLedger(copy));
            var alternate = new GoalExecutionController(reader, NullLogger<GoalExecutionController>.Instance);
            copy.State = GoalExecutionState.Failed;
            await Check(negative, "GoalFailed", alternate);
            foreach (var state in new[] { GoalExecutionState.Interrupted, GoalExecutionState.NeedsApproval,
                         GoalExecutionState.NeedsVerification, GoalExecutionState.Running, GoalExecutionState.Blocked })
            {
                copy.State = state;
                await Check(negative, "Unverified", alternate);
            }
        }
        try
        {
            await controller.CheckWorkbookAsync(plan, new CancellationToken(true));
            throw new InvalidOperationException("Cancelled workbook check returned.");
        }
        catch (OperationCanceledException) { }
        Require(before == await Snapshot(), "read-only check changed the goal, journal or grades");
        source.RelatedSourceSha256 = Digest("changed");
        await db.SaveChangesAsync(token);
        await Check(plan, "StaleProvenance");
        source.RelatedSourceSha256 = Digest("facts 0");
        await db.SaveChangesAsync(token);
        var candidate = await db.NutsNeuralRecords.SingleAsync(x => x.Key == "policy:" + policy, token);
        var intact = candidate.Payload;
        candidate.Payload = intact.Replace("training 2", "changed family", StringComparison.Ordinal);
        await db.SaveChangesAsync(token);
        await Check(plan, "StaleProvenance");
        await Check(plan with { Policy = otherRevision }, "HistoryUnavailable");
        candidate.Payload = intact;
        await db.SaveChangesAsync(token);
        Require(before == await Snapshot(), "fixture did not restore its original evidence");
        Console.WriteLine("Passed workbook qualification, provenance, family isolation, consent and unchanged journal.");
        if (checkReservation is not null) await checkReservation();
    }
}
