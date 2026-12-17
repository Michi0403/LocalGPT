using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Hyperlight;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed partial class GuestOutcomeQualification
{
    public async Task RunAsync(string directory)
    {
        var storage = Path.Combine(directory, "guest-outcomes-" + Guid.NewGuid().ToString("N"));
        var session = Guid.NewGuid();
        IPlatformRuntimeService platform = OperatingSystem.IsWindows()
            ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
        var provider = new HyperlightUnikraftSessionSandboxProvider(platform);
        var constructor = typeof(SessionSandboxExecutionService).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.GetParameters().Length == 5);
        SessionSandboxExecutionService Open(ISessionSandboxExecutionProvider selected) =>
            (SessionSandboxExecutionService)constructor.Invoke(
                [new[] { selected }, NullLogger<SessionSandboxExecutionService>.Instance, platform, null, storage]);

        var payload = Path.Combine(AppContext.BaseDirectory, "hyperlight");
        var imageHash = DigestFile(Path.Combine(payload, "runtimes", "python.cpio"));
        var launcherHash = DigestFile(Path.Combine(payload, "bin", platform.GetNativeExecutableName("hluk")));
        var receipts = new List<SessionSandboxRunSnapshot>();
        using (var service = Open(provider))
        {
            foreach (var (source, expected, outcome, verdict) in new (string, string?, SessionSandboxOutcomeKind, bool?)[]
            {
                ("print(6 * 7)\n", "42", SessionSandboxOutcomeKind.Verified, true),
                ("print(6 * 7)\n", "43", SessionSandboxOutcomeKind.OutputMismatch, false),
                ("print(6 * 7)\n", null, SessionSandboxOutcomeKind.CompletedUnverified, null),
                ("print('a' * 70000)\n", "42", SessionSandboxOutcomeKind.OutputTruncated, null),
                ("import sys\nprint('InfrastructureFailed', file=sys.stderr)\n1 + 'a'\n", "42",
                    SessionSandboxOutcomeKind.NonzeroExitUnclassified, null)
            })
            {
                var observed = await RunAsync(service, session, source, expected);
                VerifyRuntime(observed, source);
                Require(observed.Outcome == outcome && observed.OutputMatchesExpected == verdict,
                    $"Expected {outcome} but received {observed.Outcome} with status {observed.Status} and exit {observed.ExitCode}.");
                receipts.Add(observed);
            }

            const string waitingSource = "import time\ntime.sleep(200)\n";
            var stopped = service.Start(new(session, null, null, "hyperlight-python", waitingSource, UserConfirmed: true));
            using (var runningDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(30)))
            {
                while (service.ListRuns(session).Single(item => item.RunId == stopped.RunId).Status == "Queued")
                    await Task.Delay(TimeSpan.FromMilliseconds(50), runningDeadline.Token);
            }
            Require(service.Stop(stopped.RunId), "The isolated run was not active when cancellation was requested.");
            stopped = await WaitAsync(service, stopped);
            VerifyRuntime(stopped, waitingSource);
            Require(stopped.Outcome == SessionSandboxOutcomeKind.Stopped, "Explicit cancellation needs a stopped receipt.");
            receipts.Add(stopped);

            var timedOut = await RunAsync(service, session, waitingSource, "42");
            VerifyRuntime(timedOut, waitingSource);
            Require(timedOut.Outcome == SessionSandboxOutcomeKind.TimedOut && timedOut.OutputMatchesExpected is null,
                "The production deadline must terminate the guest without a Boolean verdict.");
            receipts.Add(timedOut);
            await service.StopAsync(CancellationToken.None);
        }

        var empty = Path.Combine(directory, "missing-hyperlight");
        var unavailable = new HyperlightUnikraftSessionSandboxProvider(platform,
            new HyperlightRuntimeBundle(empty, empty, platform.GetNativeExecutableName("hluk")));
        using (var service = Open(unavailable))
        {
            var missing = await RunAsync(service, session, "print(42)\n", "42");
            Require(missing.Outcome == SessionSandboxOutcomeKind.PreparationFailed &&
                missing.RuntimeIdentity is null && missing.OutputMatchesExpected is null,
                "Missing verified files must produce preparation failure, not a guest verdict.");
            receipts.Add(missing);
            await service.StopAsync(CancellationToken.None);
        }

        var interrupted = new SessionSandboxRunSnapshot
        {
            RunId = Guid.NewGuid(), SessionId = session, ProviderId = provider.Id, LanguageKey = "hyperlight-python",
            Runtime = "python", Status = "Running", StartedUtc = DateTimeOffset.UtcNow, RuntimeIdentity = receipts[0].RuntimeIdentity
        };
        var legacy = receipts[0] with { RunId = Guid.NewGuid(), RuntimeIdentity = null, Outcome = null, OutcomeEvaluatorRevision = null, GuestExecution = null };
        foreach (var saved in new[] { interrupted, legacy })
            await File.WriteAllTextAsync(Path.Combine(storage, "runs", saved.RunId.ToString("N") + ".json"), JsonSerializer.Serialize(saved));

        using var reopened = Open(provider);
        var retained = reopened.ListRuns(session);
        Require(receipts.All(receipt => retained.Single(saved => saved.RunId == receipt.RunId) == receipt),
            "Restart changed persisted source or runtime evidence.");
        Require(retained.Single(saved => saved.RunId == legacy.RunId) == legacy,
            "Restart must preserve legacy outcomes and their existing stdout evaluator.");
        var recovered = retained.Single(saved => saved.RunId == interrupted.RunId);
        Require(recovered.Outcome == SessionSandboxOutcomeKind.Interrupted && recovered.CompletedUtc.HasValue &&
                recovered.RuntimeIdentity == interrupted.RuntimeIdentity && recovered.OutputMatchesExpected is null,
            "Restart must not attribute a completed verdict to an interrupted guest.");
        Console.WriteLine($"Passed {receipts.Count} native Hyperlight outcomes and two restart controls.");

        void VerifyRuntime(SessionSandboxRunSnapshot observed, string source)
        {
            Require(observed.SourceSha256 == Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source))) &&
                observed.OutcomeEvaluatorRevision == SessionSandboxRunSnapshot.TypedOutcomeEvaluatorRevision &&
                observed.RuntimeIdentity is { } identity && identity.GuestImageSha256 == imageHash &&
                identity.LauncherSha256 == launcherHash, "The receipt did not identify the exact executed source and verified runtime.");
        }
    }

    private static Task<SessionSandboxRunSnapshot> RunAsync(SessionSandboxExecutionService service, Guid session, string source, string? expected) =>
        WaitAsync(service, service.Start(new(session, null, null, "hyperlight-python", source, UserConfirmed: true)
            { ExpectedStandardOutput = expected }));

    private static async Task<SessionSandboxRunSnapshot> WaitAsync(SessionSandboxExecutionService service, SessionSandboxRunSnapshot receipt)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(145));
        while (receipt.CompletedUtc is null)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(50), deadline.Token);
            receipt = service.ListRuns(receipt.SessionId).Single(item => item.RunId == receipt.RunId);
        }
        Console.WriteLine($"{receipt.Outcome} exit {receipt.ExitCode} run {receipt.RunId}");
        return receipt;
    }

    private static string DigestFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void Require(bool expected, string message)
    {
        if (!expected) throw new InvalidOperationException(message);
    }
}
