using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Council;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

internal static class MeetingHistoryFixture
{
    // Only the disposable companion profile is eligible. Nothing here enters the dispatcher.
    internal static async Task CheckAsync(IServiceProvider services, string profile)
    {
        var artifacts = services.GetRequiredService<ICouncilArtifactService>();
        var reports = services.GetRequiredService<ScheduledReports>();
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        foreach (var path in new[] { artifacts.ArtifactRoot, reports.Root, db.Database.GetDbConnection().DataSource })
        {
            var relative = Path.GetRelativePath(profile, path);
            if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar))
                throw new InvalidOperationException("The meeting fixture requires a disposable profile.");
        }

        var occurrence = Guid.NewGuid();
        var chat = Guid.NewGuid();
        var now = DateTime.UtcNow;
        const string question = "Which folder contains the calendar sample?";
        const string answer = "Orchard folder 742 is the scheduled sample.";
        var memory = services.GetRequiredService<IChatMemoryService>();
        var catalog = services.GetRequiredService<LocalGptCatalogService>();
        var saved = await memory.SaveConversationAsync(catalog.CouncilSessionName,
            [new(ChatRole.User, question, []), new(ChatRole.Assistant, $"<!-- localgpt-live-council:{occurrence:N} -->\n{answer}", [])],
            chat, default);
        if (saved != chat) throw new InvalidDataException("The sample chat was not saved.");
        var spool = services.GetRequiredService<ICouncilSpoolerService>();
        var council = new MultiModelCouncilResult
        {
            RunId = occurrence, ChatRunId = occurrence, MemoryConversationId = chat, Prompt = question,
            FinalAnswer = answer, ModelNames = ["fixture"], StartedAtUtc = now.AddSeconds(-1), CompletedAtUtc = now
        };
        spool.Begin(council);
        spool.Complete(council);
        var plan = new CouncilActivityPlan
        {
            Kind = ScheduledActivityKind.Council, Title = "Offline meeting history check",
            Start = now, Zone = "UTC", OutputFolder = "MeetingCheck"
        };
        Directory.CreateDirectory(artifacts.ArtifactRoot);
        var leaf = $"sample-{occurrence:N}.cs";
        await using (var file = new FileStream(Path.Combine(artifacts.ArtifactRoot, leaf), FileMode.CreateNew, FileAccess.Write))
            await file.WriteAsync(Encoding.UTF8.GetBytes("// Offline calendar sample 742\n"));
        var directory = reports.Resolve(plan.OutputFolder, true);
        var report = $"{occurrence:N}.json";
        var data = Encoding.UTF8.GetBytes("{\"sample\":742}");
        await using (var file = new FileStream(Path.Combine(directory, report), FileMode.CreateNew, FileAccess.Write))
            await file.WriteAsync(data);
        var available = new ScheduledFile(leaf, "/__artifacts/council/" + leaf);
        var removed = new ScheduledFile("removed.zip", $"/__artifacts/council/removed-{occurrence:N}.zip");
        var missing = new ScheduledFile($"{occurrence:N}.xlsx", "", new string('0',64));
        var verified = new ScheduledFile(report, "", Convert.ToHexString(SHA256.HashData(data)));
        var result = new ScheduledOutcome(answer, chat, occurrence, [removed, missing, available, verified]);
        db.ScheduledCouncilActivities.Add(new()
        {
            Id = occurrence, SeriesId = occurrence, Title = plan.Title, Version = Guid.NewGuid(),
            DueUtc = now, StartedUtc = now, EndedUtc = now, Phase = ActivityPhase.Completed,
            PlanJson = JsonSerializer.Serialize(plan), ResultJson = JsonSerializer.Serialize(result)
        });
        await db.SaveChangesAsync();

        var schedule = services.GetRequiredService<ICouncilActivityScheduler>();
        var entry = (await schedule.ListAsync(false, default)).Single(x => x.Item.Id == occurrence);
        if (entry.CouncilSessionId != occurrence || entry.Result?.Conversation != chat ||
            spool.GetSnapshot(occurrence)?.FinalAnswer != answer || !reports.CouncilFileAvailable(available) ||
            reports.CouncilFileAvailable(removed) || reports.CouncilFileAvailable(verified) ||
            !(await reports.VerifiedAsync(entry, verified, default)).SequenceEqual(data))
            throw new InvalidDataException("Scheduled chat, archive or download did not match.");
        Console.WriteLine("Passed offline meeting, saved chat, Council archive and file availability checks.");
    }
}
