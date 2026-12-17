using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

internal static class NativeDatabaseContext
{
    internal const int StockContextTokens = 4096;

    internal static IReadOnlyDictionary<Guid, string> Prepared(CouncilContextDelivery delivery) =>
        (IReadOnlyDictionary<Guid, string>)typeof(CouncilContextDelivery)
            .GetProperty("References", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(delivery)!;

    internal static async Task RunAsync(Func<CouncilContextDelivery, bool, Task> checkStockQuestion)
    {
        var path = Path.Combine(Path.GetTempPath(), $"codex-testing-context-{Guid.NewGuid():N}.sqlite");
        try
        {
            var factory = new TestFactory(path);
            var initialize = FixtureProxy.Create<IDatabaseInitializationService>((name, _) => name == "InitializeAsync"
                ? Task.CompletedTask : throw new UnexpectedMethodException(name));
            var runtime = FixtureProxy.Create<ILocalGptRuntimePolicyDataService>((name, args) => (name, args?[0]) switch
            {
                ("GetInt", "AiBootstrapReferenceContextPercent") => 10,
                ("GetJson", "OllamaRequestBudgetPolicyJson") => new OllamaRequestBudgetPolicy(),
                ("GetJson", "ServiceQueryRuntimeParametersJson") => new ServiceQueryRuntimeParameters { KnowledgeMaximum = 64 },
                _ => throw new UnexpectedMethodException(name)
            });
            var projects = new LocalGptProjectService(factory, initialize, runtime, NullLogger<LocalGptProjectService>.Instance);
            var knowledge = new CouncilKnowledgeService(factory, initialize, null!, NullLogger<CouncilKnowledgeService>.Instance, null!, null!, runtime);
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
            Task Grant() => projects.LinkKnowledgeAsync(topic.Id, new() { KnowledgeEntryId = allowed.Id, UserConfirmed = true,
                AllowCouncilContext = true, CouncilRole = "Judge", BindCurrentRevision = true });
            await Grant();
            await projects.LinkKnowledgeAsync(otherTopic.Id, new() { KnowledgeEntryId = prohibited.Id, UserConfirmed = true,
                AllowCouncilContext = true });
            var scope = new CouncilExecutionIdentity(Guid.NewGuid(), local.Id, revision.Id) { AllowProjectKnowledge = true, ProjectTopicId = topic.Id };
            Task<CouncilContextDelivery> Fetch(CouncilExecutionIdentity id, string role = "Judge") =>
                knowledge.PrepareCouncilContextAsync(id, role, StockContextTokens, CancellationToken.None);
            // Both arms require a current review. Never send the payload cached during review.
            async Task<CouncilContextDelivery?> PrepareArm(CouncilContextDecision reviewed, bool assisted)
            {
                var current = await Fetch(scope);
                if (reviewed.ConsentSha256 is not { Length: 64 } || reviewed.ContentSha256 is not { Length: 64 } ||
                    current.Receipt.Decisions is not [var decision] || decision != reviewed ||
                    !Prepared(current).Keys.SequenceEqual([reviewed.KnowledgeId])) return null;
                return assisted ? current : await Fetch(scope with { AllowProjectKnowledge = false });
            }
            var granted = await Fetch(scope);
            Check(granted.Receipt.Decisions.Count == 1 && granted.Receipt.Decisions.Single().KnowledgeId == allowed.Id
                && granted.Receipt.Decisions.Single().Reason == "Prepared for participant", "SQL project and topic isolation");
            var firstGrant = granted.Receipt.Decisions.Single();
            Check(firstGrant.ConsentSha256 is { Length: 64 } &&
                (await Fetch(scope)).Receipt.Decisions.Single() == firstGrant, "stable consent across fresh database reads");
            static void Excluded(CouncilContextDelivery delivery, string reason)
            {
                var decision = delivery.Receipt.Decisions.Single();
                Check(decision.Reason == reason && decision.ContentSha256 == null && decision.ConsentSha256 == null &&
                    Prepared(delivery).Count == 0 && delivery.Receipt.OllamaResponses.Count == 0, reason);
            }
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
            Check(await PrepareArm(firstGrant, false) == null && await PrepareArm(firstGrant, true) == null,
                "reapproval of identical text cannot resume the previous comparison");
            Check(await PrepareArm(secondGrant with { ConsentSha256 = null }, true) == null,
                "legacy decision cannot identify the reviewed grant");
            var review = JsonSerializer.Serialize(secondGrant);
            var baseline = await PrepareArm(secondGrant, false) ?? throw new InvalidOperationException("Missing reviewed baseline.");
            await checkStockQuestion(baseline, false);

            // Interruption between arms. Another authorized reference changes the experiment.
            var resumed = JsonSerializer.Deserialize<CouncilContextDecision>(review)!;
            await projects.LinkKnowledgeAsync(topic.Id, new() { KnowledgeEntryId = unlinked.Id, UserConfirmed = true,
                AllowCouncilContext = true, CouncilRole = "Judge", BindCurrentRevision = true });
            Check(Prepared(await Fetch(scope)).Count == 2 && await PrepareArm(resumed, true) == null,
                "a second approved passage blocks resumption before dispatch");
            await projects.UnlinkKnowledgeAsync(topic.Id, unlinked.Id, userConfirmed: true);
            var assisted = await PrepareArm(resumed, true) ?? throw new InvalidOperationException("Missing reviewed passage.");
            await checkStockQuestion(assisted, true);
            Check(renewed.Receipt.OllamaResponses.Count == 0, "preparation stays separate from the actual send");
            var saved = JsonSerializer.Serialize(assisted.Receipt);
            var reopened = JsonSerializer.Deserialize<CouncilContextReceipt>(saved)!;
            Check(reopened.Decisions.Single() == secondGrant && reopened.OllamaResponses is [{ Status: 200 } sent] &&
                sent.IncludedKnowledgeIds.SequenceEqual([secondGrant.KnowledgeId]) &&
                !saved.Contains(allowed.Source) && !saved.Contains(allowed.Content) && !saved.Contains(allowed.Topic),
                "redacted consent and delivery evidence survive serialization");
            await projects.LinkKnowledgeAsync(topic.Id, new() { KnowledgeEntryId = allowed.Id, UserConfirmed = true, AllowCouncilContext = false });
            Check(await PrepareArm(resumed, false) == null && await PrepareArm(resumed, true) == null,
                "revocation blocks both arms even with the saved review");
            // The independent revocation control sends only the question.
            var revoked = await Fetch(scope);
            Excluded(revoked, "No valid Council consent");
            await checkStockQuestion(revoked, false);
            Console.WriteLine("Passed SQLite LearnBase role, project, revision, source change, review resumption, delivery and revocation checks.");
        }
        finally { File.Delete(path); }
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    private sealed class TestFactory(string path) : IDbContextFactory<LocalGptMemoryDbContext>
    {
        public LocalGptMemoryDbContext CreateDbContext() => new(new DbContextOptionsBuilder<LocalGptMemoryDbContext>()
            .UseSqlite($"Data Source={path};Pooling=False").Options);
    }
}
