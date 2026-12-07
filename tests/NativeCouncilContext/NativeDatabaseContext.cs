using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

internal static class NativeDatabaseContext
{
    internal static async Task<CouncilContextDelivery> RunAsync()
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
            var allowed = Note("fixture approved correction");
            var prohibited = Note("forbidden-project-correction");
            var unlinked = Note("global reference");
            await using (var seed = factory.CreateDbContext())
            {
                await seed.Database.EnsureCreatedAsync();
                seed.AddRange(local, other, topic, otherTopic, revision, allowed, prohibited, unlinked);
                await seed.SaveChangesAsync();
            }
            await projects.LinkKnowledgeAsync(topic.Id, new() { KnowledgeEntryId = allowed.Id, UserConfirmed = true,
                AllowCouncilContext = true, CouncilRole = "Judge", BindCurrentRevision = true });
            await projects.LinkKnowledgeAsync(otherTopic.Id, new() { KnowledgeEntryId = prohibited.Id, UserConfirmed = true,
                AllowCouncilContext = true });
            var scope = new CouncilExecutionIdentity(Guid.NewGuid(), local.Id, revision.Id) { AllowProjectKnowledge = true, ProjectTopicId = topic.Id };
            Task<CouncilContextDelivery> Fetch(CouncilExecutionIdentity id, string role = "Judge") =>
                knowledge.PrepareCouncilContextAsync(id, role, 8192, CancellationToken.None);
            var granted = await Fetch(scope);
            Check(granted.Receipt.Decisions.Count == 1 && granted.Receipt.Decisions.Single().KnowledgeId == allowed.Id
                && granted.Receipt.Decisions.Single().Reason == "Prepared for participant", "SQL project and topic isolation");
            Check((await Fetch(scope, "Writer")).Receipt.Decisions.Single().Reason == "Different role", "persisted role scope");
            Check((await Fetch(scope with { ProjectRevisionId = Guid.NewGuid() })).Receipt.Decisions.Single().Reason == "Different project revision", "persisted revision scope");
            Check((await Fetch(scope with { AllowProjectKnowledge = false })).Receipt.Decisions.Count == 0, "disabled context lookup");
            Check((await knowledge.GetGlobalReferenceEntriesAsync()).Select(entry => entry.Id).SequenceEqual([unlinked.Id]), "global lookup excludes both projects");
            await projects.LinkKnowledgeAsync(topic.Id, new() { KnowledgeEntryId = allowed.Id, UserConfirmed = true, AllowCouncilContext = false });
            Check((await Fetch(scope)).Receipt.Decisions.Single().Reason == "No valid Council consent", "persisted revocation");
            Console.WriteLine("Passed SQLite consent grant, project/global isolation, role/revision restrictions, disable and revocation.");
            return granted;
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
