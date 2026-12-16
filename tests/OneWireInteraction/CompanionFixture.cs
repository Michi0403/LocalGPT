using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal static class CompanionFixture
{
    internal static async Task CheckAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var companion = services.GetRequiredService<ICompanionService>();
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.CompanionExplanations.ToListAsync();
        if (rows.Count < 20 || !rows.Any(x => x.Component == "home" && x.Reaction == "welcome") ||
            !rows.Any(x => x.Component == "publisher") || rows.Count != (await companion.ReadAsync(default)).Count)
            throw new InvalidDataException("Companion seeds missing.");
        var edited = rows.Single(x => x.Component == "chat");
        edited.Message = "Custom chat introduction";
        db.CompanionExplanations.Remove(rows.Single(x => x.Component == "mcp"));
        rows.Single(x => x.Component == "approval").Message = " ";
        await db.SaveChangesAsync();
        var restarted = ActivatorUtilities.CreateInstance<DatabaseInitializationService>(services);
        await restarted.InitializeAsync();
        var answers = await companion.ReadAsync(default);
        if (await db.CompanionExplanations.CountAsync() != rows.Count ||
            answers.Single(x => x.Component == "chat").Message != edited.Message ||
            string.IsNullOrWhiteSpace(answers.Single(x => x.Component == "approval").Message) ||
            !await db.CompanionExplanations.AnyAsync(x => x.Component == "mcp"))
            throw new InvalidDataException("Companion edits, seed repair or fallback failed.");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try { await companion.ReadAsync(canceled.Token); throw new InvalidDataException("Ignored cancellation."); }
        catch (OperationCanceledException) when (canceled.IsCancellationRequested) { }
        Console.WriteLine("Passed companion startup seeds, edited text, repair, fallback and cancellation.");
    }
}
