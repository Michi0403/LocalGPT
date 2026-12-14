using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using LocalGPT.Helper;


if (args is ["--release-folder", var directory])
{
    // Use the real release archive names, bytes and SHA-256 entries without running an installer.
    foreach (var runtime in new[] { "winx64", "winarm64", "winx86" })
    {
        using var files = new WindowsReleaseDownloads(NullLogger.Instance, default, new Bundle(directory));
        var result = await files.AcquireAsync(ReleaseSource.Auto, runtime + ".zip", "setup" + runtime + ".zip",
            "unused", "unused", false, false, _ => throw new HttpRequestException("GitHub offline"));
        Check(File.Exists(result.App) && File.Exists(result.Setup), runtime);
        Console.WriteLine("Verified " + runtime + " pair using the release checksums.");
    }
}
else if (args.Length != 0) throw new ArgumentException("Expected --release-folder <path>.");

var defaults = CliOptions.Parse([]);
var website = CliOptions.Parse(["--release-source", "website"]);
var github = CliOptions.Parse(["--update-localgpt", "--release-source", "GitHub"]);
Check(defaults.ReleaseSource == ReleaseSource.Auto && defaults.InstallLocalGptWin && defaults.StartLocalGpt, "one click");
Check(website.ReleaseSource == ReleaseSource.Website && website.InstallLocalGptWin && website.StartLocalGpt, "source alone");
Check(github.ReleaseSource == ReleaseSource.GitHub && github.InstallLocalGptWin && !github.StartLocalGpt, "explicit update");
Check(!website.WaitOnExit && !github.WaitOnExit && !website.ForceDelete, "no new prompt or deletion");
await Reject<ArgumentException>(() => Task.FromResult(CliOptions.Parse(["--release-source", "https://example.invalid"])));
await Reject<ArgumentException>(() => Task.FromResult(CliOptions.Parse(["--release-source"])));

var folder = Directory.CreateTempSubdirectory("installer-check-");
try
{
    var local = Path.Combine(folder.FullName, "supplied.zip");
    await File.WriteAllBytesAsync(local, Zip("winx64"));
    var original = File.ReadAllBytes(local);
    foreach (string rid in new[] { "winx64", "winarm64", "winx86" })
    {
        foreach (int failedStep in new[] { -1, 0, 1 })
        {
            var handler = new Mirror();
            var requests = new List<bool>();
            string? downloaded = null;
            using (var files = Create(handler))
            {
                var result = await files.AcquireAsync(ReleaseSource.Auto, rid + ".zip", "setup" + rid + ".zip",
                    "original.zip", "original-setup.zip", false, false, setup =>
                    {
                        requests.Add(setup);
                        if (failedStep == 0) throw new HttpRequestException("offline");
                        if (failedStep == 1 && setup) throw new IOException("transfer", new HttpRequestException());
                        return Task.CompletedTask;
                    });
                Check(requests.SequenceEqual(failedStep == 0 ? [false] : new[] { false, true }), "GitHub order");
                if (failedStep == -1)
                    Check(handler.Urls.Count == 0 && result == ("original.zip", "original-setup.zip"), "unchanged GitHub path");
                else
                {
                    Check(handler.Urls.SequenceEqual(new[] { Url(rid), Url("setup" + rid) }), "both archives fail over");
                    Check(File.Exists(result.App) && File.Exists(result.Setup), "files survive through validation");
                    downloaded = result.App;
                    var root = folder.CreateSubdirectory(rid);
                    File.WriteAllText(Path.Combine(root.FullName, "RELEASE-VERSION.txt"), "10.0.0");
                    await Reject<InvalidDataException>(() =>
                    {
                        files.CheckInstalledVersion(folder.FullName, rid);
                        return Task.CompletedTask;
                    });
                }
            }
            Check(!File.Exists(downloaded), "temporary files removed");
        }
    }

    async Task Acquire(Mirror handler, ReleaseSource source, Func<bool,Task> existing, bool localApp = false,
        bool localSetup = false, CancellationToken token = default, string rid = "winx64")
    {
        using var files = Create(handler, token);
        await files.AcquireAsync(source, rid + ".zip", "setup" + rid + ".zip", local, "setup.zip",
            localApp, localSetup, existing);
    }

    var direct = new Mirror();
    await Acquire(direct, ReleaseSource.Website, _ => throw new Exception("unexpected GitHub request"));
    Check(direct.Urls.Count == 2, "website only");
    var supplied = new Mirror();
    await Acquire(supplied, ReleaseSource.Website, setup => setup ? throw new Exception("setup override") : Task.CompletedTask, true);
    Check(supplied.Urls.SequenceEqual(new[] { Url("setupwinx64") }) &&
        File.ReadAllBytes(local).SequenceEqual(original), "explicit ZIP retained");
    var none = new Mirror();
    await Acquire(none, ReleaseSource.Website, _ => Task.CompletedTask, true, true);
    await Acquire(none, ReleaseSource.Auto, _ => Task.CompletedTask, rid:"linuxx64");
    await Reject<HttpRequestException>(() => Acquire(none, ReleaseSource.Auto, _ => throw new HttpRequestException(), rid:"linuxx64"));
    await Reject<HttpRequestException>(() => Acquire(none, ReleaseSource.GitHub, _ => throw new HttpRequestException()));
    await Reject<FileNotFoundException>(() => Acquire(none, ReleaseSource.Auto, _ => throw new FileNotFoundException(), true));
    await Reject<InvalidDataException>(() => Acquire(none, ReleaseSource.Auto, _ => throw new InvalidDataException()));
    await Reject<IOException>(() => Acquire(none, ReleaseSource.Auto, _ => throw new IOException("disk")));
    using var cancellation = new CancellationTokenSource();
    await Reject<OperationCanceledException>(() => Acquire(none, ReleaseSource.Auto, _ =>
    {
        cancellation.Cancel();
        throw new OperationCanceledException(cancellation.Token);
    }, token:cancellation.Token));
    Check(none.Urls.Count == 0, "no unintended fallback");
    var timeout = new Mirror();
    await Acquire(timeout, ReleaseSource.Auto, _ => throw new TaskCanceledException("request timeout"));
    Check(timeout.Urls.Count == 2, "timeout without user cancellation");
    foreach (var error in new[] { "digest", "size", "weak", "release", "source", "tag", "badzip" })
        await Reject<InvalidDataException>(() => Acquire(new Mirror(error), ReleaseSource.Website, _ => Task.CompletedTask));
    await Reject<HttpRequestException>(() => Acquire(new Mirror("redirect"), ReleaseSource.Website, _ => Task.CompletedTask));
    Console.WriteLine("Passed LocalGPT Windows source selection, 3 architectures, pairs, cancellation, integrity and offline overrides.");
}
finally { folder.Delete(true); }

static void Check(bool ok, string detail)
{
    if (!ok) throw new InvalidOperationException(detail);
}

static async Task Reject<T>(Func<Task> run) where T : Exception
{
    try { await run(); }
    catch (T) { return; }
    throw new InvalidOperationException($"Expected {typeof(T).Name}");
}

static WindowsReleaseDownloads Create(Mirror handler, CancellationToken token = default) =>
    new(NullLogger.Instance, token, handler);

static string Url(string rid) => $"https://localgptbymichi0403.legendarymichi.eu/downloads/windows/{rid}.zip/file";
static byte[] Zip(string root) => Mirror.Archive(root, "");

sealed class Bundle(string directory) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var name = request.RequestUri!.Segments[^2].TrimEnd('/');
        if (name is not ("winx64.zip" or "winarm64.zip" or "winx86.zip" or "setupwinx64.zip" or "setupwinarm64.zip" or "setupwinx86.zip"))
            throw new InvalidOperationException("Unexpected file name.");
        var digest = File.ReadLines(Path.Combine(directory, "SHA256SUMS.txt"))
            .Single(line => line.EndsWith("  " + name, StringComparison.Ordinal))[..64];
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(File.OpenRead(Path.Combine(directory, name)))
        };
        response.Headers.ETag = new EntityTagHeaderValue("\"" + digest + "\"");
        return Task.FromResult(response);
    }
}

sealed class Mirror(string error = "") : HttpMessageHandler
{
    internal List<string> Urls { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        var url = request.RequestUri!;
        Urls.Add(url.AbsoluteUri);
        var name = Path.GetFileNameWithoutExtension(url.Segments[^2].TrimEnd('/'));
        var data = error == "badzip" ? new byte[8] : Archive(name, name.StartsWith("setup", StringComparison.Ordinal) ? error : "");
        var response = new HttpResponseMessage(error == "redirect" ? HttpStatusCode.Found : HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(data)
        };
        var sha = error == "digest" ? new string('0',64) : Convert.ToHexString(SHA256.HashData(data));
        if (error != "tag") response.Headers.ETag = new EntityTagHeaderValue("\"" + sha + "\"", error == "weak");
        if (error == "size") response.Content.Headers.ContentLength = data.Length + 1;
        return Task.FromResult(response);
    }

    internal static byte[] Archive(string root, string problem)
    {
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            using (var version = new StreamWriter(archive.CreateEntry(root + "/RELEASE-VERSION.txt").Open()))
                version.Write(problem == "release" ? "1.0.0" : "2.0.0");
            using var source = new StreamWriter(archive.CreateEntry(root + "/SOURCE-SHA256.txt").Open());
            source.Write(new string(problem == "source" ? 'B' : 'A', 64));
        }
        return output.ToArray();
    }
}
