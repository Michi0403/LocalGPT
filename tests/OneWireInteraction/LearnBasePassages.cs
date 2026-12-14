using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class LearnBasePassages
{
    private void Check(bool ok, string detail)
    {
        if (!ok) throw new InvalidDataException(detail);
    }

    private async Task RejectAsync(Func<Task> action, string detail)
    {
        try { await action(); }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException) { return; }
        throw new InvalidDataException("Expected rejection for " + detail);
    }

    public async Task RunAsync(IServiceProvider provider, string root, bool online)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        await using var db = await services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>().CreateDbContextAsync();
        var initial = await db.CouncilKnowledgeEntries.CountAsync();
        var directory = Directory.CreateDirectory(Path.Combine(root, "docs")).FullName;
        var file = Path.Combine(directory, "article.md");
        var text = new string('A', 2047) + "🌌" + new string('b', 2046) + "\r\nmiddle MapGet MapPost\n"
            + string.Concat(Enumerable.Repeat("## section\r\nmiddle paragraph\n", 210)) + "last marker\n";
        await File.WriteAllTextAsync(file, text, new UTF8Encoding(true));
        await File.WriteAllTextAsync(Path.Combine(directory, "excluded.md"), "excluded");
        await File.WriteAllTextAsync(Path.Combine(directory, "ignored.cs"), "ignored");
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(Path.Combine(directory, "loop"), directory);
            File.CreateSymbolicLink(Path.Combine(directory, "linked.md"), file);
        }
        var knowledge = services.GetRequiredService<ICouncilKnowledgeService>();
        var importer = services.GetRequiredService<ILearnBaseKnowledgeImporterService>();
        var request = new LearnBaseImportRequest { RootPath = directory, FileExtensions = [".md"],
            FileExcludeRegex = "excluded", ImportPassages = true, SaveToKnowledge = false };
        var inspected = await importer.ImportAsync(request);
        Check(inspected.PassageFileCount == 1 && inspected.PassageCount > 3 && await db.CouncilKnowledgeEntries.CountAsync() == initial,
            "Preview, selection and symlink protection");
        request.SaveToKnowledge = true;
        var first = await importer.ImportAsync(request);
        var again = await importer.ImportAsync(request);
        Check(first.SavedKnowledgeCount == inspected.PassageCount && again.SavedKnowledgeCount == 0 &&
            again.ExistingPassageCount == inspected.PassageCount, "Stable replay");
        var entries = await db.CouncilKnowledgeEntries.AsNoTracking().Where(x => x.Scope == "LearnBase passage").OrderBy(x => x.Topic).ToListAsync();
        Check(entries.Count == first.SavedKnowledgeCount && entries.All(x => !x.IsUserApproved &&
            knowledge.InspectTrainingRevision(x, DateTime.UtcNow).ContentSha256 == null), "Unverified passages cannot train");
        var bytes = await File.ReadAllBytesAsync(file);
        Check(Encoding.UTF8.GetBytes(string.Concat(entries.Select(x => x.Content))).SequenceEqual(bytes) &&
            entries.All(x => x.SourceHash == Convert.ToHexString(SHA256.HashData(bytes))), "Exact UTF-8 round trip");
        var original = entries[0].Content;
        entries[0].Content = "edited by reader";
        await knowledge.SaveEntryAsync(entries[0]);
        await RejectAsync(() => importer.ImportAsync(request), "falling back over an edit");
        Check((await knowledge.GetEntryAsync(entries[0].Id))!.Content == entries[0].Content, "Manual edit preserved");
        entries[0].Content = original;
        await knowledge.SaveEntryAsync(entries[0]);
        await File.WriteAllBytesAsync(Path.Combine(directory, "binary.md"), [1,0,2]);
        await RejectAsync(() => importer.ImportAsync(request), "binary text");
        Console.WriteLine($"Passed full-content preview, exact Unicode replay, exclusions, links, edit, binary and trust checks ({entries.Count} passages).");

        await CheckLearningAsync(services, db, entries);
        await CheckReviewPagesAsync(services, db);
        await CheckWorkbenchAsync(services, db);
        if (!online) return;
        var destination = Directory.CreateDirectory(Path.Combine(root, "configured-learnbase")).FullName;
        var presets = await db.SystemVariables.SingleAsync(x => x.Name == "LearnBasePresetsJson");
        presets.ValueString = JsonSerializer.Serialize(new[] { new LearnBasePreset("Training fixture", destination, "Fixture", 3) });
        await db.SaveChangesAsync();
        services.GetRequiredService<ILocalGptRuntimePolicyDataService>().Reload();
        var functions = services.GetServices<IDxAiFunctionHandler>().ToDictionary(h => h.Descriptor.Name);
        var inspect = functions["localgpt.knowledge.remote.inspect"];
        var save = functions["localgpt.knowledge.remote.import"];
        Check(inspect.Descriptor is { IsReadOnly: true, SupportsAutomaticInvocation: true } &&
            save.Descriptor is { IsReadOnly: false, RequiresHumanConfirmation: true }, "Descriptor gates");
        var remote = services.GetRequiredService<IRemoteKnowledgeImportService>();
        foreach (var url in new[] {
            "https://raw.githubusercontent.com/dotnet/docs/main/docs/core/whats-new/dotnet-10/overview.md",
            "https://raw.githubusercontent.com/dotnet/AspNetCore.Docs/main/aspnetcore/release-notes/aspnetcore-10.0.md" })
        {
            object Options(string? reviewedSelectionSha256 = null) => new
            {
                sourceUrl = url, sourceKind = "GitHub", importPassages = true, learnBasePreset = "Training fixture",
                roleKeys = new[] { "Code Analyst" }, topics = new[] { ".NET 10" }, maxFiles = 1, reviewedSelectionSha256
            };
            var args = Options();
            var preview = await inspect.InvokeAsync(new() { Parameters = JsonSerializer.SerializeToElement(args) });
            if (preview.Value is not RemoteKnowledgeImportResult review || review.Files.Count != 1 || review.SelectionSha256 == null)
                throw new InvalidDataException("GitHub inspection failed or did not return one reviewed selection.");
            Check(review.LearnBaseResult?.RootPath == Path.Combine(destination, "ReviewedSources", review.SelectionSha256) &&
                review.Files[0].PassageCount > 0 && !Directory.EnumerateFileSystemEntries(destination).Any(x =>
                Directory.Exists(Path.Combine(x, review.SelectionSha256))), "Preview changed the configured folder");
            var input = new RemoteKnowledgeImportRequest { SourceUrl = url, SourceKind = "GitHub", ImportPassages = true,
                LearnBasePreset = "Training fixture", MaxFiles = 1, RoleKeys = ["Code Analyst"], Topics = [".NET 10"],
                ReviewedSelectionSha256 = review.SelectionSha256 };
            await RejectAsync(() => remote.ImportAsync(input), "missing confirmation");
            // Synthetic user decision in the disposable profile only. No runtime registry or operator policy is altered.
            input.UserConfirmed = true;
            input.ReviewedSelectionSha256 = new string('0',64);
            await RejectAsync(() => remote.ImportAsync(input), "stale preview");
            // The public page has a new retrieval timestamp after the operator has read the preview.
            await Task.Delay(TimeSpan.FromSeconds(1.1));
            var submitted = await save.InvokeAsync(new()
            {
                UserConfirmed = true, Parameters = JsonSerializer.SerializeToElement(Options(review.SelectionSha256))
            });
            if (!submitted.Succeeded || submitted.Value is not RemoteKnowledgeImportResult saved)
                throw new InvalidDataException("The confirmed import function did not retain the reviewed source.");
            var receipt = saved.Files.Single();
            var folder = saved.LearnBaseResult!.RootPath;
            Check(folder.StartsWith(destination + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
                saved.ImportedKnowledgeCount == receipt.PassageCount && receipt.Imported, "Real reviewed file and destination");
            var raw = await File.ReadAllBytesAsync(Path.Combine(folder, receipt.RelativePath));
            var rows = await db.CouncilKnowledgeEntries.AsNoTracking().Where(x => x.Source == url && x.Scope == "LearnBase passage")
                .OrderBy(x => x.Topic).ToListAsync();
            Check(rows.Count == receipt.PassageCount && rows.All(x => x.Tags.Contains("Code Analyst") && !x.IsUserApproved) &&
                raw.SequenceEqual(Encoding.UTF8.GetBytes(string.Concat(rows.Select(x => x.Content)))) &&
                Convert.ToHexString(SHA256.HashData(raw)) == review.Files.Single().Sha256, "Raw document byte identity");
            Console.WriteLine($"Verified raw GitHub file {raw.Length} bytes, {rows.Count} passages, SHA-256 {receipt.Sha256}.");
        }
    }
}
