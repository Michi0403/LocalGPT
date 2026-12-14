using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class LearnBasePassages
{
    private string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private async Task CheckLearningAsync(IServiceProvider services, LocalGptMemoryDbContext db, List<CouncilKnowledgeEntry> local)
    {
        var knowledge = services.GetRequiredService<ICouncilKnowledgeService>();
        var handlers = services.GetServices<IDxAiFunctionHandler>().ToDictionary(h => h.Descriptor.Name);
        var search = handlers["localgpt.knowledge.passages"];
        var suggest = handlers["localgpt.knowledge.passages.suggest-regex"];
        var query = new DxAiFunctionInvocationRequest { Parameters = JsonSerializer.SerializeToElement(new { query = "c++" }) };
        async Task<int> CountMatches()
        {
            var result = await search.InvokeAsync(query);
            return JsonSerializer.SerializeToElement(result.Value).GetProperty("References").GetArrayLength();
        }
        var article = new CouncilKnowledgeEntry
        {
            Scope = "LearnBase passage", Topic = "Fixture", Source = "https://example.org/article.md",
            SourceHash = Hash("example file"), Tags = "learn-base; document:" + Hash("example document"),
            Content = "C++ and a.b use literal punctuation in this fixture."
        };
        await knowledge.SaveEntryAsync(article);
        Check(await CountMatches() == 0, "Unreviewed source must not appear");
        async Task<int> GlobalPassages() => (await knowledge.GetGlobalReferenceEntriesAsync(10000))
            .Count(x => x.Scope == "LearnBase passage");
        Check(await GlobalPassages() == 0, "Unreviewed sources in Council briefing");
        foreach (var row in local.Append(article))
        {
            row.IsUserApproved = true;
            row.VerificationStatus = "UserVerified";
            row.ReviewStatus = "Current";
            await knowledge.SaveEntryAsync(row);
        }
        Check(await CountMatches() == 1 && await GlobalPassages() == 1, "Only verified public evidence should be retrievable");
        var curator = services.GetRequiredService<IRegexCuratorService>();
        var basis = (await curator.ListApprovedPatternsAsync()).Where(x => x.Pattern.Length is > 1 and < 120 && !x.Pattern.Contains('#'))
            .OrderBy(x => x.Id).First();
        var original = basis.PatternSha256;
        async Task<DxAiFunctionInvocationResult> Draft(string term, string? name, string? digest, bool confirmed = true) =>
            await suggest.InvokeAsync(new()
            {
                UserConfirmed = confirmed,
                Parameters = JsonSerializer.SerializeToElement(new { knowledgeId = article.Id, contentSha256 = Hash(article.Content),
                    terms = new[] { term }, extendPattern = name, patternSha256 = digest })
            });
        Check(!(await Draft("C++",null,null,false)).Succeeded && !(await Draft("absent",null,null)).Succeeded &&
            !(await Draft("a.b",basis.Name,Hash("changed"))).Succeeded, "Confirmation, exact source and base pin");
        var candidate = await Draft("a.b",null,null);
        var extension = await Draft("C++",basis.Name,original);
        Check(candidate.Succeeded && extension.Succeeded && !(await Draft("a.b",null,null)).Succeeded, "Separate immutable drafts");
        var regexes = await db.RegexPatterns.AsNoTracking().Where(x => x.Name.StartsWith("learnbase.")).ToListAsync();
        Check(regexes.Count == 2 && regexes.Any(x => x.Pattern == @"(?:a\.b)") &&
            regexes.Any(x => x.Pattern.Contains(basis.Pattern) && x.Pattern.Contains(@"C\+\+")) &&
            (await db.RegexPatterns.AsNoTracking().SingleAsync(x => x.Id == basis.Id)).PatternSha256 == original &&
            (await curator.ListApprovedPatternsAsync()).All(x => !x.Name.StartsWith("learnbase.")) &&
            await db.CouncilKnowledgeRegexPatternLinks.CountAsync(x => x.KnowledgeEntryId == article.Id && !x.IsEnabled) == 2,
            "Regex review gate and inactive links");

        var training = services.GetRequiredService<IModelTrainingService>();
        ModelTrainingKnowledgeSample Sample(CouncilKnowledgeEntry row, int i) =>
            new(row.Id, Hash(row.Content), $"fixture question {i}", i == 2, $"independent fixture family {i}");
        await RejectAsync(() => training.BuildKnowledgeDatasetAsync("fixture", [Sample(local[0],0),Sample(local[1],1),Sample(local[2],2)]),
            "different passages from the same source crossed splits");
        var prepared = await training.BuildKnowledgeDatasetAsync("fixture", [Sample(local[0],0),Sample(local[1],1),Sample(article,2)]);
        Task Replay() => (Task)training.GetType().GetMethod("InspectDatasetAsync", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(training, [prepared.JobFolder, Path.Combine(prepared.JobFolder, "train.jsonl"),
                Path.Combine(prepared.JobFolder, "eval.jsonl"), CancellationToken.None])!;
        await Replay();
        var tags = article.Tags;
        article.Tags = "learn-base; document:" + Hash("different document");
        await knowledge.SaveEntryAsync(article);
        await RejectAsync(Replay, "document identity changed");
        article.Tags = tags;
        article.SourceHash = Hash("updated upstream file");
        await knowledge.SaveEntryAsync(article);
        await RejectAsync(Replay, "upstream revision changed without changing the excerpt");

        var project = new LocalGptProject { Name = "fixture" };
        var topic = new LocalGptProjectTopic { Name = "docs", ProjectId = project.Id, IsUserApproved = true };
        var revision = new LocalGptProjectRevision { ProjectId = project.Id, IsCurrent = true, RevisionName = "r1" };
        db.AddRange(project, topic, revision);
        await db.SaveChangesAsync();
        await services.GetRequiredService<ILocalGptProjectService>().LinkKnowledgeAsync(topic.Id, new()
        {
            KnowledgeEntryId = article.Id, UserConfirmed = true, AllowCouncilContext = true, CouncilRole = "Judge", BindCurrentRevision = true
        });
        Check(await CountMatches() == 0 && await GlobalPassages() == 0, "Project passage must leave global lookup");
        var execution = new CouncilExecutionIdentity(Guid.NewGuid(), project.Id, revision.Id)
            { AllowProjectKnowledge = true, ProjectTopicId = topic.Id };
        async Task<string> Status(string role) => (await knowledge.PrepareCouncilContextAsync(execution, role, 8192, CancellationToken.None))
            .Receipt.Decisions.Single().Reason;
        Check(await Status("Judge") == "Prepared for participant" && await Status("Author") == "Different role", "Role consent");
        Console.WriteLine("Passed verified lookup, inactive regex drafts, approved pattern extension, same-document holdout, GRAFT replay and project consent.");
    }

    private async Task CheckReviewPagesAsync(IServiceProvider services, LocalGptMemoryDbContext db)
    {
        var editor = services.GetRequiredService<LearnBasePassageService>();
        var review = editor.GetType().GetMethod("ReviewPageAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var document = Hash("long article");
        var rows = Enumerable.Range(1, 251).Select(i => new CouncilKnowledgeEntry
        {
            Scope = "LearnBase passage", Source = "fixture.md", Topic = $"Long article {i:D6}",
            Content = $"Section {i:D6}", SourceHash = document, ReviewStatus = "NeedsUserReview"
        }).ToArray();
        db.AddRange(rows);
        await db.SaveChangesAsync();
        async Task<(List<CouncilKnowledgeEntry> Rows, bool More)> Read(string search, int page) =>
            await (Task<(List<CouncilKnowledgeEntry>, bool)>)review.Invoke(editor, [search, page, CancellationToken.None])!;
        var a = await Read("FIXTURE.MD", 0);
        var b = await Read(document, 1);
        var c = await Read(document, 2);
        var knowledge = services.GetRequiredService<ICouncilKnowledgeService>();
        Check(a.More && b.More && !c.More &&
            a.Rows.Concat(b.Rows).Concat(c.Rows).Select(x => x.Id).SequenceEqual(rows.Select(x => x.Id)) &&
            (await Read("Section 000251", 0)).Rows.Single().Id == rows[^1].Id &&
            (await knowledge.GetNotesAsync(true, 1000)).All(x => x.Scope != "LearnBase passage"),
            "Long article review and profile isolation");
        Console.WriteLine("Passed 251-passage local review across three batches, full search and compact note separation.");
    }

    private async Task CheckWorkbenchAsync(IServiceProvider services, LocalGptMemoryDbContext db)
    {
        const string inspect = "localgpt.nuts.inspect";
        var catalog = services.GetRequiredService<IDxAiFunctionCatalogService>();
        await catalog.SynchronizeAsync();
        var workbench = services.GetRequiredService<DxAiFunctionWorkbenchService>();
        Task<T> Call<T>(string name, params object[] args) =>
            (Task<T>)typeof(DxAiFunctionWorkbenchService).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(workbench, args)!;
        var names = await Call<IReadOnlyList<string>>("GetInteractiveFunctionNamesAsync", CancellationToken.None);
        Check(names.Contains("localgpt.knowledge.passages") && names.Contains("localgpt.knowledge.passages.suggest-regex") &&
            names.Contains("localgpt.knowledge.remote.inspect") && names.Contains("localgpt.knowledge.remote.import") &&
            names.Contains(inspect) && !(await catalog.GetAiFunctionsAsync()).Any(x => x.Function.Name == inspect) &&
            (await catalog.GetByFunctionNameAsync(inspect)) is { ExposeToOneWire: false, AllowRemoteInvocation: false },
            "Registered operator-only catalog entry");
        var scope = new NutsPolicyScope("Codex testing", "Author", Guid.NewGuid(), Guid.NewGuid(), "council.source-manifest.json", "1");
        var registry = services.GetRequiredService<IDxAiFunctionRegistry>();
        Check((await registry.InvokeAsync(inspect, new() { PreviewOnly = true, Parameters = JsonSerializer.SerializeToElement(new { }) }))
            .Status == "DisabledByUserPolicy", "Generic dispatch is disabled");
        async Task<JsonElement> Run(object input)
        {
            var parameters = JsonSerializer.Serialize(input, JsonSerializerOptions.Web);
            var preview = await Call<DxAiFunctionInvocationResult>("PreviewInteractiveAsync", inspect, parameters, CancellationToken.None);
            if (preview.Value is not DxAiFunctionInvocationPreview { IsReadOnly: true, RequiresHumanApproval: false } details)
                throw new InvalidDataException("Failed workbench preview " + preview.Status);
            Task<DxAiFunctionInvocationResult> Invoke(string value) => Call<DxAiFunctionInvocationResult>("ExecuteInteractiveAsync",
                inspect, value, details.PreviewFingerprint, CancellationToken.None);
            Check((await Invoke(JsonSerializer.Serialize(new { scope, page = 2 }, JsonSerializerOptions.Web))).Status == "StalePreview",
                "Changed request did not invalidate the workbench preview");
            var result = await Invoke(parameters);
            if (!result.Succeeded || result.FunctionName != inspect) throw new InvalidDataException("Failed workbench execution " + result.Status);
            return JsonSerializer.SerializeToElement(result.Value);
        }
        var empty = await Run(new { scope });
        Check(empty.GetProperty("Inventory").GetProperty("Routes").GetInt32() == 0, "Empty admission prerequisites");
        var rows = Enumerable.Range(0, 3).Select(i => new CouncilLearningEvidence
        {
            Id = Hash($"row-{i}"), CandidateId = "fixture", RunId = Guid.NewGuid(), TeamKey = scope.TeamKey, Role = scope.Role,
            ProjectId = scope.ProjectId, ProjectRevisionId = scope.ProjectRevisionId, RouteKey = $"route-{i % 2}", ModelRevision = "fixture-v1",
            Evaluator = scope.Evaluator, EvaluatorRevision = "1", EvidenceKind = "StructuredResponse", Passed = i != 1,
            PromptSha256 = Hash($"prompt-{i}"), SourceSha256 = Hash($"answer-{i}"), ObservedUtc = DateTime.UtcNow,
            ExecutionConditionsSha256 = i == 0 ? Hash("input with reference") : null
        }).ToArray();
        db.AddRange(rows);
        await db.SaveChangesAsync();
        var populated = await Run(new { scope });
        Check(populated.GetProperty("Inventory").GetProperty("Routes").GetInt32() == 2 &&
            populated.GetProperty("AdmissionCandidates").EnumerateArray().Count(x =>
                x.GetProperty("ReferenceInputSha256").ValueKind == JsonValueKind.String) == 1, "Scoped reference attribution");
        var recipe = new NutsTrainingRecipe(2, 1, 0.01, 7);
        var dataset = rows.Select((x, i) => new NutsDatasetSelection(x.Id, "family " + i, i == 2)).ToArray();
        var first = await Run(new { scope, recipe, dataset });
        rows[0].ExecutionConditionsSha256 = Hash("changed reference");
        await db.SaveChangesAsync();
        var second = await Run(new { scope, recipe, dataset });
        Check(first.GetProperty("DatasetSha256").GetString() != second.GetProperty("DatasetSha256").GetString() &&
            !await db.NutsNeuralRecords.AnyAsync() && !await db.CouncilLearningDecisions.AnyAsync(),
            "Provider input binding and read-only review");
        Console.WriteLine("Passed NUTS workbench registration, scope inventory, stale preview, reference-bound review and read-only checks.");
    }
}
