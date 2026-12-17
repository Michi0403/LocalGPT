using LocalGPT.Services.Benchmarking;
namespace LocalGPT.Validation;

using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.Extensions.Logging.Abstractions;

internal sealed class GuestQualification
{
    public async Task RunAsync(string directory)
    {
        var session = Guid.NewGuid();
        var storage = Path.Combine(directory, "sandbox-runs-" + session.ToString("N"));
        if (OperatingSystem.IsWindows())
        {
            // Exercise profile paths that CreateProcessW rejects as a child working directory.
            while (storage.Length < 260)
                storage = Path.Combine(storage, "nested-qualification-profile");
        }
        IPlatformRuntimeService platform = OperatingSystem.IsWindows() ? new WindowsPlatformRuntimeService() : new UnixPlatformRuntimeService();
        ISessionSandboxExecutionProvider[] providers = [new HyperlightUnikraftSessionSandboxProvider(platform)];
        var constructor = typeof(SessionSandboxExecutionService).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.GetParameters().Length == 5);
        SessionSandboxExecutionService Open() => (SessionSandboxExecutionService)constructor.Invoke(
            [providers, NullLogger<SessionSandboxExecutionService>.Instance, platform, null, storage]);
        var receipts = new List<SessionSandboxRunSnapshot>();
        using (var service = Open())
        {
            foreach (var (language, file) in new[]
            {
                ("csharp", "model.cs"), ("csharp", "wrong.cs"), ("python", "model-positive.py"),
                ("python", "incorrect.py"), ("python", "repaired.py"), ("node", "emitted/model.js"), ("node", "emitted/wrong.js"),
                ("java", "model.java"), ("java", "wrong.java"), ("java", "repaired.java"),
                ("php", "model.php"), ("php", "wrong.php"), ("php", "repaired.php")
            })
            {
                var source = await File.ReadAllTextAsync(Path.Combine(directory, file));
                var started = service.Start(new(session, null, null, "hyperlight-" + language, source, UserConfirmed: true)
                    { ExpectedStandardOutput = "15" });
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(135));
                var observed = started;
                while (observed.CompletedUtc is null)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
                    observed = service.ListRuns(session).Single(item => item.RunId == started.RunId);
                }
                if (observed.SourceSha256 != Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source))) ||
                    !string.Equals(observed.ExpectedOutputSha256, Convert.ToHexString(SHA256.HashData("15"u8)), StringComparison.Ordinal))
                    throw new InvalidDataException("Guest source or frozen output digest mismatch.");
                if ((file.Contains("wrong", StringComparison.Ordinal) || file == "incorrect.py") && observed.OutputMatchesExpected != false)
                    throw new InvalidDataException("A deliberately wrong arithmetic program lacked a negative measured verdict.");
                receipts.Add(observed);
                Console.WriteLine($"{file} {observed.RunId} {observed.Status} exit {observed.ExitCode} " +
                    $"stdout verdict {observed.OutputMatchesExpected?.ToString() ?? "unmeasured"} digest {observed.ObservedOutputSha256 ?? "none"}");
            }
        }
        using var reopened = Open();
        var retained = reopened.ListRuns(session);
        if (retained.Count != receipts.Count || receipts.Any(original => retained.Single(item => item.RunId == original.RunId) != original))
            throw new InvalidDataException("A measured guest receipt changed after rejoining from persistent storage.");
        Console.WriteLine($"Reopened {retained.Count} exact persisted sandbox receipts for session {session}.");
    }
}
