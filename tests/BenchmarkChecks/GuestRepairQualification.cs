using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed partial class GuestOutcomeQualification
{
    public async Task RunRepairAsync(string directory)
    {
        var storage = Path.Combine(directory, "guest-repair-" + Guid.NewGuid().ToString("N"));
        IPlatformRuntimeService platform = OperatingSystem.IsWindows()
            ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
        var provider = new HyperlightUnikraftSessionSandboxProvider(platform);
        var constructor = typeof(SessionSandboxExecutionService).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.GetParameters().Length == 5);
        SessionSandboxExecutionService Open(ISessionSandboxExecutionProvider? replacement = null, string? journal = null) =>
            (SessionSandboxExecutionService)constructor.Invoke(
                [new[] { replacement ?? provider }, NullLogger<SessionSandboxExecutionService>.Instance, platform, null, journal ?? storage]);

        var session = Guid.NewGuid();
        // Development task: sum positive entries. The original source includes a negative adjustment.
        const string first = "values = [9, -4, 8, 3]\nprint(sum(values))\n";
        const string revised = "values = [9, -4, 8, 3]\nprint(sum(v for v in values if v > 0))\n";
        var request = new SessionSandboxRunRequest(session, session, Guid.NewGuid(), "hyperlight-python", first,
            UserConfirmed: true) { ExpectedStandardOutput = "20" };
        SessionSandboxRunSnapshot failed;
        using (var service = Open())
        {
            failed = await WaitAsync(service, service.Start(request));
            Require(failed is { Outcome: SessionSandboxOutcomeKind.OutputMismatch, OutputMatchesExpected: false,
                RepairGuidance: not null, GuestExecution: { Previous: null, Decision.AttemptLimit: 2 } } &&
                failed.StandardOutput.TrimEnd() == "16", "the measured mismatch lacked a repair decision");
            await service.StopAsync(CancellationToken.None);
        }

        var repair = request with { Source = revised, ExpectedStandardOutput = null, RepairOfRunId = failed.RunId };
        const string action = "Run revised source against saved check";
        SessionSandboxRunSnapshot corrected;
        SessionSandboxRunSnapshot reserved;
        using (var service = Open())
        {
            Require(service.ListRuns(session).Single() == failed, "restart changed eligibility or the original receipt");
            var eligible = await GuestWorkbenchFixture.RenderAsync(service, session, request.ProjectId);
            var wrongProject = await GuestWorkbenchFixture.RenderAsync(service, session, Guid.NewGuid());
            Require(eligible.Contains(action) && !wrongProject.Contains(action), "repair action lacked project scoping");
            Require(eligible.Contains("Request draft for review") && !wrongProject.Contains("Request draft for review"),
                "Council preview lacked project scoping");
            foreach (var invalid in new[]
            {
                repair with { UserConfirmed = false }, repair with { SessionId = Guid.NewGuid() },
                repair with { ProjectId = null }, repair with { ConversationId = null },
                repair with { LanguageKey = "hyperlight-csharp" }, repair with { Source = first },
                repair with { ExpectedStandardOutput = "16" }, repair with { RepairOfRunId = Guid.NewGuid() }
            })
                Reject(service, invalid);
            Require(service.ListRuns().Count == 1, "an invalid revision consumed the one repair attempt");
            var concurrent = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
            {
                try { return service.Start(repair); }
                catch (InvalidOperationException) { return null; }
            })));
            reserved = concurrent.OfType<SessionSandboxRunSnapshot>().Single();
            corrected = await WaitAsync(service, reserved);
            var original = failed.GuestExecution!;
            var linked = corrected.GuestExecution!;
            Require(corrected is { Outcome: SessionSandboxOutcomeKind.Verified, OutputMatchesExpected: true } &&
                corrected.StandardOutput.TrimEnd() == "20" && corrected.ExpectedOutputSha256 == failed.ExpectedOutputSha256 &&
                corrected.SourceSha256 == SourceHash(revised) && failed.SourceSha256 == SourceHash(first) &&
                corrected.RuntimeIdentity == failed.RuntimeIdentity && corrected.RepairGuidance is null &&
                linked.Decision == original.Decision && linked.Attempt.DecisionId == original.Decision.Id &&
                linked.Attempt.Id == corrected.RunId && linked.Attempt.FinishedUtc == corrected.CompletedUtc &&
                linked.Attempt.State == "Verified" && linked.Previous == new GuestOutputMismatch(original.Attempt,
                    failed.SourceSha256, failed.ObservedOutputSha256!, failed.RuntimeIdentity!),
                "recovery did not preserve the checked source, verified runtime, original failure and new verdict");
            Reject(service, repair);
            Reject(service, repair with { RepairOfRunId = corrected.RunId, Source = first });
            var completed = await GuestWorkbenchFixture.RenderAsync(service, session, request.ProjectId);
            Require(!completed.Contains(action) && !completed.Contains("Request draft for review") && completed.Contains("Attempt 2 of 2") &&
                completed.Contains(failed.RunId.ToString("N")[..8]), "the workbench lost the repair link or offered another revision");
            await service.StopAsync(CancellationToken.None);
        }

        // Simulate process loss immediately after reservation, before the launch was observed.
        var lost = Path.Combine(storage, "lost");
        Directory.CreateDirectory(Path.Combine(lost, "runs"));
        var pending = reserved with
        {
            Status = "Queued", RuntimeIdentity = null, CompletedUtc = null, ExitCode = null,
            Outcome = null, OutcomeEvaluatorRevision = null, ObservedOutputSha256 = null, StandardOutput = string.Empty
        };
        foreach (var row in new[] { failed with { RepairGuidance = null }, pending })
            await File.WriteAllTextAsync(Path.Combine(lost, "runs", $"{row.RunId:N}.json"), JsonSerializer.Serialize(row));
        using (var service = Open(journal: lost))
        {
            var interrupted = service.ListRuns(session).Single(item => item.RunId == reserved.RunId);
            Require(interrupted is { Outcome: SessionSandboxOutcomeKind.Interrupted, OutputMatchesExpected: null,
                GuestExecution.Attempt.State: "Interrupted" } && interrupted.GuestExecution.Previous!.Attempt.Id == failed.RunId,
                "an interrupted repair lost its link or acquired a grade");
            Reject(service, repair);
            Require((await GuestWorkbenchFixture.RenderAsync(service, session, request.ProjectId)).Contains("without a measured result"),
                "an interrupted repair looked like a second wrong answer");
            await service.StopAsync(CancellationToken.None);
        }

        using (var service = Open())
        {
            var saved = service.ListRuns(session);
            Require(saved.Count == 2 && saved.Single(item => item.RunId == corrected.RunId) == corrected &&
                saved.Single(item => item.RunId == failed.RunId) == (failed with { RepairGuidance = null }),
                "reopening the repaired task changed the two receipts or allowed another repair");
            Reject(service, repair);
            var missed = await WaitAsync(service, service.Start(request));
            var stillWrong = await WaitAsync(service, service.Start(repair with
                { RepairOfRunId = missed.RunId, Source = "print(sum([9, 8]))\n" }));
            Require(stillWrong.OutputMatchesExpected == false && stillWrong.RepairGuidance is null,
                "a second mismatch incorrectly opened a third attempt");
            Require((await GuestWorkbenchFixture.RenderAsync(service, session, request.ProjectId)).Contains("still produced different output"),
                "the workbench hid exhaustion after a second measured failure");
            Reject(service, repair with { RepairOfRunId = stillWrong.RunId });
            var unmeasured = await WaitAsync(service, service.Start(request with { ExpectedStandardOutput = null }));
            Require(unmeasured.GuestExecution is null && unmeasured.RepairGuidance is null, "an unchecked guest received a verdict");
            Reject(service, repair with { RepairOfRunId = unmeasured.RunId });
            var changedRuntime = await WaitAsync(service, service.Start(request));
            repair = repair with { RepairOfRunId = changedRuntime.RunId };
            await service.StopAsync(CancellationToken.None);
        }
        using (var service = Open(new ChangedGuest(provider)))
        {
            var stopped = await WaitAsync(service, service.Start(repair));
            Require(stopped.Outcome == SessionSandboxOutcomeKind.PreparationFailed &&
                stopped.RuntimeIdentity is null && stopped.OutputMatchesExpected is null && stopped.RepairGuidance is null,
                "a different guest image reached launch or received a model verdict");
            Reject(service, repair);
            await service.StopAsync(CancellationToken.None);
        }
        foreach (var file in Directory.EnumerateFiles(Path.Combine(storage, "runs"), "*.json"))
        {
            var receipt = await File.ReadAllTextAsync(file);
            Require(!receipt.Contains("values =", StringComparison.Ordinal), "source leaked into a sandbox receipt");
        }
        Console.WriteLine("Passed native Hyperlight mismatch and revised source, frozen check, approval, scope, concurrency, restart, exhaustion and changed runtime.");
        Console.WriteLine("Passed compiled workbench repair visibility, original run link and attempt exhaustion.");
    }

    private static void Reject(SessionSandboxExecutionService service, SessionSandboxRunRequest request)
    {
        try { service.Start(request); }
        catch (InvalidOperationException) { return; }
        throw new InvalidDataException("A forbidden guest repair was queued.");
    }

    private static string SourceHash(string source) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));

    private sealed class ChangedGuest(ISessionSandboxExecutionProvider inner) : ISessionSandboxExecutionProvider
    {
        public string Id => inner.Id;
        public IReadOnlyList<SessionSandboxLanguage> Languages => inner.Languages;
        public ProcessStartInfo PrepareLaunch(SessionSandboxLanguage language, string source, string workspace) =>
            throw new InvalidOperationException("The identified launch path is required.");
        public (ProcessStartInfo StartInfo, SessionSandboxRuntimeIdentity? RuntimeIdentity) PrepareIdentifiedLaunch(
            SessionSandboxLanguage language, string submittedSourcePath, string workingDirectory)
        {
            var prepared = inner.PrepareIdentifiedLaunch(language, submittedSourcePath, workingDirectory);
            return (prepared.StartInfo, prepared.RuntimeIdentity! with { GuestImageSha256 = new string('A', 64) });
        }
    }
}
