using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using LocalGPT.Services.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

internal static class CompanionFixture
{
    private static async Task CheckWeightsAsync(ILocalAiRuntimeService runtime)
    {
        var fixture = "GGUFsynthetic-file-header"u8.ToArray();
        const string name = "fixture.gguf";
        var request = new WeightFileTransfer("fixture/repo", name, "main", new string('a', 64));
        async Task Reject(Func<Task> action)
        {
            try { await action(); }
            catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException or IOException) { return; }
            throw new InvalidDataException("A forbidden weight transfer succeeded.");
        }
        await Reject(() => runtime.UploadWeightAsync(request, false, default));
        await Reject(() => runtime.DownloadWeightAsync(request, false, default));
        await Reject(() => runtime.InspectWeightAsync("../fixture.gguf", default));
        await Reject(() => runtime.ImportWeightAsync(name, new MemoryStream(fixture), fixture.Length, false, default));
        await Reject(() => runtime.ImportWeightAsync(name, new MemoryStream(fixture), fixture.Length - 1, true, default));
        await Reject(() => runtime.ImportWeightAsync(name, new MemoryStream(new byte[24]), 24, true, default));
        var imported = await runtime.ImportWeightAsync(name, new MemoryStream(fixture), fixture.Length, true, default);
        await Reject(() => runtime.ImportWeightAsync(name, new MemoryStream(fixture), fixture.Length, true, default));
        if (imported != await runtime.InspectWeightAsync(name, default) ||
            imported.Sha256 != Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(fixture)) ||
            !runtime.GetWeightLibrary().Files.Contains(name))
            throw new InvalidDataException("The standalone GGUF file changed.");
        Console.WriteLine("Passed weight library checks for consent, containment, length, format, digest and no overwrite.");
    }

    private static void CheckLocalAdvisers(LocalAdvisorPreset adviser)
    {
        var local = new MultiModelCouncilModelCandidate("smol", "llama.cpp", "http://127.0.0.1:8080/v1",
            true, true, false, null, "openai-compatible");
        var final = new CouncilWorkflowStepDefinition { Role = "Writer", ProducesFinalAnswer = true, UseBuiltInBehavior = true };
        var team = new OrganicCouncilTeamDefinition { WorkflowSteps = [final] };
        if (adviser.TryAdd(team, local) || team.Roles.Count != 0 || !final.UseBuiltInBehavior)
            throw new InvalidDataException("A built-in pipeline was changed.");
        final.UseBuiltInBehavior = false;
        if (adviser.TryAdd(team, null) || adviser.TryAdd(team, local with { IsLocal = false }) ||
            adviser.TryAdd(team, local with { IsInstalled = false }) ||
            !adviser.TryAdd(team, local) || !adviser.TryAdd(team, local with { ModelName = "qwen" }) ||
            team.Roles.Select(r => r.Role).Distinct().Count() != 2 || team.WorkflowSteps.Count != 3 ||
            team.WorkflowSteps.Last() != final)
            throw new InvalidDataException("Adviser eligibility or ordering failed.");
        foreach (var role in team.Roles)
        {
            var step = team.WorkflowSteps.Single(s => s.Role == role.Role);
            if (role.McpServers.Mode != McpAccessMode.None || role.AssignedModelKeys.Single() != step.AssignedModelName ||
                step.ExecutionMode != "AssignedModelSingle" || step.IncludePriorTranscript || step.ProducesFinalAnswer ||
                step.CanUseOrganicFunctions || step.AutomaticFunctionPolicyMode != CouncilAutomaticFunctionPolicyMode.Disabled ||
                step.MemberFailureRecoveryMode != CouncilMemberFailureRecoveryMode.Disabled)
                throw new InvalidDataException("Adviser gained unintended permissions or fallback.");
        }
        Console.WriteLine("Passed local GGUF adviser scope, offline exclusion, assignments and pipeline preservation.");
    }

    internal static async Task CheckAsync(IServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        CheckLocalAdvisers(services.GetRequiredService<LocalAdvisorPreset>());
        await CheckWeightsAsync(services.GetRequiredService<ILocalAiRuntimeService>());
        if (services.GetRequiredService<ICompanionNotifier>() is not CompanionNotifier)
            throw new InvalidDataException("Missing companion event service.");
        var companion = services.GetRequiredService<ICompanionService>();
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        var rows = await db.CompanionExplanations.ToListAsync();
        if (rows.Count < 20 || !rows.Any(x => x.Component == "home" && x.Reaction == "welcome") ||
            !rows.Any(x => x.Component == "publisher") || rows.Count != (await companion.ReadAsync(default)).Count)
            throw new InvalidDataException("Companion seeds missing.");
        if (!rows.Any(x => x.Component == "trace-revision") || !rows.Any(x => x.Component == "trace-warning"))
            throw new InvalidDataException("Projector guidance was not seeded.");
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
            "BenchmarkCompleted/Automatic", "MeetingCompleted/Automatic", "MeetingAttention/Automatic", "Scratch/Furious"]))
            throw new InvalidDataException("Unexpected companion cues.");
        var occurrence = Guid.NewGuid();
        var other = Guid.NewGuid();
        var chat = Guid.NewGuid();
        var run = Guid.NewGuid();
        var entry = new ActivityEntry(new ScheduledCouncilActivity { Id = occurrence },
            new CouncilActivityPlan { Kind = ScheduledActivityKind.Council }, new ScheduledOutcome("private", chat, run));
        var report = entry with { Plan = entry.Plan with { Kind = ScheduledActivityKind.Benchmark } };
        if (entry.CouncilSessionId != run || report.CouncilSessionId != null ||
            (report with { Plan = report.Plan with { CouncilReview = true } }).CouncilSessionId != run)
            throw new InvalidDataException("A benchmark and a Council archive were confused.");
        await notifier.ShowMeetingAsync(other, null, null, true);
        await notifier.ShowMeetingAsync(occurrence, chat, entry.CouncilSessionId, false);
        try { await notifier.ShowMeetingAsync(Guid.Empty, chat, run, false); throw new InvalidDataException("Empty event accepted."); }
        catch (ArgumentException) { }
        try { await notifier.ShowMeetingAsync(other, null, null, true, canceled.Token); throw new InvalidDataException("Ignored meeting cancellation."); }
        catch (OperationCanceledException) when (canceled.IsCancellationRequested) { }
        if (!browser.Meetings.SequenceEqual([("MeetingAttention", other, (Guid?)null, (Guid?)null),
            ("MeetingCompleted", occurrence, (Guid?)chat, (Guid?)run)]))
            throw new InvalidDataException("Companion redirected the meeting result.");
        browser.Closed = true;
        await notifier.ShowMeetingAsync(occurrence, chat, run, false);
        await notifier.ShowAsync(CompanionEvent.ProviderConnected);
        Console.WriteLine("Passed companion seeds, upgrade, custom text, repair, fallback, enum dispatch, disconnect and cancellation.");
    }

    private sealed class Browser : IJSRuntime
    {
        public List<string> Cues { get; } = [];
        public List<(string, Guid, Guid?, Guid?)> Meetings { get; } = [];
        public bool Closed { get; set; }

        public ValueTask<T> InvokeAsync<T>(string identifier, object?[]? args) =>
            InvokeAsync<T>(identifier, default, args);

        public ValueTask<T> InvokeAsync<T>(string identifier, CancellationToken token, object?[]? args)
        {
            if (Closed) throw new JSDisconnectedException("Fixture closed");
            if (identifier == "localGptCompanion.meeting" &&
                args is [string meeting, Guid occurrence, Guid or null, Guid or null])
            {
                Meetings.Add((meeting, occurrence, (Guid?)args[2], (Guid?)args[3]));
                return ValueTask.FromResult(default(T)!);
            }
            if (identifier != "localGptCompanion.notify" || args is not [string cue, string anger])
                throw new InvalidDataException("Companion cue must carry only the two enum names.");
            Cues.Add($"{cue}/{anger}");
            return ValueTask.FromResult(default(T)!);
        }
    }
}
