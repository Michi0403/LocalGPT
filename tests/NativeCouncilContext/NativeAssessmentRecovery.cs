using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal static class NativeAssessmentRecovery
{
    private const int InterruptedAfterDelivery = 73;

    internal static async Task RunChildAsync(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false };
        start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Cannot reopen Council fixture.");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await child.WaitForExitAsync(deadline.Token); }
        finally { if (!child.HasExited) child.Kill(entireProcessTree: true); }
        var expected = arguments is ["--reopen-learnbase-fixture", _, _, "interrupt"] ? InterruptedAfterDelivery : 0;
        Check(child.ExitCode == expected, $"Unexpected Council fixture exit ({arguments[0]}, {child.ExitCode}).");
    }

    private static ICouncilTeamConfigurationService Teams(OrganicCouncilTeamDefinition team) =>
        FixtureProxy.Create<ICouncilTeamConfigurationService>((name, _) => name switch
        {
            "GetTeamsAsync" => Task.FromResult<IReadOnlyList<OrganicCouncilTeamDefinition>>([team]),
            "FindTeamAsync" => Task.FromResult(team),
            _ => throw new UnexpectedMethodException(name)
        });

    private static Delegate StartCallback()
    {
        var callbackType = Method("RunAsync").GetParameters()[10].ParameterType;
        return Expression.Lambda(callbackType, Expression.Constant(Task.CompletedTask, typeof(Task)),
            Expression.Parameter(callbackType.GenericTypeArguments[0])).Compile();
    }

    internal enum Control { Interrupted, Baseline, Assisted }

    private static void RecordTurn(MultiModelCouncilStep step, NutsRouteRevision route, int attempts)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(MultiModelCouncilStep).GetProperty("ExecutionRoute", fields)!.SetValue(step, route);
        typeof(MultiModelCouncilStep).GetProperty("ProviderAttempts", fields)!.SetValue(step, attempts);
    }

    internal static async Task VerifyReviewedCaseAsync(Guid id, string root, NutsScenarioAttachment? initial, Control control, bool create)
    {
        var stock = NativeDatabaseContext.Stock;
        Check((initial != null) == (create && control != Control.Baseline), "unexpected stock attachment");
        var sends = 0;
        var team = new OrganicCouncilTeamDefinition { Key = "stock-review", Roles = [new() { Role = stock.Role }] };
        var teams = Teams(team);
        var route = new MultiModelCouncilModelCandidate(stock.Route.RouteKey, "Ollama", "http://127.0.0.1:31001", true, true, true, null)
            { RevisionDigest = stock.Route.ModelRevision };
        var providers = FixtureProxy.Create<IProviderModelRuntimeService>((name, _) => name == "GetCandidatesAsync"
            ? Task.FromResult<IReadOnlyList<MultiModelCouncilModelCandidate>>([route]) : throw new UnexpectedMethodException(name));
        var spooler = FixtureProxy.Create<ICouncilSpoolerService>((name, _) => name == "GetSnapshot" ? null : throw new UnexpectedMethodException(name));
        var folder = Path.Combine(root, id.ToString("N"));
        var councils = FixtureProxy.Create<IMultiModelCouncilService>((name, args) =>
        {
            if (name != "RunAsync" || !create || ++sends != 1) throw new InvalidOperationException("Unexpected repeat Council delivery.");
            var request = (MultiModelCouncilRequest)args![0]!;
            Check(request.ChatRunId == request.RunId && request.CouncilTeamKey == team.Key &&
                request.ModelSelections is [var subject] && subject.SelectionKey == route.SelectionKey &&
                subject.RevisionDigest == route.RevisionDigest && request.MaxContextTokens == stock.ContextTokens &&
                !request.IncludeMemory && !request.SaveToMemory && request.Prompt.StartsWith(NativeDatabaseContext.StockQuestion, StringComparison.Ordinal) &&
                !request.Prompt.Contains("15") && File.Exists(Path.Combine(folder, $"{request.RunId:N}-dispatch.json")),
                "reviewed native request must have a durable dispatch, frozen route and withheld key");
            int? sum = null;
            if (initial == null)
            {
                Check(request.Prompt.Trim() == NativeDatabaseContext.StockQuestion +
                    $"\n\nThe {stock.Role} role must return a single JSON object for this exercise.", "baseline has no passage");
            }
            else
            {
                var start = request.Prompt.IndexOf("\n[", StringComparison.Ordinal) + 1;
                var end = request.Prompt.IndexOf("\n\nThe " + stock.Role, start, StringComparison.Ordinal);
                using var references = JsonDocument.Parse(request.Prompt[start..end]);
                var delivered = references.RootElement[0].GetProperty("text").GetString();
                Check(references.RootElement.GetArrayLength() == 1 && references.RootElement[0].GetProperty("path").GetString() == initial.Path &&
                    delivered == initial.Text, "exact reviewed SQLite passage reached the simulated Council");
                if (control == Control.Interrupted)
                {
                    // Exit this disposable child before the service's finally block can persist an evaluation.
                    Environment.Exit(InterruptedAfterDelivery);
                    throw new InvalidOperationException();
                }
                sum = delivered!.Split(' ').Sum(int.Parse);
            }
            // Derive the reply from delivered input only. The client owns the withheld scoring key.
            var step = new MultiModelCouncilStep
            {
                Role = stock.Role, ModelName = route.SelectionKey, ProviderName = "Ollama", ProviderModelName = route.ModelName,
                VisibleContent = JsonSerializer.Serialize(new { sum }), EffectiveMaxContextTokens = stock.ContextTokens,
                EffectiveMaxOutputTokens = 512
            };
            RecordTurn(step, new(route.SelectionKey, route.RevisionDigest), stock.Attempts);
            return Task.FromResult(new MultiModelCouncilResult
            {
                RunId = request.RunId, CouncilTeamKey = team.Key, ModelSelections = request.ModelSelections, Steps = [step]
            });
        });
        var service = new NativeNutsAssessmentService(councils, teams,
            new NutsBenchmarkAssessment(teams, providers, NullLogger<NutsBenchmarkAssessment>.Instance), null!, providers, spooler, root);
        var callback = StartCallback();
        if (create)
        {
            var scenario = new NutsBenchmarkScenario
            {
                Name = "Codex testing stock review", ScenarioId = id, Revision = 1, HeldOut = true,
                Attachments = initial == null ? [] : [initial],
                Cases = [new() { Name = "stock", TeamKey = team.Key, Role = stock.Role, Prompt = NativeDatabaseContext.StockQuestion,
                    Expected = new(NativeDatabaseContext.StockKey) }]
            };
            await Invoke(Method("RunAsync"), service, id, scenario, new[] { route.ToReference() }, Array.Empty<ProviderModelReference>(),
                null, 0, 1, stock.ContextTokens, 512, 30, callback, CancellationToken.None);
            Check(control != Control.Interrupted && sends == 1, "one simulated dispatch per completed arm");
        }

        if (control != Control.Interrupted)
        {
            // On reopening after revocation, read saved results only. Never invoke ResumeAsync for a completed arm.
            using var stream = (Stream)(await Invoke(Method("OpenSummaryExportAsync"), service, id, CancellationToken.None))!;
            using var document = await JsonDocument.ParseAsync(stream);
            var report = document.RootElement;
            var outcome = report.GetProperty("Cases")[0].GetProperty("Outcomes")[0];
            var expected = control == Control.Baseline ? "Incorrect" : "Correct";
            var answer = control == Control.Baseline ? """{"sum":null}""" : """{"sum":15}""";
            var expectedHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(answer)));
            Check(report.GetProperty("MeasuredSubjectCases").GetInt64() == 1 && outcome.GetProperty("Status").GetString() == expected &&
                outcome.GetProperty("AnswerSha256").GetString() == expectedHash && outcome.GetProperty("FirstAttempt").GetBoolean() &&
                outcome.GetProperty("Subject").GetString() == route.SelectionKey &&
                outcome.GetProperty("MeasuredRevision").GetString() == stock.Route.ModelRevision &&
                outcome.GetProperty("ProviderAttempts").GetInt32() == stock.Attempts &&
                !outcome.GetProperty("PlanningRetried").GetBoolean() && !report.GetRawText().Contains("7 8") &&
                !report.GetRawText().Contains(NativeDatabaseContext.StockQuestion), "frozen native stock evidence after independent grading");
            return;
        }

        var marker = Directory.GetFiles(folder, "*-dispatch.json").Single();
        var original = File.ReadAllBytes(marker);
        await Invoke(Method("ResumeAsync"), service, id, callback, CancellationToken.None);
        using var export = (Stream)(await Invoke(Method("OpenSummaryExportAsync"), service, id, CancellationToken.None))!;
        using var summary = await JsonDocument.ParseAsync(export);
        var saved = summary.RootElement;
        Check(saved.GetProperty("Cases")[0].GetProperty("Status").GetString() == "Dispatch recorded; evaluation pending" &&
            saved.GetProperty("RouteRevisions").GetProperty(route.SelectionKey).GetString() == route.RevisionDigest &&
            saved.GetProperty("MeasuredSubjectCases").GetInt64() == 0 && saved.GetProperty("UnmeasuredSubjectCases").GetInt64() == 1 &&
            original.SequenceEqual(File.ReadAllBytes(marker)) && !Directory.EnumerateFiles(folder, "*-evaluation.json").Any(),
            "an interrupted delivery must stay ungraded and unrepeated regardless of current consent");
    }

    internal static async Task RunAsync()
    {
        await FamilyAdmissionControls.RunAsync();
        await ExchangePreparationControls.RunAsync();
        await VerifyLargeSelectionAsync();
        var workbookTeam = new OrganicCouncilBlueprintSeedDataService(NullLogger<OrganicCouncilBlueprintSeedDataService>.Instance)
            .CreateDefaultTeams().Single(team => team.Key == "spreadsheet-team");
        var workbookRoles = workbookTeam.Roles.Select(role => role.Role).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Check(workbookTeam.WorkflowSteps.Where(step => step.IsEnabled).Select(step => step.Role).ToHashSet().SetEquals(workbookRoles) &&
            workbookTeam.WorkflowSteps.Single(step => step.Role == "Formula and data specialist").ExecutionMode == "AllMembersSequentialOnEachAIHostParallel" &&
            workbookTeam.WorkflowSteps.Count(step => step.ProducesFinalAnswer) == 1, "the native spreadsheet assessment has real specialist turns and one final handoff");
        await VerifyRecoveryAsync(Guid.NewGuid());
    }

    internal static async Task VerifyRecoveryAsync(Guid assessmentId, string? expectedPlan = null)
    {
        var temp = Path.GetFullPath(Path.GetTempPath());
        var root = Path.Combine(temp, $"native-council-{assessmentId:N}");
        var folder = Path.Combine(root, assessmentId.ToString("N"));
        var received = new List<Guid>();
        var archive = new Dictionary<Guid, CouncilSpoolerSnapshot>();
        var team = new OrganicCouncilTeamDefinition { Key = "fixture", Roles = [new() { Role = "author" }] };
        var teams = Teams(team);
        var routes = new[] { "http://127.0.0.1:31001", "http://127.0.0.1:31002" }
            .Select(endpoint => new MultiModelCouncilModelCandidate("fixture", "Ollama", endpoint, true, true, true, null)
                { RevisionDigest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(endpoint))) }).ToList();
        var providers = FixtureProxy.Create<IProviderModelRuntimeService>((name, _) => name == "GetCandidatesAsync"
            ? Task.FromResult<IReadOnlyList<MultiModelCouncilModelCandidate>>(routes) : throw new UnexpectedMethodException(name));
        var emptySpooler = FixtureProxy.Create<ICouncilSpoolerService>((name, _) => name == "GetSnapshot" ? null : throw new UnexpectedMethodException(name));
        var spooler = FixtureProxy.Create<ICouncilSpoolerService>((name, args) => name == "GetSnapshot"
            ? archive.GetValueOrDefault((Guid)args![0]!) : throw new UnexpectedMethodException(name));
        using var cancel = new CancellationTokenSource();
        var subjects = routes.Select(candidate => candidate.ToReference()).ToList();
        var specialist = new ProviderModelReference { ModelName = "embedding-fixture", ProviderName = "Ollama",
            Endpoint = routes[0].Endpoint, Capabilities = ["embedding"] };
        const string order = """{"order":"F00","units":12}""";
        var councils = FixtureProxy.Create<IMultiModelCouncilService>((name, args) =>
        {
            if (name != "RunAsync") throw new UnexpectedMethodException(name);
            var request = (MultiModelCouncilRequest)args![0]!;
            Check(request.ChatRunId == request.RunId && request.CouncilTeamKey == team.Key && request.UseOrganicCouncilWorkflow == true
                && request.PreserveSelectedTeam == true && request.ModelSelections.Select(route => route.SelectionKey).SequenceEqual(subjects.Select(route => route.SelectionKey))
                && request.MaxContextTokens == 4096 && request.MaxOutputTokens == 512 && !request.Prompt.Contains("secret answer"),
                "native request preserves routes, budgets, team, rejoin identity and withheld key");
            var start = request.Prompt.IndexOf("\n[", StringComparison.Ordinal) + 1;
            var end = request.Prompt.IndexOf("\n\nThe author", start, StringComparison.Ordinal);
            Check(start > 0 && end > start, "verified reference data reached the native subject");
            using var references = JsonDocument.Parse(request.Prompt[start..end]);
            Check(references.RootElement[0].GetProperty("path").GetString() == "order.json" &&
                references.RootElement[0].GetProperty("text").GetString() == order, "native subject received exact UTF-8 order text");
            using var purchase = JsonDocument.Parse(references.RootElement[0].GetProperty("text").GetString()!);
            var answer = JsonSerializer.Serialize(new { expected = "secret answer", units = purchase.RootElement.GetProperty("units").GetInt32() });
            received.Add(request.RunId);
            archive.Add(request.RunId, new() { RunId = request.RunId, Status = "Completed", ChatRunId = request.RunId });
            var first = received.Count == 1;
            var step = new MultiModelCouncilStep
            {
                Role = "author", ModelName = subjects[0].SelectionKey, ProviderName = "Ollama",
                ProviderModelName = "fixture", VisibleContent = first ? answer : "I cannot answer.",
                EffectiveMaxContextTokens = 4096, EffectiveMaxOutputTokens = 512
            };
            RecordTurn(step, new(subjects[0].SelectionKey, subjects[0].RevisionDigest), first ? 1 : 2);
            var result = new MultiModelCouncilResult
            {
                RunId = request.RunId, CouncilTeamKey = team.Key, ModelSelections = request.ModelSelections, Steps = [step]
            };
            if (first) cancel.Cancel();
            else
            {
                var swapped = new MultiModelCouncilStep
                {
                    SortOrder = 2, Role = "author", ModelName = subjects[1].SelectionKey,
                    ProviderName = "Ollama", ProviderModelName = "fixture", VisibleContent = answer
                };
                RecordTurn(swapped, new(subjects[1].SelectionKey, subjects[0].RevisionDigest), 1);
                result.Steps.Add(swapped);
            }
            return Task.FromResult(result);
        });
        NativeNutsAssessmentService Service(ICouncilSpoolerService live) => new(councils, teams,
            new NutsBenchmarkAssessment(teams, providers, NullLogger<NutsBenchmarkAssessment>.Instance), null!, providers, live, root);
        var omitted = new List<ProviderModelReference>();
        var scenario = new NutsBenchmarkScenario
        {
            Name = "Codex testing native recovery", ScenarioId = Guid.NewGuid(), Revision = 1, HeldOut = true,
            Attachments = [new("order.json", "04B4E2F5302D9200A2C50F279B136A7A49FE51C5729BDA2C5689EB5F4A469977", order)],
            Cases = new[] { "first", "second", "unknown-dispatch" }.Select(name => new NutsBenchmarkCase
            {
                Name = name, TeamKey = team.Key, Role = "author", Prompt = "Return the fixture value.",
                Expected = new() { ["expected"] = JsonSerializer.SerializeToElement("secret answer"), ["units"] = JsonSerializer.SerializeToElement(12) }
            }).ToList()
        };
        var run = Method("RunAsync");
        var callback = StartCallback();
        if (expectedPlan != null)
        {
            var service = Service(emptySpooler);
            using var stream = (Stream)(await Invoke(Method("OpenSummaryExportAsync"), service, assessmentId, CancellationToken.None))!;
            using var summary = await JsonDocument.ParseAsync(stream);
            var saved = summary.RootElement;
            Check(saved.GetProperty("PlanSha256").GetString() == expectedPlan &&
                saved.GetProperty("Cases")[2].GetProperty("Status").GetString() == "Dispatch recorded; evaluation pending",
                "reopened process preserves the plan and uncertain case");
            var outcomes = saved.GetProperty("Cases")[1].GetProperty("Outcomes");
            Check(saved.GetProperty("Cases")[0].GetProperty("Status").GetString() == "Cancelled" &&
                saved.GetProperty("MeasuredSubjectCases").GetInt64() == 2 && saved.GetProperty("UnmeasuredSubjectCases").GetInt64() == 4 &&
                outcomes[0].GetProperty("Status").GetString() == "Refused" && !outcomes[0].GetProperty("FirstAttempt").GetBoolean() &&
                outcomes[0].GetProperty("ProviderAttempts").GetInt32() == 2 &&
                outcomes[1].GetProperty("Status").GetString() == "RevisionMismatch" &&
                outcomes[1].GetProperty("AnswerSha256").ValueKind == JsonValueKind.Null &&
                !saved.GetRawText().Contains("I cannot answer.") && !saved.GetRawText().Contains("secret answer"),
                "preserve cancelled answer, refusal and attempt count without crediting a swapped revision or exporting replies");
            await Invoke(Method("ResumeAsync"), service, assessmentId, callback, CancellationToken.None);
            Check(received.Count == 0, "fresh process cannot repeat completed or uncertain cases");
            Console.WriteLine("Passed native plan recovery in a fresh process with zero repeated sends.");
            return;
        }
        try
        {
            var unsupportedId = Guid.NewGuid();
            try
            {
                await Invoke(run, Service(spooler), unsupportedId, scenario, new List<ProviderModelReference> { specialist },
                    omitted, null, 0, 0, 4096, 512, 30, callback, CancellationToken.None);
                throw new InvalidOperationException("An assessment with only an embedding route started.");
            }
            catch (ArgumentException failure) when (failure.Message.Contains("at least one chat-capable", StringComparison.Ordinal)) { }
            Check(!Directory.Exists(Path.Combine(root, unsupportedId.ToString("N"))), "an ineligible-only request does not create an assessment");
            try
            {
                await Invoke(run, Service(spooler), assessmentId, scenario, subjects.Append(specialist).ToList(),
                    new List<ProviderModelReference> { specialist }, null, 0, 1, 4096, 512, 30, callback, cancel.Token);
                throw new InvalidOperationException("Cancellation was lost.");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
            var manifestFile = Path.Combine(folder, "manifest.json");
            var frozenBytes = File.ReadAllBytes(manifestFile);
            using var manifest = JsonDocument.Parse(frozenBytes);
            var planDigest = manifest.RootElement.GetProperty("PlanSha256").GetString()!;
            Check(planDigest.Length == 64 && planDigest.All(Uri.IsHexDigit), "native plan checksum");
            var plan = manifest.RootElement.GetProperty("Cases").EnumerateArray().Select(c => c.GetProperty("RunId").GetGuid()).ToArray();
            Check(received.SequenceEqual([plan[0]]), "cancellation leaves undispatched cases untouched");
            using (var stream = (Stream)(await Invoke(Method("OpenSummaryExportAsync"), Service(emptySpooler), assessmentId, CancellationToken.None))!)
            using (var summary = await JsonDocument.ParseAsync(stream))
            {
                var export = summary.RootElement;
                Check(export.GetProperty("PlanSha256").GetString() == planDigest &&
                    export.GetProperty("Execution").GetString() == "NativeCouncil" && export.GetProperty("AssessmentId").GetGuid() == assessmentId &&
                    export.GetProperty("PlannedSubjectCases").GetInt64() == 6 && export.GetProperty("MeasuredSubjectCases").GetInt64() == 1 &&
                    export.GetProperty("ExcludedSubjectCases").GetInt64() == 3 && export.GetProperty("ReviewerRoutes").GetArrayLength() == 0 &&
                    export.GetProperty("ExcludedSubjectRoutes").EnumerateArray().Single().GetString() == specialist.SelectionKey &&
                    export.GetProperty("UnmeasuredSubjectCases").GetInt64() == 5 && export.GetProperty("Cases")[1].GetProperty("Status").GetString() == "Planned" &&
                    export.GetProperty("SubjectRoutes").EnumerateArray().Select(route => route.GetString()).SequenceEqual(subjects.Select(s => s.SelectionKey)) &&
                    export.GetProperty("RouteRevisions").GetProperty(subjects[0].SelectionKey).GetString() == subjects[0].RevisionDigest &&
                    !export.GetRawText().Contains("secret answer"), "reopened export preserves the partial denominator, ordered routes and withheld answer");
            }
            var mismatchedReceipt = Path.Combine(folder, $"{plan[1]:N}-evaluation.json");
            File.Copy(Path.Combine(folder, $"{plan[0]:N}-evaluation.json"), mismatchedReceipt);
            try
            {
                await Invoke(Method("OpenSummaryExportAsync"), Service(emptySpooler), assessmentId, CancellationToken.None);
                throw new InvalidOperationException("Accepted another native case's evaluation receipt.");
            }
            catch (InvalidDataException failure) when (failure.Message.Contains("frozen native Council case", StringComparison.Ordinal)) { }
            File.Delete(mismatchedReceipt);
            File.WriteAllText(Path.Combine(folder, $"{plan[2]:N}-dispatch.json"), "{}");
            var resumed = Service(spooler);
            var readReview = Method("ReadReviewDecision");
            const string dissent = """{"supportsAnswer":false,"reason":"The value is different."}""";
            var encoded = System.Net.WebUtility.HtmlEncode(dissent);
            Check(Equals(readReview.Invoke(resumed, [dissent, false]), false) &&
                Equals(readReview.Invoke(resumed, [encoded, true]), false) &&
                readReview.Invoke(resumed, ["""{"supportsAnswer":true,"reason":""}""", false]) is null,
                "raw and display-encoded reviews preserve dissent and require a nonempty reason");
            foreach (var (response, displayEncoded) in new[] { (encoded, false), (System.Net.WebUtility.HtmlEncode(encoded), true),
                ("""{"supportsAnswer":false,"supportsAnswer":true,"reason":"duplicate"}""", false) })
            {
                try { readReview.Invoke(resumed, [response, displayEncoded]); throw new InvalidOperationException("Accepted malformed review JSON."); }
                catch (TargetInvocationException error) when (error.InnerException is JsonException) { }
            }
            var original = routes[0];
            foreach (var unavailable in new[] { routes[1].RevisionDigest, string.Empty })
            {
                routes[0] = original with { RevisionDigest = unavailable };
                try
                {
                    await Invoke(Method("ResumeAsync"), resumed, assessmentId, callback, CancellationToken.None);
                    throw new InvalidOperationException("Accepted a changed or unavailable model revision.");
                }
                catch (ArgumentException failure) when (failure.Message.Contains("frozen revision", StringComparison.Ordinal)) { }
            }
            Check(received.Count == 1 && !File.Exists(Path.Combine(folder, $"{plan[1]:N}-dispatch.json")),
                "changed and missing subject revisions fail before dispatch under the same model tag");
            routes[0] = original;
            await Invoke(Method("ResumeAsync"), resumed, assessmentId, callback, CancellationToken.None);
            await Invoke(Method("ResumeAsync"), Service(emptySpooler), assessmentId, callback, CancellationToken.None);
            Check(received.SequenceEqual([plan[0], plan[1]]) && File.ReadAllBytes(manifestFile).SequenceEqual(frozenBytes),
                "restart preserves exact plan and never redispatches completed or uncertain cases");
            var loaded = await Invoke(Method("LoadAsync"), Service(emptySpooler), assessmentId, CancellationToken.None);
            var result = JsonSerializer.SerializeToElement(loaded, loaded!.GetType()).GetProperty("Cases");
            Check(result[0].GetProperty("Outcomes")[0].GetProperty("Status").GetString() == "Correct" &&
                !result[0].GetProperty("Outcomes")[0].GetProperty("ReviewCountMet").GetBoolean() &&
                result[0].GetProperty("Outcomes")[1].GetProperty("Status").GetString() == "Unmeasured" &&
                result[1].GetProperty("ProviderTurns").GetArrayLength() == 2 && result[2].GetProperty("Outcomes").GetArrayLength() == 0,
                "only observed role answers receive measurement, missing reviewers remain visible");
            var transcript = (CouncilSpoolerSnapshot?)await Invoke(Method("LoadTranscriptAsync"), Service(emptySpooler), plan[0], CancellationToken.None);
            Check(transcript?.RunId == plan[0] && transcript.ChatRunId == plan[0], "restart rejoins the persisted native Chat transcript");
            await RunChildAsync("--reopen-native-fixture", assessmentId.ToString("N"), planDigest);

            // A partial restore can leave an evaluation without its marker and a stale display status.
            var completedMarker = Path.Combine(folder, $"{plan[0]:N}-dispatch.json");
            var completedReceipt = Path.Combine(folder, $"{plan[0]:N}-evaluation.json");
            var completedTranscript = Path.Combine(root, "transcripts", $"{plan[0]:N}.json");
            var originalReceipt = File.ReadAllBytes(completedReceipt);
            var stale = JsonNode.Parse(originalReceipt)!;
            stale["Status"] = "Planned";
            stale["Evidence"] = 1;
            File.WriteAllText(completedReceipt, stale.ToJsonString());
            File.Move(completedMarker, completedMarker + ".held");
            File.Move(completedTranscript, completedTranscript + ".held");
            await Invoke(Method("ResumeAsync"), Service(emptySpooler), assessmentId, callback, CancellationToken.None);
            Check(received.Count == 2 && !File.Exists(completedMarker),
                "restored evaluation must prevent redispatch even with a Planned label");
            File.Move(completedTranscript + ".held", completedTranscript);
            File.Delete(completedReceipt);
            await Invoke(Method("ResumeAsync"), Service(emptySpooler), assessmentId, callback, CancellationToken.None);
            static void CheckHold(string path, Guid runId, string source)
            {
                using var record = JsonDocument.Parse(File.ReadAllBytes(path));
                var hold = record.RootElement;
                Check(hold.GetProperty("RunId").GetGuid() == runId && hold.GetProperty("RecoverySource").GetString() == source &&
                    hold.TryGetProperty("ObservedAtUtc", out _) && !hold.TryGetProperty("UtcNow", out _),
                    "recovery records its source without inventing a dispatch time");
            }
            Check(received.Count == 2 && !File.Exists(completedReceipt), "a surviving transcript prevents redispatch");
            CheckHold(completedMarker, plan[0], "ArchivedTranscript");
            File.Delete(completedMarker);
            File.Move(completedMarker + ".held", completedMarker);
            File.WriteAllBytes(completedReceipt, originalReceipt);

            var staleSpooler = FixtureProxy.Create<ICouncilSpoolerService>((name, args) => name == "GetSnapshot"
                ? new CouncilSpoolerSnapshot { RunId = (Guid)args![0]!, Status = "Planned" } : throw new UnexpectedMethodException(name));
            await Invoke(Method("ResumeAsync"), Service(staleSpooler), assessmentId, callback, CancellationToken.None);
            Check(received.Count == 2, "stale spooler status cannot override an uncertain dispatch marker");
            var uncertainMarker = Path.Combine(folder, $"{plan[2]:N}-dispatch.json");
            File.Move(uncertainMarker, uncertainMarker + ".held");
            await Invoke(Method("LoadAsync"), Service(staleSpooler), assessmentId, CancellationToken.None);
            Check(!File.Exists(uncertainMarker), "read-only recovery cannot create dispatch evidence");
            await Invoke(Method("ResumeAsync"), Service(staleSpooler), assessmentId, callback, CancellationToken.None);
            await Invoke(Method("ResumeAsync"), Service(emptySpooler), assessmentId, callback, CancellationToken.None);
            Check(received.Count == 2 && !File.Exists(Path.Combine(folder, $"{plan[2]:N}-evaluation.json")),
                "observed activity must stay on hold after the live spooler disappears");
            CheckHold(uncertainMarker, plan[2], "LiveRun");
            await RunChildAsync("--reopen-native-fixture", assessmentId.ToString("N"), planDigest);
            Console.WriteLine("Passed partial restore with only evaluation, transcript or live spooler evidence and stale Planned labels.");

            async Task RejectPlan(JsonNode changed)
            {
                File.WriteAllText(manifestFile, changed.ToJsonString());
                try
                {
                    await Invoke(Method("ResumeAsync"), Service(emptySpooler), assessmentId, callback, CancellationToken.None);
                    throw new InvalidOperationException("Accepted changed native plan.");
                }
                catch (InvalidDataException failure) when (failure.Message.Contains("plan", StringComparison.Ordinal)) { }
            }
            // A new ID for the interrupted case would hide its dispatch marker while the scenario still matches.
            var replacementId = Guid.NewGuid();
            var changedPlan = JsonNode.Parse(frozenBytes)!;
            changedPlan["Cases"]![2]!["RunId"] = replacementId;
            await RejectPlan(changedPlan);
            foreach (var field in new[] { "OutputTokens", "ContextTokens", "TimeoutSeconds", "RequiredIndependentReviews" })
            {
                var modified = JsonNode.Parse(frozenBytes)!;
                modified[field] = modified[field]!.GetValue<int>() + 1;
                await RejectPlan(modified);
            }
            var missingDigest = JsonNode.Parse(frozenBytes)!.AsObject();
            missingDigest.Remove("PlanSha256");
            await RejectPlan(missingDigest);
            var modifiedRoute = JsonNode.Parse(frozenBytes)!;
            modifiedRoute["RouteRevisions"]![subjects[0].SelectionKey] = "";
            await RejectPlan(modifiedRoute);
            var legacy = JsonNode.Parse(frozenBytes)!.AsObject();
            legacy["Schema"] = 2;
            await RejectPlan(legacy);
            legacy.Remove("PlanSha256");
            File.WriteAllText(manifestFile, legacy.ToJsonString());
            await Invoke(Method("ResumeAsync"), Service(emptySpooler), assessmentId, callback, CancellationToken.None);
            var orphan = legacy.DeepClone();
            orphan["Cases"]![2]!["RunId"] = replacementId;
            await RejectPlan(orphan);
            var orphanReceipt = legacy.DeepClone();
            orphanReceipt["Cases"]![0]!["RunId"] = replacementId;
            File.Move(completedMarker, completedMarker + ".held");
            await RejectPlan(orphanReceipt);
            File.Move(completedMarker + ".held", completedMarker);
            Check(received.Count == 2 && !File.Exists(Path.Combine(folder, $"{replacementId:N}-dispatch.json")),
                "replacing a case ID cannot hide an uncertain dispatch");
            var tampered = JsonNode.Parse(frozenBytes)!;
            tampered["Scenario"]!["Attachments"]![0]!["Text"] = "altered order";
            File.WriteAllText(manifestFile, tampered.ToJsonString());
            try
            {
                await Invoke(Method("ResumeAsync"), resumed, assessmentId, callback, CancellationToken.None);
                throw new InvalidOperationException("Accepted changed attachment in native assessment restart.");
            }
            catch (ArgumentException failure) when (failure.Message.Contains("SHA-256", StringComparison.Ordinal)) { }
            Check(received.Count == 2, "changed attachment fails before another provider dispatch");
            legacy["Schema"] = 1;
            legacy.Remove("RouteRevisions");
            File.WriteAllText(manifestFile, legacy.ToJsonString());
            using (var stream = (Stream)(await Invoke(Method("OpenSummaryExportAsync"), resumed, assessmentId, CancellationToken.None))!)
            using (var summary = await JsonDocument.ParseAsync(stream))
                Check(summary.RootElement.GetProperty("RouteRevisions").ValueKind == JsonValueKind.Null &&
                    summary.RootElement.GetProperty("PlanSha256").ValueKind == JsonValueKind.Null,
                    "legacy exports preserve unknown model revisions");
            Console.WriteLine("Passed frozen route revision checks, restored exact revision and legacy unknown-revision export.");
            Console.WriteLine("Passed native attachment delivery on initial and resumed Council cases and rejection of changed frozen attachment bytes.");
            Console.WriteLine("Passed native assessment cancellation, restart, route fidelity, Chat transcript and missing-evidence controls using a fixture Council.");
        }
        finally
        {
            if (Directory.Exists(root) && string.Equals(Path.GetDirectoryName(Path.GetFullPath(root)), Path.TrimEndingDirectorySeparator(temp), StringComparison.OrdinalIgnoreCase))
                Directory.Delete(root, true);
        }
    }

    private static async Task VerifyLargeSelectionAsync()
    {
        const int count = 96;
        var maximum = count;
        var routes = Enumerable.Range(1, count).Select(i =>
            new MultiModelCouncilModelCandidate("shared-name", "Ollama", $"http://127.0.0.1:{22000 + i}", true, true, true, null)).ToList();
        var provider = FixtureProxy.Create<IProviderModelRuntimeService>((name, _) => name switch
        {
            "GetCandidatesAsync" => Task.FromResult<IReadOnlyList<MultiModelCouncilModelCandidate>>(routes),
            "Remember" => null,
            _ => throw new UnexpectedMethodException(name)
        });
        var policy = FixtureProxy.Create<ILocalGptRuntimePolicyDataService>((name, args) =>
            name == "GetInt" && (string?)args![0] == "MaxParticipants" ? maximum : throw new UnexpectedMethodException(name));
        var catalog = new LocalGptCatalogService(policy, NullLogger<LocalGptCatalogService>.Instance);
        var type = typeof(MultiModelCouncilService);
        // Only the three collaborators of this private selector are needed by the fixture.
        var selector = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        type.GetField("logger", flags)!.SetValue(selector, NullLogger<MultiModelCouncilService>.Instance);
        type.GetField("catalog", flags)!.SetValue(selector, catalog);
        type.GetField("providerModels", flags)!.SetValue(selector, provider);
        Task<List<string>> Select(MultiModelCouncilRequest request) =>
            (Task<List<string>>)type.GetMethod("SelectParticipantsAsync", flags)!.Invoke(selector, [request, "", CancellationToken.None])!;
        MultiModelCouncilRequest Request() => new() { ModelSelections = routes.Select(candidate => candidate.ToReference()).ToList() };
        var accepted = Request();
        accepted.CouncilLeaderModelName = routes[^1].SelectionKey;
        var result = await Select(accepted);
        Check(result.SequenceEqual(routes.Select(route => route.SelectionKey)) && accepted.CouncilLeaderModelName == routes[^1].SelectionKey,
            "96 same-name models on distinct endpoints keep exact order and last selected leader");
        maximum = count - 1;
        try { await Select(Request()); throw new InvalidOperationException("Selector truncated an explicit request."); }
        catch (InvalidOperationException failure) when (failure.GetType().Name == "CouncilModelSelectionException") { }
        maximum = count;
        var ambiguous = Request();
        ambiguous.CouncilLeaderModelName = "shared-name";
        try { await Select(ambiguous); throw new InvalidOperationException("Selector guessed an ambiguous leader."); }
        catch (InvalidOperationException failure) when (failure.GetType().Name == "CouncilModelSelectionException") { }
        routes[0] = routes[0] with { RevisionDigest = new string('A', 64) };
        var native = Request();
        typeof(MultiModelCouncilRequest).GetProperty("NativeAssessmentTeam", flags)!.SetValue(native, new OrganicCouncilTeamDefinition { Key = "fixture" });
        native.ModelSelections[0].RevisionDigest = new string('B', 64);
        try { await Select(native); throw new InvalidOperationException("Native Council rebound its frozen revision."); }
        catch (InvalidOperationException failure) when (failure.GetType().Name == "CouncilModelSelectionException") { }
        native.ModelSelections[0].RevisionDigest = routes[0].RevisionDigest;
        Check((await Select(native)).SequenceEqual(routes.Select(route => route.SelectionKey)), "native selector preserves the exact observed revisions");
        Console.WriteLine("Passed native participant selection for 96 same-name routes, explicit capacity rejection and ambiguous leader rejection.");
    }

    private static MethodInfo Method(string name) => typeof(NativeNutsAssessmentService).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static async Task<object?> Invoke(MethodInfo method, NativeNutsAssessmentService service, params object?[] args)
    {
        var task = (Task)method.Invoke(service, args)!;
        await task;
        return task.GetType().GetProperty("Result")?.GetValue(task);
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }
}

public class FixtureProxy : DispatchProxy
{
    private Func<string, object?[]?, object?> handler = null!;

    public static T Create<T>(Func<string, object?[]?, object?> handler) where T : class
    {
        var proxy = Create<T, FixtureProxy>();
        ((FixtureProxy)(object)proxy).handler = handler;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args) => handler(method!.Name, args);
}

internal sealed class UnexpectedMethodException(string name) : Exception(name);
