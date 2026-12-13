using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

internal sealed class CouncilGuestRevision
{
    private const string Source = "values = [9, -4, 8, 3]\nprint(sum(values))\n";
    private const string Revision = "values = [9, -4, 8, 3]\nprint(sum(v for v in values if v > 0))\n";
    private const string TaskText = "Print the sum of the positive entries in this list.";
    private readonly MultiModelCouncilModelCandidate author = new("Synthetic", "Guest fixture", "http://localhost:33333",
        true, true, false, null, "openai-compatible") { RevisionDigest = "fixture-v1" };
    private string reply = "```python\n" + Revision + "```";
    private int sends;

    public async Task VerifyAsync(IServiceProvider root, bool replay)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var sandbox = services.GetRequiredService<ISessionSandboxExecutionService>();
        var guest = services.GetRequiredService<GuestRevisionService>();
        if (replay)
        {
            var receipts = sandbox.ListRuns();
            var original = receipts.Single(r => r.Outcome == SessionSandboxOutcomeKind.OutputMismatch);
            var revision = receipts.Single(r => r.Outcome == SessionSandboxOutcomeKind.Verified);
            Check(receipts.Count == 2 && original.RepairGuidance is null &&
                revision.ReviewedRevision is { } proof && proof.OriginalRunId == original.RunId &&
                proof.RevisedSourceSha256 == Hash(Revision) && proof.TaskSha256 == Hash(TaskText) &&
                proof.RouteSha256 == Hash(author.SelectionKey) && proof.ModelRevisionSha256 == Hash(author.RevisionDigest) &&
                revision.GuestExecution?.Previous?.Attempt.Id == original.RunId, "restart attribution");
            Console.WriteLine("Passed cold Council source attribution, original attempt link and exhaustion.");
            return;
        }
        Check(sandbox.ListRuns().Count == 0, "guest profile must be new");
        var session = Guid.NewGuid();
        var project = Guid.NewGuid();
        var request = new SessionSandboxRunRequest(session, session, project, "hyperlight-python", Source, UserConfirmed: true)
            { ExpectedStandardOutput = "20" };
        var failed = await FinishAsync(sandbox, sandbox.Start(request));
        Check(failed.Outcome == SessionSandboxOutcomeKind.OutputMismatch && failed.RepairGuidance is not null,
            "expected measured guest mismatch");

        // Use the ordinary Council participant, replacing only the model transport. Never contact an installed provider.
        var client = GuestTransport.For<IChatClient>((method, args) => method.Name switch
        {
            "GetStreamingResponseAsync" => StreamAsync(((IEnumerable<ChatMessage>)args[0]!).ToArray(), failed),
            "Dispose" => null,
            _ => throw new InvalidOperationException(method.Name)
        });
        var providers = GuestTransport.For<IProviderModelRuntimeService>((method, args) => method.Name switch
        {
            "ResolveAsync" => Task.FromResult(author.ToReference()),
            "CreateChatClient" when args[5] is false && args[7] is IReadOnlyCollection<string> { Count: 0 } &&
                args[9] is null => client,
            _ => throw new InvalidOperationException("Unexpected provider operation or context " + method.Name)
        });
        var council = ActivatorUtilities.CreateInstance<MultiModelCouncilService>(services, providers);
        guest = new GuestRevisionService(sandbox, council);
        Task<GuestRevisionService.Draft> Propose(string code = Source, Guid? other = null,
            MultiModelCouncilModelCandidate? model = null, CancellationToken token = default) =>
            guest.ProposeAsync(failed.RunId, session, session, other ?? project, request.LanguageKey, code, TaskText, model ?? author, token);
        await RejectAsync(() => Propose(code: Revision));
        await RejectAsync(() => Propose(other: Guid.NewGuid()));
        await RejectAsync(() => Propose(model: author with { RevisionDigest = "stale" }));
        try { await Propose(token: new CancellationToken(true)); throw new InvalidDataException("ignored cancellation"); }
        catch (OperationCanceledException) { }
        Check(sends == 0, "changed source, scope, revision or cancellation contacted a provider");
        var correct = reply.Replace("```python", "```py", StringComparison.Ordinal);
        foreach (var invalid in new[] { "explanation", "```python\n" + Source + "```", correct + "\n" + correct,
            "```csharp\n" + Revision + "```" })
        {
            reply = invalid;
            await RejectAsync(() => Propose());
        }
        reply = correct;
        var draft = await Propose();
        Check(sends == 5 && draft.Source == Revision && sandbox.ListRuns().Count == 1, "review did not remain separate");
        var edited = request with { Source = draft.Source + " ", RepairOfRunId = failed.RunId, ExpectedStandardOutput = null };
        Check(ReferenceEquals(edited, draft.Attribute(edited)), "manual edit retained draft attribution");
        var unconfirmed = draft.Attribute(request with { Source = draft.Source, UserConfirmed = false,
            RepairOfRunId = failed.RunId, ExpectedStandardOutput = null });
        RejectStart(sandbox, unconfirmed);
        RejectStart(sandbox, unconfirmed with { Source = Source + " ", UserConfirmed = true });
        RejectStart(sandbox, unconfirmed with { ExpectedStandardOutput = "16", UserConfirmed = true });
        var revised = await FinishAsync(sandbox, sandbox.Start(unconfirmed with { UserConfirmed = true }));
        Check(revised.ReviewedRevision == draft.Evidence && revised.Outcome == SessionSandboxOutcomeKind.Verified &&
            revised.SourceSha256 == Hash(Revision) && revised.ExpectedOutputSha256 == failed.ExpectedOutputSha256 &&
            revised.RuntimeIdentity == failed.RuntimeIdentity && revised.GuestExecution?.Previous?.Attempt.Id == failed.RunId,
            "original check, author and revised bytes");
        await RejectAsync(() => Propose());
        Check(sends == 5 && sandbox.ListRuns().Count == 2, "exhausted check issued another draft");
        Console.WriteLine($"Passed Council fixture {draft.Evidence.CouncilRunId:D}, native mismatch {failed.RunId:D}, verified revision {revised.RunId:D}.");
    }

    private async IAsyncEnumerable<ChatResponseUpdate> StreamAsync(ChatMessage[] messages, SessionSandboxRunSnapshot failed)
    {
        sends++;
        var prompt = messages.Single(m => m.Role == ChatRole.User).Text;
        using var json = JsonDocument.Parse(prompt);
        var data = json.RootElement;
        Check(data.EnumerateObject().Count() == 4 && data.GetProperty("task").GetString() == TaskText &&
            data.GetProperty("failedSource").GetString() == Source && data.GetProperty("runtime").GetString() == failed.Runtime &&
            !prompt.Contains("20") && !prompt.Contains("16") && !messages.Any(m =>
                m.Text.Contains(failed.ExpectedOutputSha256!) || m.Text.Contains(failed.ObservedOutputSha256!)),
            "author context disclosed an oracle, observed stdout or other data");
        await Task.Yield();
        yield return new ChatResponseUpdate(ChatRole.Assistant, reply);
    }

    private async Task<SessionSandboxRunSnapshot> FinishAsync(ISessionSandboxExecutionService service, SessionSandboxRunSnapshot run)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(140));
        while (run.CompletedUtc is null)
        {
            await Task.Delay(50, deadline.Token);
            run = service.ListRuns(run.SessionId).Single(item => item.RunId == run.RunId);
        }
        return run;
    }

    private async Task RejectAsync(Func<Task<GuestRevisionService.Draft>> send)
    {
        try { await send(); }
        catch (InvalidOperationException) { return; }
        throw new InvalidDataException("Invalid proposal accepted.");
    }

    private void RejectStart(ISessionSandboxExecutionService sandbox, SessionSandboxRunRequest request)
    {
        try { sandbox.Start(request); }
        catch (InvalidOperationException) { return; }
        throw new InvalidDataException("Unconfirmed or changed run accepted.");
    }

    private string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private void Check(bool success, string reason)
    {
        if (!success) throw new InvalidDataException(reason);
    }
}

public class GuestTransport : DispatchProxy
{
    private Func<MethodInfo, object?[], object?> handler = null!;
    public static T For<T>(Func<MethodInfo, object?[], object?> handler) where T : class
    {
        var proxy = Create<T, GuestTransport>();
        ((GuestTransport)(object)proxy).handler = handler;
        return proxy;
    }
    protected override object? Invoke(MethodInfo? method, object?[]? args) => handler(method!, args ?? []);
}
