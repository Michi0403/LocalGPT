using System.ClientModel.Primitives;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

internal static class NativeDatabaseContext
{
    internal const string StockQuestion = "Return the sum of the stock quantities as JSON. Use null for the sum when the reference is missing.";
    internal static IReadOnlyDictionary<string, JsonElement> StockKey =>
        new Dictionary<string, JsonElement> { ["sum"] = JsonSerializer.SerializeToElement(15) };
    internal sealed record Conditions(NutsRouteRevision Route, string Role, int ContextTokens, bool Stream, int Attempts);
    internal static Conditions Stock { get; } = new(new("stock-fixture", "loopback-r1"), "Judge", 4096, false, 1);

    internal static IReadOnlyDictionary<Guid, string> Prepared(CouncilContextDelivery delivery) =>
        (IReadOnlyDictionary<Guid, string>)typeof(CouncilContextDelivery)
            .GetProperty("References", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(delivery)!;

    private sealed record Review(CouncilExecutionIdentity Scope, CouncilContextDecision Decision, string ExerciseSha256, Guid Baseline, Guid Assisted);

    // Keep the withheld key and question out of the saved review and process arguments.
    private static string ExerciseDigest(Conditions conditions) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { StockQuestion, StockKey, conditions })));

    private static string DatabasePath(Guid id) =>
        Path.Combine(Path.GetTempPath(), $"codex-testing-context-{id:N}.sqlite");

    private static (LocalGptProjectService Projects, CouncilKnowledgeService Knowledge) Services(TestFactory factory)
    {
        var initialize = FixtureProxy.Create<IDatabaseInitializationService>((name, _) => name == "InitializeAsync"
            ? Task.CompletedTask : throw new UnexpectedMethodException(name));
        var runtime = FixtureProxy.Create<ILocalGptRuntimePolicyDataService>((name, args) => (name, args?[0]) switch
        {
            ("GetInt", "AiBootstrapReferenceContextPercent") => 10,
            ("GetJson", "OllamaRequestBudgetPolicyJson") => new OllamaRequestBudgetPolicy(),
            ("GetJson", "ServiceQueryRuntimeParametersJson") => new ServiceQueryRuntimeParameters { KnowledgeMaximum = 64 },
            _ => throw new UnexpectedMethodException(name)
        });
        return (new LocalGptProjectService(factory, initialize, runtime, NullLogger<LocalGptProjectService>.Instance),
            new CouncilKnowledgeService(factory, initialize, null!, NullLogger<CouncilKnowledgeService>.Instance, null!, null!, runtime));
    }

    private static bool Matches(CouncilContextDelivery current, CouncilContextDecision reviewed) =>
        reviewed.ConsentSha256 is { Length: 64 } && reviewed.ContentSha256 is { Length: 64 } &&
        current.Receipt.Decisions is [var decision] && decision == reviewed &&
        Prepared(current).Keys.SequenceEqual([reviewed.KnowledgeId]);

    private static void Excluded(CouncilContextDelivery delivery, string reason)
    {
        var decision = delivery.Receipt.Decisions.Single();
        Check(decision.Reason == reason && decision.ContentSha256 == null && decision.ConsentSha256 == null &&
            Prepared(delivery).Count == 0 && delivery.Receipt.OllamaResponses.Count == 0, reason);
    }

    private sealed class DispatchProbe(Func<Task>? revokeOnFirstSend = null) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            if (Calls == 1 && revokeOnFirstSend != null)
            {
                await revokeOnFirstSend();
                return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);
            }
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        }
    }

    private static async Task AssertSdkConsentBlockedAsync(CouncilContextDelivery delivery, Func<Task>? revoke = null)
    {
        var handler = new DispatchProbe(revoke);
        using var client = new HttpClient(handler);
        var options = new ClientPipelineOptions
        {
            Transport = new HttpClientPipelineTransport(client),
            RetryPolicy = new ClientRetryPolicy(1)
        };
        var type = typeof(ProviderModelRuntimeService).GetNestedType("CouncilConsentPolicy", BindingFlags.NonPublic)!;
        options.AddPolicy((PipelinePolicy)Activator.CreateInstance(type, delivery)!, PipelinePosition.BeforeTransport);
        var pipeline = ClientPipeline.Create(options);
        using var message = pipeline.CreateMessage(new Uri("http://127.0.0.1/v1/chat/completions"), "POST", PipelineMessageClassifier.Default);
        try
        {
            await pipeline.SendAsync(message);
        }
        catch (InvalidOperationException ex) when (ex.GetType().Name == "CouncilContextConsentException")
        {
            Check(handler.Calls == (revoke == null ? 0 : 1), "SDK must check consent before the first send and each retry");
            return;
        }
        throw new InvalidOperationException($"Obsolete grant passed the SDK policy ({handler.Calls} calls).");
    }

    private static async Task AssertConsentBlockedAsync(CouncilContextDelivery delivery,
        Exception? databaseFailure = null, CancellationToken token = default)
    {
        const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
        var send = typeof(CouncilContextDelivery).GetMethod("SendOllamaAsync", methods)!;
        var failure = typeof(CouncilContextDelivery).GetMethod("TransportFailure", methods)!;
        var before = JsonSerializer.Serialize(delivery.Receipt);
        var priorAttempt = failure.Invoke(delivery, [Stock.Route, false]);
        var handler = new DispatchProbe();
        using var client = new HttpClient(handler);
        using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1/api/chat")
        {
            Content = System.Net.Http.Json.JsonContent.Create(new
            {
                model = Stock.Route.RouteKey, stream = Stock.Stream,
                messages = Prepared(delivery).Values.Select(content => new { role = "user", content })
            })
        };
        try
        {
            using var response = await (Task<HttpResponseMessage>)send.Invoke(delivery,
                [client, request, HttpCompletionOption.ResponseHeadersRead, token])!;
            throw new InvalidOperationException($"Obsolete grant reached the simulated provider. Calls received: {handler.Calls}.");
        }
        catch (InvalidOperationException ex) when (ex.GetType().Name == "CouncilContextConsentException")
        {
            Check(!token.IsCancellationRequested && ReferenceEquals(ex.InnerException, databaseFailure),
                "distinguish a changed grant from unavailable storage and cancellation");
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        Check(handler.Calls == 0 && JsonSerializer.Serialize(delivery.Receipt) == before &&
            Equals(priorAttempt, failure.Invoke(delivery, [Stock.Route, false])),
            "consent rejection must preserve real delivery evidence without recording an attempt");
    }

    private static async Task<Review> ReadReviewAsync(Guid id, string digest, Conditions conditions)
    {
        var bytes = await File.ReadAllBytesAsync(DatabasePath(id) + ".review");
        Check(Convert.ToHexString(SHA256.HashData(bytes)) == digest, "changed LearnBase review");
        var review = JsonSerializer.Deserialize<Review>(bytes) ?? throw new InvalidDataException("Missing review.");
        Check(review.Scope.ChatRunId == id, "review for another run");
        if (review.ExerciseSha256 != ExerciseDigest(conditions)) throw new InvalidDataException("Changed exercise.");
        return review;
    }

    internal static async Task VerifyReopenAsync(Guid id, string digest, string phase)
    {
        var review = await ReadReviewAsync(id, digest, Stock);
        var (_, knowledge) = Services(new TestFactory(DatabasePath(id), readOnly: true));
        var current = await knowledge.PrepareCouncilContextAsync(review.Scope, Stock.Role, Stock.ContextTokens, CancellationToken.None);
        Check(current.Receipt.OllamaResponses.Count == 0, "reopening a review cannot dispatch a request");
        Check(current.Receipt.Decisions is [var decision] && decision.KnowledgeId == review.Decision.KnowledgeId &&
            decision.TopicId == review.Decision.TopicId, "restart selected a different knowledge link");
        if (phase == "revoked") Excluded(current, "No valid Council consent");
        else Check(Matches(current, review.Decision), "reviewed grant did not survive restart");

        var root = DatabasePath(id) + ".native";
        NutsScenarioAttachment? initial = null;
        if (phase is "interrupt" or "assisted")
        {
            using var excerpt = JsonDocument.Parse(Prepared(current)[review.Decision.KnowledgeId].Split('\n', 2)[1]);
            initial = new("references/stock.txt", review.Decision.ContentSha256!, excerpt.RootElement.GetProperty("Content").GetString());
        }
        if (phase is "baseline" or "revoked")
            await NativeAssessmentRecovery.VerifyReviewedCaseAsync(review.Baseline, root, null,
                NativeAssessmentRecovery.Control.Baseline, phase == "baseline");
        if (phase is "assisted" or "revoked")
            await NativeAssessmentRecovery.VerifyReviewedCaseAsync(review.Assisted, root, initial,
                NativeAssessmentRecovery.Control.Assisted, phase == "assisted");
        if (phase is "interrupt" or "approved" or "revoked")
            await NativeAssessmentRecovery.VerifyReviewedCaseAsync(id, root, initial, NativeAssessmentRecovery.Control.Interrupted, phase == "interrupt");
    }

    private static async Task CheckGuidanceScopeAsync(TestFactory factory)
    {
        var profile = Guid.NewGuid();
        var current = Guid.NewGuid();
        var other = Guid.NewGuid();
        var vocabulary = FixtureProxy.Create<ILocalGptVocabularyService>((name, _) => name == "Get"
            ? new LocalGptVocabularySnapshot { HumanRequestApproval = "Approval", HumanStatusAnswered = "Answered", HumanStatusConsumed = "Consumed" }
            : throw new UnexpectedMethodException(name));
        var policy = FixtureProxy.Create<ILocalGptRuntimePolicyDataService>((name, args) =>
            name == "GetGuid" && args?[0] is "LocalHumanProfileId" ? profile : throw new UnexpectedMethodException(name));
        var human = new HumanCollaborationService(vocabulary, factory, null!, null!, policy, null!, NullLogger<HumanCollaborationService>.Instance);
        static HumanCollaborationRequest Answer(string label, Guid? run, string operation = "ai.help.escalate") => new()
        {
            CorrelationId = label, CouncilRunId = run, OperationKey = operation, RequestKind = "Guidance",
            Status = "Answered", UserResponse = label
        };
        var task = Answer("private-task-answer", null);
        await using (var seed = factory.CreateDbContext())
        {
            seed.AddRange(task, Answer("matching-answer", current), Answer("another-answer", other),
                Answer("shared-answer", null, "council.feedback"));
            await seed.SaveChangesAsync();
        }
        var first = await human.BuildCouncilBriefingAsync(current, 1);
        Check(!first.Contains("private-task-answer") && !first.Contains("another-answer") &&
            first.Contains("matching-answer") && first.Contains("shared-answer"), "Council received guidance for an unrelated task");
        var second = await human.BuildCouncilBriefingAsync(other, 1);
        Check(!second.Contains("private-task-answer") && !second.Contains("matching-answer") &&
            !second.Contains("shared-answer") && second.Contains("another-answer"), "Council guidance was lost or replayed");
        await using var verify = factory.CreateDbContext();
        var reserved = await verify.HumanCollaborationRequests.SingleAsync(row => row.Id == task.Id);
        Check(reserved.Status == "Answered" && reserved.ConsumedAtUtc == null, "Task owner lost its help response");
    }

    internal static async Task RunAsync(Func<CouncilContextDelivery, bool, Task> checkStockQuestion)
    {
        var id = Guid.NewGuid();
        var path = DatabasePath(id);
        var native = Directory.CreateDirectory(path + ".native");
        try
        {
            var factory = new TestFactory(path);
            var (projects, knowledge) = Services(factory);
            var local = new LocalGptProject { Name = "one" };
            var other = new LocalGptProject { Name = "another" };
            var topic = new LocalGptProjectTopic { Name = "fixture", ProjectId = local.Id, IsUserApproved = true };
            var otherTopic = new LocalGptProjectTopic { Name = "fixture", ProjectId = other.Id, IsUserApproved = true };
            var revision = new LocalGptProjectRevision { ProjectId = local.Id, IsCurrent = true, RevisionName = "r1" };
            CouncilKnowledgeEntry Note(string text) => new() { Content = text, Topic = text, Source = "Codex testing",
                IsUserApproved = true, VerificationStatus = "SourceBacked", ReviewStatus = "Current" };
            static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
            var allowed = Note("7 8");
            allowed.Scope = "LearnBase passage";
            allowed.Topic = "Stock quantities";
            allowed.Source = "https://example.org/stock.txt";
            allowed.SourceHash = Digest("First edition\n" + allowed.Content);
            allowed.VerificationStatus = "UserVerified";
            var prohibited = Note("forbidden-project-correction");
            var unlinked = Note("global reference");
            await using (var seed = factory.CreateDbContext())
            {
                await seed.Database.EnsureCreatedAsync();
                seed.AddRange(local, other, topic, otherTopic, revision, allowed, prohibited, unlinked);
                await seed.SaveChangesAsync();
            }
            await CheckGuidanceScopeAsync(factory);
            Task Grant() => projects.LinkKnowledgeAsync(topic.Id, new() { KnowledgeEntryId = allowed.Id, UserConfirmed = true,
                AllowCouncilContext = true, CouncilRole = Stock.Role, BindCurrentRevision = true });
            await Grant();
            await projects.LinkKnowledgeAsync(otherTopic.Id, new() { KnowledgeEntryId = prohibited.Id, UserConfirmed = true,
                AllowCouncilContext = true });
            var scope = new CouncilExecutionIdentity(id, local.Id, revision.Id) { AllowProjectKnowledge = true, ProjectTopicId = topic.Id };
            Task<CouncilContextDelivery> Fetch(CouncilExecutionIdentity id, string? role = null) =>
                knowledge.PrepareCouncilContextAsync(id, role ?? Stock.Role, Stock.ContextTokens, CancellationToken.None);
            // Both arms require a current review. Never send the payload cached during review.
            async Task<CouncilContextDelivery?> PrepareArm(CouncilContextDecision reviewed, bool assisted)
            {
                var current = await Fetch(scope);
                if (!Matches(current, reviewed)) return null;
                return assisted ? current : await Fetch(scope with { AllowProjectKnowledge = false });
            }
            var granted = await Fetch(scope);
            Check(granted.Receipt.Decisions.Count == 1 && granted.Receipt.Decisions.Single().KnowledgeId == allowed.Id
                && granted.Receipt.Decisions.Single().Reason == "Prepared for participant", "SQL project and topic isolation");
            var firstGrant = granted.Receipt.Decisions.Single();
            Check(firstGrant.ConsentSha256 is { Length: 64 } &&
                (await Fetch(scope)).Receipt.Decisions.Single() == firstGrant, "stable consent across fresh database reads");
            Excluded(await Fetch(scope, "Writer"), "Different role");
            Excluded(await Fetch(scope with { ProjectRevisionId = Guid.NewGuid() }), "Different project revision");
            Check((await Fetch(scope with { AllowProjectKnowledge = false })).Receipt.Decisions.Count == 0, "disabled context lookup");
            Check((await knowledge.GetGlobalReferenceEntriesAsync()).Select(entry => entry.Id).SequenceEqual([unlinked.Id]), "global lookup excludes both projects");
            // Same excerpt in a different source revision still needs its own review.
            DateTime originalGrantTime;
            await using (var update = factory.CreateDbContext())
            {
                originalGrantTime = await update.LocalGptProjectTopicKnowledgeLinks.Where(x => x.ProjectTopicId == topic.Id)
                    .Select(x => x.LinkedAtUtc).SingleAsync();
                var passage = await update.CouncilKnowledgeEntries.SingleAsync(x => x.Id == allowed.Id);
                passage.SourceHash = Digest("Second edition\n" + passage.Content);
                await update.SaveChangesAsync();
            }
            Excluded(await Fetch(scope), "Knowledge changed since consent");
            await Grant();
            // Hold the timestamp constant to isolate the source change from the grant renewal.
            await using (var update = factory.CreateDbContext())
            {
                var link = await update.LocalGptProjectTopicKnowledgeLinks.SingleAsync(x => x.ProjectTopicId == topic.Id);
                link.LinkedAtUtc = originalGrantTime;
                await update.SaveChangesAsync();
            }
            var renewed = await Fetch(scope);
            Check(renewed.Receipt.Decisions.Single().ContentSha256 == Digest(allowed.Content) &&
                Prepared(renewed).Keys.SequenceEqual([allowed.Id]), "reviewed excerpt identity and digest");
            var secondGrant = renewed.Receipt.Decisions.Single();
            Check(secondGrant.ConsentSha256 is { Length: 64 } && secondGrant.ConsentSha256 != firstGrant.ConsentSha256 &&
                secondGrant.ContentSha256 == firstGrant.ContentSha256 &&
                Prepared(renewed)[allowed.Id] == Prepared(granted)[allowed.Id], "new consent for identical provider input");
            await AssertConsentBlockedAsync(granted);
            var unavailable = new IOException("Synthetic unavailable consent store");
            factory.OnOpen = () => throw unavailable;
            await AssertConsentBlockedAsync(renewed, unavailable);
            using var cancel = new CancellationTokenSource();
            factory.OnOpen = cancel.Cancel;
            await AssertConsentBlockedAsync(renewed, token: cancel.Token);
            factory.OnOpen = null;
            Check(await PrepareArm(firstGrant, false) == null && await PrepareArm(firstGrant, true) == null,
                "reapproval of identical text cannot resume the previous comparison");
            Check(await PrepareArm(secondGrant with { ConsentSha256 = null }, true) == null,
                "legacy decision cannot identify the reviewed grant");
            var review = JsonSerializer.SerializeToUtf8Bytes(new Review(scope, secondGrant, ExerciseDigest(Stock), Guid.NewGuid(), Guid.NewGuid()));
            var digest = Convert.ToHexString(SHA256.HashData(review));
            await File.WriteAllBytesAsync(path + ".review", review);
            var baseline = await PrepareArm(secondGrant, false) ?? throw new InvalidOperationException("Missing reviewed baseline.");
            await checkStockQuestion(baseline, false);
            await NativeAssessmentRecovery.RunChildAsync("--reopen-learnbase-fixture", id.ToString("N"), digest, "baseline");

            // A separate native exercise stops after the simulated Council receives its input.
            await NativeAssessmentRecovery.RunChildAsync("--reopen-learnbase-fixture", id.ToString("N"), digest, "interrupt");
            await NativeAssessmentRecovery.RunChildAsync("--reopen-learnbase-fixture", id.ToString("N"), digest, "approved");
            foreach (var changed in new[] { Stock with { Route = Stock.Route with { ModelRevision = "loopback-r2" } },
                         Stock with { Attempts = 2 }, Stock with { ContextTokens = 1024 }, Stock with { Role = "Writer" },
                         Stock with { Stream = true } })
            {
                try { await ReadReviewAsync(id, digest, changed); }
                catch (InvalidDataException) { continue; }
                throw new InvalidOperationException("Changed exercise passed a saved review.");
            }
            var resumed = (await ReadReviewAsync(id, digest, Stock)).Decision;
            await projects.LinkKnowledgeAsync(topic.Id, new() { KnowledgeEntryId = unlinked.Id, UserConfirmed = true,
                AllowCouncilContext = true, CouncilRole = Stock.Role, BindCurrentRevision = true });
            Check(Prepared(await Fetch(scope)).Count == 2 && await PrepareArm(resumed, true) == null,
                "a second approved passage blocks resumption before dispatch");
            await projects.UnlinkKnowledgeAsync(topic.Id, unlinked.Id, userConfirmed: true);
            var assisted = await PrepareArm(resumed, true) ?? throw new InvalidOperationException("Missing reviewed passage.");
            await checkStockQuestion(assisted, true);
            await NativeAssessmentRecovery.RunChildAsync("--reopen-learnbase-fixture", id.ToString("N"), digest, "assisted");
            Check(renewed.Receipt.OllamaResponses.Count == 0, "preparation stays separate from the actual send");
            var saved = JsonSerializer.Serialize(assisted.Receipt);
            var reopened = JsonSerializer.Deserialize<CouncilContextReceipt>(saved)!;
            Check(reopened.Decisions.Single() == secondGrant && reopened.OllamaResponses is [{ Status: 200 } sent] &&
                sent.IncludedKnowledgeIds.SequenceEqual([secondGrant.KnowledgeId]) &&
                !saved.Contains(allowed.Source) && !saved.Contains(allowed.Content) && !saved.Contains(allowed.Topic),
                "redacted consent and delivery evidence survive serialization");
            await AssertSdkConsentBlockedAsync(renewed, () => projects.LinkKnowledgeAsync(topic.Id,
                new() { KnowledgeEntryId = allowed.Id, UserConfirmed = true, AllowCouncilContext = false }));
            await AssertSdkConsentBlockedAsync(renewed);
            await NativeAssessmentRecovery.RunChildAsync("--reopen-learnbase-fixture", id.ToString("N"), digest, "revoked");
            Console.WriteLine("Passed separate native baseline and approved passage grading, model and attempt evidence after revocation.");
            Console.WriteLine("Passed interrupted native LearnBase dispatch with zero repeat calls before and after revocation.");
            Check(await PrepareArm(resumed, false) == null && await PrepareArm(resumed, true) == null,
                "revocation blocks both arms even with the saved review");
            await AssertConsentBlockedAsync(renewed);
            await AssertConsentBlockedAsync(assisted);
            var blockedStep = new MultiModelCouncilStep { Error = "CouncilProjectConsentBlocked; Project review required." };
            Check(JsonSerializer.Deserialize<MultiModelCouncilStep>(JsonSerializer.Serialize(blockedStep))!.IsInfrastructureFailure &&
                !new MultiModelCouncilStep { Error = "Invalid model answer." }.IsInfrastructureFailure,
                "reopened consent blocks stay outside model competence scores");
            Console.WriteLine("Passed LearnBase grant replacement, revocation before first dispatch and revocation before retry.");
            // The independent revocation control sends only the question.
            var revoked = await Fetch(scope);
            Excluded(revoked, "No valid Council consent");
            await checkStockQuestion(revoked, false);
            Console.WriteLine("Passed SQLite LearnBase role, project, revision, source change, delivery and fresh-process approval and revocation checks.");
        }
        finally
        {
            File.Delete(path + ".review");
            File.Delete(path);
            native.Delete(recursive: true);
        }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    private sealed class TestFactory(string path, bool readOnly = false) : IDbContextFactory<LocalGptMemoryDbContext>
    {
        public Action? OnOpen { get; set; }

        public LocalGptMemoryDbContext CreateDbContext()
        {
            OnOpen?.Invoke();
            return new(new DbContextOptionsBuilder<LocalGptMemoryDbContext>().UseSqlite(new SqliteConnectionStringBuilder
            {
                DataSource = path, Pooling = false,
                Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate
            }.ToString()).Options);
        }
    }
}
