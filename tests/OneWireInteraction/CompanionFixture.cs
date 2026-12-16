using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

internal static class CompanionFixture
{
    internal static async Task CheckAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (services.GetRequiredService<ICompanionNotifier>() is not CompanionNotifier)
            throw new InvalidDataException("Missing companion event service.");
        var companion = services.GetRequiredService<ICompanionService>();
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.CompanionExplanations.ToListAsync();
        if (rows.Count < 20 || !rows.Any(x => x.Component == "home" && x.Reaction == "welcome") ||
            !rows.Any(x => x.Component == "publisher") || rows.Count != (await companion.ReadAsync(default)).Count)
            throw new InvalidDataException("Companion seeds missing.");
        var edited = rows.Single(x => x.Component == "chat");
        edited.Message = "Custom chat introduction";
        var welcome = rows.Single(x => x is { Component: "home", Reaction: "welcome" });
        var greeting = welcome.Message;
        if (!greeting.Contains("Weaponized Taco", StringComparison.Ordinal) ||
            !rows.Any(x => x is { Component: "install", Reaction: "connected" }))
            throw new InvalidDataException("Missing companion event seeds.");
        welcome.Message = "Hi, I’m Peanut! Start in Install to connect a model. Click the LocalGPT logo for help, or turn on the paw and scratch a card to hear what it does.";
        db.CompanionExplanations.Remove(rows.Single(x => x.Component == "mcp"));
        rows.Single(x => x.Component == "approval").Message = " ";
        await db.SaveChangesAsync();
        var restarted = ActivatorUtilities.CreateInstance<DatabaseInitializationService>(services);
        await restarted.InitializeAsync();
        var answers = await companion.ReadAsync(default);
        if (await db.CompanionExplanations.CountAsync() != rows.Count ||
            answers.Single(x => x.Reaction == "welcome").Message != greeting ||
            answers.Single(x => x.Component == "chat").Message != edited.Message ||
            string.IsNullOrWhiteSpace(answers.Single(x => x.Component == "approval").Message) ||
            !await db.CompanionExplanations.AnyAsync(x => x.Component == "mcp"))
            throw new InvalidDataException("Companion edits, seed repair or fallback failed.");
        welcome.Message = "Our custom greeting";
        await db.SaveChangesAsync();
        await ActivatorUtilities.CreateInstance<DatabaseInitializationService>(services).InitializeAsync();
        if ((await companion.ReadAsync(default)).Single(x => x.Reaction == "welcome").Message != welcome.Message)
            throw new InvalidDataException("Companion upgrade replaced a custom greeting.");
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try { await companion.ReadAsync(canceled.Token); throw new InvalidDataException("Ignored cancellation."); }
        catch (OperationCanceledException) when (canceled.IsCancellationRequested) { }
        var browser = new Browser();
        var notifier = new CompanionNotifier(browser, NullLogger<CompanionNotifier>.Instance);
        foreach (var cue in Enum.GetValues<CompanionEvent>()) await notifier.ShowAsync(cue);
        try { await notifier.ShowAsync((CompanionEvent)999); throw new InvalidDataException("Allowed unknown cue."); }
        catch (ArgumentOutOfRangeException) { }
        try { await notifier.ShowAsync(CompanionEvent.Scratch, (CompanionAnger)999); throw new InvalidDataException("Allowed unknown anger."); }
        catch (ArgumentOutOfRangeException) { }
        try { await notifier.ShowAsync(CompanionEvent.Scratch, cancellationToken: canceled.Token); throw new InvalidDataException("Ignored cancellation."); }
        catch (OperationCanceledException) when (canceled.IsCancellationRequested) { }
        await notifier.ShowAsync(CompanionEvent.Scratch, CompanionAnger.Furious);
        if (!browser.Cues.SequenceEqual(["Greeting/Automatic", "ProviderConnected/Automatic", "Scratch/Automatic",
            "OllamaReady/Automatic", "ModelInstalled/Automatic", "BenchmarkTeamReady/Automatic",
            "BenchmarkCompleted/Automatic", "Scratch/Furious"]))
            throw new InvalidDataException("Unexpected companion cues.");
        browser.Closed = true;
        await notifier.ShowAsync(CompanionEvent.ProviderConnected);
        Console.WriteLine("Passed companion seeds, upgrade, custom text, repair, fallback, enum dispatch, disconnect and cancellation.");
    }

    private sealed class Browser : IJSRuntime
    {
        public List<string> Cues { get; } = [];
        public bool Closed { get; set; }

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
            InvokeAsync<T>(identifier, default, args);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken token, object?[]? args)
        {
            if (Closed) throw new JSDisconnectedException("Fixture closed");
            if (identifier != "localGptCompanion.notify" || args is not [string cue, string anger])
                throw new InvalidDataException("Companion cue must carry only the two enum names.");
            Cues.Add($"{cue}/{anger}");
            return ValueTask.FromResult(default(T)!);
        }
    }
}
