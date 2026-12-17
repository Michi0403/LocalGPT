using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace LocalGPT.Validation.Neural;

/// <summary>Fixture roles and source commits. Native mode exercises the real issuer on one complete block.</summary>
internal sealed class GuestStrategyFixture(string storage, Func<NutsNeuralPolicyService> reopen, bool native)
{
    internal const string Miss = "print(sum([9, -4, 8, 3]))";
    private const string Hit = "print(sum([9, 8, 3]))";
    private const string StillWrong = "print(sum([9, 8]))";

    private string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    internal async Task RunBlockMember(Guid run, Guid? project, string task, string strategy, ProviderModelReference route)
    {
        IPlatformRuntimeService platform = OperatingSystem.IsWindows()
            ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
        var constructor = typeof(SessionSandboxExecutionService).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.GetParameters().Length == 5);
        SessionSandboxExecutionService Host() => (SessionSandboxExecutionService)constructor.Invoke(
            [new ISessionSandboxExecutionProvider[] { new HyperlightUnikraftSessionSandboxProvider(platform) },
                NullLogger<SessionSandboxExecutionService>.Instance, platform, reopen(), storage]);

        async Task<SessionSandboxRunSnapshot> Execute(SessionSandboxRunRequest request)
        {
            using var host = Host();
            var current = host.Start(request);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(145));
            while (!current.CompletedUtc.HasValue)
            {
                await Task.Delay(50, deadline.Token);
                current = host.ListRuns(run).Single(x => x.RunId == current.RunId);
            }
            await host.StopAsync(deadline.Token);
            return current;
        }

        Require(native, "Native mode required for this block.");
        var first = new SessionSandboxRunRequest(run, run, project, "hyperlight-python", Miss, UserConfirmed: true)
            { ExpectedStandardOutput = "20" };
        var original = await Execute(first);
        Require(original.OutputMatchesExpected == false, "Expected the original guest mismatch.");
        if (strategy == "Ordinary") return;
        var author = new MultiModelCouncilModelCandidate(route.ModelName, route.ProviderName, route.Endpoint, true, true,
            false, null) { RevisionDigest = route.RevisionDigest };
        Require(author.SelectionKey == route.SelectionKey, "The preview author differs from the original Council selection.");
        var revision = strategy == "Learned" ? Hit : StillWrong;
        var council = DispatchProxy.Create<IMultiModelCouncilService, GuestAuthorFixture>();
        var fake = (GuestAuthorFixture)(object)council;
        fake.Answer = revision;
        fake.Author = author;
        GuestRevisionService.Draft draft;
        using (var host = Host())
        {
            var service = new GuestRevisionService(host, council, reopen());
            Task<GuestRevisionService.Draft> Propose(string instruction, MultiModelCouncilModelCandidate actor) =>
                service.ProposeAsync(original.RunId, run, run, project, first.LanguageKey, Miss, instruction, actor, CancellationToken.None);
            async Task Reject(string instruction, MultiModelCouncilModelCandidate actor)
            {
                try { await Propose(instruction, actor); }
                catch (InvalidOperationException) { return; }
                throw new InvalidOperationException("The trial accepted a changed task, wrong author or second preview.");
            }
            await Reject(task + " unrelated", author);
            await Reject(task, author with { RevisionDigest = "other" });
            draft = await Propose(task, author);
            await Reject(task, author);
            Require(fake.Calls == 1 && draft.Evidence.RevisedSourceSha256 == Hash(draft.Source),
                "A rejected proposal called the author or changed its source.");
        }
        var reviewed = draft.Attribute(first with { Source = draft.Source, ExpectedStandardOutput = null, RepairOfRunId = original.RunId });
        var result = await Execute(reviewed);
        Require(result.ReviewedRevision == draft.Evidence && result.GuestExecution?.Previous?.Attempt.Id == original.RunId &&
            result.OutputMatchesExpected == (strategy == "Learned"), "Unexpected native revision attribution or result.");
    }
}

public class GuestAuthorFixture : DispatchProxy
{
    internal string Answer { get; set; } = "";
    internal MultiModelCouncilModelCandidate Author { get; set; } = null!;
    internal int Calls { get; private set; }

    protected override object Invoke(MethodInfo? method, object?[]? args)
    {
        if (method?.Name != nameof(IMultiModelCouncilService.DraftGuestSourceAsync) || args?[1] is not MultiModelCouncilModelCandidate author ||
            author != Author || args[2] is not string prompt || JsonDocument.Parse(prompt).RootElement.EnumerateObject().Count() != 4)
            throw new InvalidOperationException("Unexpected author transport.");
        Calls++;
        var step = new MultiModelCouncilStep
        {
            ModelName = Author.SelectionKey, ProviderName = Author.Provider, ProviderEndpoint = Author.Endpoint,
            ProviderModelName = Author.ModelName, VisibleContent = "```python\n" + Answer + "\n```"
        };
        typeof(MultiModelCouncilStep).GetProperty("ExecutionRoute", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(step, new NutsRouteRevision(Author.SelectionKey, Author.RevisionDigest));
        return Task.FromResult<MultiModelCouncilStep?>(step);
    }
}
