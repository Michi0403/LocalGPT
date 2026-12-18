using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

if (args is ["--check-results"])
{
    const string file = "public-results/council-results.json";
    PublicScores.Check(file);
    PublicScores.TestUpdates(file);
    return;
}

if (args is ["--update-calibration", var platform, var input])
{
    PublicScores.ImportCalibration("public-results/council-results.json", platform, input);
    return;
}

if (args is ["--update-results", var projection])
{
    PublicScores.Update("public-results/council-results.json", projection);
    return;
}

if (args is ["--build-examples", var destination])
{
    PublisherExamples.Build(destination);
    return;
}

if (args is ["--check-paired" or "--check-mirrors", var release, var origin])
{
    try { await new PairedReleaseCheck().VerifyAsync(release, origin, args[0] == "--check-mirrors"); }
    catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or UnauthorizedAccessException
        or OperationCanceledException or ArgumentException or JsonException or KeyNotFoundException or InvalidOperationException)
    {
        Console.Error.WriteLine(ex is InvalidDataException ? ex.Message : $"Paired site verification failed ({ex.GetType().Name}).");
        Environment.ExitCode = 1;
    }
    return;
}

// Test a local fixture on Windows without running the Unix deployment suite.
if (args is ["--check-local-training", var portText] && ushort.TryParse(portText, out var fixturePort) && fixturePort > 0)
{
    using var fixture = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    {
        BaseAddress = new Uri($"http://127.0.0.1:{fixturePort}")
    };
    await CheckTraining.Run(fixture, localFixture: true);
    Console.WriteLine("Local training downloads and model guidance passed.");
    return;
}

if (args.Length != 0 || OperatingSystem.IsWindows()) throw new ArgumentException("Run from the checkout root on Linux or macOS.");
Require(PairedReleaseCheck.MatchesMediaType("text/javascript", "text/javascript") &&
    PairedReleaseCheck.MatchesMediaType("text/javascript", "application/javascript") &&
    !PairedReleaseCheck.MatchesMediaType("text/javascript", "text/html") &&
    !PairedReleaseCheck.MatchesMediaType("text/javascript", null) &&
    !PairedReleaseCheck.MatchesMediaType("application/json", "application/javascript"),
    "Only the JavaScript assets may use the proxy's JavaScript content type.");
var temp = Directory.CreateTempSubdirectory("public-site-");
try
{
    var site = temp.CreateSubdirectory("site").FullName;
    var server = temp.CreateSubdirectory("server");
    var bin = server.CreateSubdirectory("bin").FullName;
    var incoming = server.CreateSubdirectory("incoming").FullName;
    var approved = server.CreateSubdirectory("approved").FullName;
    var current = Path.Combine(server.CreateSubdirectory("releases").FullName, "current");
    var app = Path.Combine(site, "LocalGPT.Public.dll");
    var utility = Path.Combine(bin, "LocalGPT.SiteDeployment.dll");
    foreach (var (project, output) in new[] { ("Public", site), ("SiteDeployment", bin) })
        await Run(true, "publish", $"src/LocalGPT.{project}/LocalGPT.{project}.csproj", "--no-restore", "-c", "Release", "-o", output,
            "-p:UseSharedCompilation=false", "-m:1");
    await Run(true, app, "--verify");
    await Run(true, "run", "--project", "tests/DocsFilterCase", "-c", "Release", "-p:UseSharedCompilation=false");
    PublicScores.Check(Path.Combine(site, "wwwroot", "council-results.json"));
    PublicScores.TestUpdates(Path.Combine(site, "wwwroot", "council-results.json"));
    var companion = Path.Combine(site, "publisherstudio.json");
    var publisher = JsonNode.Parse(await File.ReadAllTextAsync(companion))!.AsObject();
    byte[] otherData = [9, 8, 7];
    var otherFolder = Directory.CreateDirectory(Path.Combine(site, "publisherstudio", "downloads"));
    await File.WriteAllBytesAsync(Path.Combine(otherFolder.FullName, "fixture.zip"), otherData);
    publisher["downloads"] = JsonSerializer.SerializeToNode(new[] { new { name = "fixture.zip", label = "Publisher fixture",
        bytes = otherData.Length, sha256 = Convert.ToHexString(SHA256.HashData(otherData)), mirror = (string?)null } });
    await File.WriteAllTextAsync(companion, publisher.ToJsonString());
    var catalog = Path.Combine(site, "catalog.json");
    var content = JsonNode.Parse(await File.ReadAllTextAsync(catalog))!.AsObject();
    var downloads = Directory.CreateDirectory(Path.Combine(site, "downloads"));
    var tiny = Path.Combine(downloads.FullName, "fixture.zip");
    byte[] data = [1, 2, 3, 4, 5];
    await File.WriteAllBytesAsync(tiny, data);
    var hash = Convert.ToHexString(SHA256.HashData(data));
    async Task Catalog(string? mirror)
    {
        content["downloads"] = JsonSerializer.SerializeToNode(new[] { new { name = "fixture.zip", label = "Test download",
            bytes = data.Length, sha256 = hash, mirror } });
        await File.WriteAllTextAsync(catalog, content.ToJsonString());
    }
    await Catalog("https://github.com/Michi0403/BlazorPublisher/releases/download/v1/fixture.zip");
    await Run(false, app, "--verify");
    await Catalog("https://unapproved.invalid/fixture.zip");
    await Run(false, app, "--verify");
    await Catalog("https://github.com/Michi0403/LocalGPT/releases/download/v1/fixture.zip");
    await Run(true, app, "--verify");
    await Catalog(null);
    await File.WriteAllBytesAsync(tiny, [0, 0, 0, 0, 0]);
    await Run(false, app, "--verify");
    await File.WriteAllBytesAsync(tiny, data);
    await Run(true, app, "--verify");

    var settingsPath = Path.Combine(site, "site-settings.json");
    await File.WriteAllTextAsync(settingsPath, """{"mirrorReleases":true,"address":["A <test> & B"]}""");
    var cache = Directory.CreateDirectory(Path.Combine(site, "release-files"));
    var fixtureSource = "https://github.com/Michi0403/LocalGPT/releases/download/v1/";
    var directPath = $"/downloads/{hash}/mirror.zip/file";
    var items = content["downloads"]!.AsArray();
    var version = content["changes"]![0]!["version"]!.GetValue<string>();
    var console = ConsoleFixture.Build();
    var consoleDigest = Convert.ToHexStringLower(SHA256.HashData(console));
    var consolePath = $"/downloads/{consoleDigest}/LocalGPTInstallerConsole.exe/file";
    var setup = ConsoleFixture.Zip(console);
    var setupDigest = Convert.ToHexStringLower(SHA256.HashData(setup));
    foreach (var name in new[] { "winx64.zip", "setupwinx64.zip", "winx86.zip", "winarm64.zip", "setupwinarm64.zip" })
    {
        var tag = name == "setupwinarm64.zip" ? "0.0.0" : version;
        var payload = name == "setupwinx64.zip" ? setup : data;
        var digest = name == "setupwinx64.zip" ? setupDigest : hash;
        items.Add(new { name, label = name, bytes = payload.Length, sha256 = digest,
            mirror = $"https://github.com/Michi0403/LocalGPT/releases/download/v{tag}/{name}" });
        await File.WriteAllBytesAsync(Path.Combine(cache.FullName, $"{digest}-{name}"), payload);
    }
    foreach (var name in new[] { "mirror.zip", "corrupt.zip" })
    {
        items.Add(new { name, label = name, bytes = data.Length, sha256 = hash, mirror = fixtureSource + name });
        await File.WriteAllBytesAsync(Path.Combine(cache.FullName, $"{hash}-{name}"),
            name == "mirror.zip" ? data : new byte[data.Length]);
    }
    await File.WriteAllTextAsync(catalog, content.ToJsonString());

    using (var host = Start(app, "--urls", "http://127.0.0.1:0"))
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            string? address = null;
            while (await host.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
            {
                if (line.IndexOf("http://127.0.0.1:", StringComparison.Ordinal) is var index && index >= 0)
                { address = line[index..].Trim(); break; }
            }
            Require(address != null, "Missing loopback listener.");
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(address!) };
            var home = await client.GetStringAsync("/");
            Require(new[] { "Get LocalGPT", "dxbl-gridlayout", "/downloads/fixture.zip", "Changelog", "Project news", "/docs/", "/releases/latest" }
                .All(home.Contains), "Incomplete website.");
            Require(home.Contains("href=\"/training\""), "Missing training downloads.");
            await CheckTraining.Run(client, localFixture: true);
            var paired = await client.GetStringAsync("/publisherstudio");
            var features = await client.GetStringAsync("/features");
            var lesson = WebUtility.HtmlDecode(features);
            foreach (var featurePage in new[] { features, await client.GetStringAsync("/publisherstudio/features") })
            {
                Require(featurePage.Contains("id=\"council-gallery\"") && featurePage.Contains("src=\"/clips/council-gallery.mp4\"") &&
                    featurePage.Contains("download=\"CouncilGallery.pubstudio.json\"") &&
                    !featurePage.Contains("href=\"/examples/council-gallery/offline\"") &&
                    !featurePage.Contains("href=\"/examples/council-gallery\""), "Missing gallery or links to an absent standalone export.");
            }
            foreach (var file in new[] { "examples/council-gallery.pubstudio.json", "clips/council-gallery.jpg", "clips/council-gallery.mp4" })
                Require((await client.GetByteArrayAsync("/" + file)).SequenceEqual(File.ReadAllBytes(Path.Combine(site, "wwwroot", file))),
                    "Different gallery asset " + file);
            Require(lesson.Contains("src=\"/clips/learn-dotnet.webm\"") && lesson.Contains("src=\"/clips/learn-dotnet.mp4\""),
                "The walkthrough needs a WebM source and an MP4 fallback.");
            Require(lesson.Contains("LocalGPT 8.9.0") && lesson.Contains("src=\"/clips/companion-tour.mp4\"") &&
                lesson.Contains("id=\"companion-guide\"") && lesson.Contains("lg-sky-palette.png") &&
                lesson.Contains("lg-landing-glass.png"), "Missing the companion or Theme Fusion examples.");
            foreach (var name in new[] { "gallery/lg-companion.png", "gallery/lg-sky-palette.png",
                         "gallery/lg-landing-glass.png", "clips/companion-tour.mp4" })
            {
                using var media = await client.GetAsync("/" + name);
                Require(media.Content.Headers.ContentType?.MediaType == (name.EndsWith(".mp4") ? "video/mp4" : "image/png") &&
                    (await media.Content.ReadAsByteArrayAsync()).SequenceEqual(File.ReadAllBytes(Path.Combine(site, "wwwroot", name))),
                    "Companion media did not match the published file.");
            }
            Require(lesson.Contains("LocalGPT 8.8.3") && lesson.Contains("src=\"/clips/theme-glass.mp4\"") &&
                lesson.Contains("id=\"glass-guide\"") && lesson.Contains("lg-training-sources.jpg") && lesson.Contains("lg-mcp.jpg"),
                "Missing the 8.8.3 walkthrough or Install examples.");
            Require(lesson.Contains("LocalGPT 8.8.2") && !lesson.Contains("8.7.7 preview") &&
                lesson.Contains("Qwen3 0.6B") && lesson.Contains("unsure") &&
                lesson.Contains("IgnoreQueryFilters([\"SoftDelete\"])") && lesson.Contains("EfCoreFilterExercise.cs") &&
                lesson.Contains("Check EF Core in memory") && lesson.Contains("Open EF Core comparison") &&
                lesson.Split("data-start=\"").Skip(1).Select(part => part.Split('"')[0])
                    .SequenceEqual(new[] { "0", "3", "6", "12", "16", "20", "24", "30", "36", "42", "0", "8", "20", "36", "48", "64", "72", "84" }
                        .Concat(Enumerable.Range(0, 11).Select(i => (i * 10).ToString()))
                        .Concat(Enumerable.Range(0, 13).Select(i => (i * 10).ToString()))),
                "The walkthrough must connect source review, the two model attempts and the independent EF check.");
            Require(lesson.Contains("id=\"training-studio\"") && lesson.Contains("43 of 320") &&
                lesson.Contains("Creator’s report") && lesson.Contains("Michael Fleischer") && lesson.Contains("40×") &&
                lesson.Contains("Claude Opus 5.5") && lesson.Contains("qwen3.5:9B") && lesson.Contains("qwen3.6:27B") &&
                lesson.Contains("DeepSeek R1") && lesson.Contains("Gemma 3") && lesson.Contains("Ollama listing") &&
                lesson.Contains("VALIDATION-20261217-RX-ACORN.md"), "Training comparisons need evidence and attribution.");
            foreach (var film in new[] { "from-passage-to-project", "training-studio" })
            foreach (var (extension, type) in new[] { ("webm", "video/webm"), ("mp4", "video/mp4"), ("jpg", "image/jpeg") })
            {
                var clip = $"clips/{film}.{extension}";
                using var media = await client.GetAsync("/" + clip);
                Require(lesson.Contains("/" + clip) && media.IsSuccessStatusCode &&
                    media.Content.Headers.ContentType?.MediaType == type &&
                    (await media.Content.ReadAsByteArrayAsync()).SequenceEqual(File.ReadAllBytes(Path.Combine(site, "wwwroot", clip))),
                    "Tutorial media did not match the published file.");
            }
            foreach (var page in new[] { home, paired, features, await client.GetStringAsync("/publisherstudio/features") })
                Require(page.Contains("href=\"/impressum\""), "Missing Impressum.");
            var notice = await client.GetStringAsync("/impressum");
            Require(notice.Contains("mailto:info@legendarymichi.eu") && notice.Contains("A &lt;test&gt; &amp; B"), "Wrong legal contact.");
            for (int i = 0; i < 50 && !home.Contains(directPath); i++)
            {
                await Task.Delay(50);
                home = await client.GetStringAsync("/");
            }
            PublicScores.CheckExamples(home);
            Require(home.Contains(directPath) && home.Contains(fixtureSource + "mirror.zip") &&
                home.Contains(fixtureSource + "corrupt.zip") && !home.Contains("/corrupt.zip/file"), "Incorrect mirror or fallback.");
            using var mirrorHead = await client.SendAsync(new(HttpMethod.Head, directPath));
            Require(mirrorHead.StatusCode == HttpStatusCode.OK && mirrorHead.Content.Headers.ContentLength == data.Length &&
                mirrorHead.Headers.ETag?.Tag == $"\"{hash}\"", "Incorrect mirror metadata.");
            foreach (var name in new[] { "winx64.zip", "setupwinx64.zip" })
            {
                var payload = name == "setupwinx64.zip" ? setup : data;
                var digest = name == "setupwinx64.zip" ? setupDigest : hash;
                using var windowsResponse = await client.GetAsync($"/downloads/windows/{name}/file");
                Require(windowsResponse.StatusCode == HttpStatusCode.OK && windowsResponse.Headers.ETag?.Tag == $"\"{digest}\"" &&
                    windowsResponse.Headers.CacheControl?.NoStore == true && (await windowsResponse.Content.ReadAsByteArrayAsync()).SequenceEqual(payload),
                    "The matching Windows pair must come from verified local bytes.");
            }
            Require(home.Contains(consolePath) && home.Contains($"<code>{consoleDigest}</code>") &&
                !paired.Contains(consolePath) && (await client.GetByteArrayAsync(consolePath)).SequenceEqual(console),
                "The EXE must match the one console inside this product's verified setup archive.");
            using var consoleRange = new HttpRequestMessage(HttpMethod.Get, consolePath);
            consoleRange.Headers.Range = new(0, 1);
            using var start = await client.SendAsync(consoleRange);
            Require(start.StatusCode == HttpStatusCode.PartialContent && start.Headers.ETag?.Tag == $"\"{consoleDigest}\"" &&
                start.Content.Headers.ContentDisposition?.FileNameStar == "LocalGPTInstallerConsole.exe" &&
                (await start.Content.ReadAsByteArrayAsync()).SequenceEqual(console[..2]), "Console range or download name changed.");
            foreach (var invalidPath in new[] { "/publisherstudio" + consolePath, consolePath.Replace(consoleDigest, setupDigest),
                consolePath.Replace("LocalGPTInstallerConsole", "PublisherStudio.Setup"), consolePath.Replace(".exe", ".cmd") })
                Require((await client.GetAsync(invalidPath)).StatusCode == HttpStatusCode.NotFound, "Unexpected console route.");
            File.WriteAllBytes(Path.Combine(cache.FullName, setupDigest + "-setupwinx64.zip.console"), [0]);
            Require((await client.GetAsync(consolePath)).StatusCode == HttpStatusCode.NotFound &&
                !(await client.GetStringAsync("/")).Contains(consolePath) &&
                (await client.GetByteArrayAsync("/downloads/windows/setupwinx64.zip/file")).SequenceEqual(setup),
                "A modified console must disappear without disabling the ZIP.");
            foreach (var name in new[] { "winx86.zip", "winarm64.zip", "setupwinarm64.zip" })
                Require((await client.GetAsync($"/downloads/windows/{name}/file")).StatusCode == HttpStatusCode.ServiceUnavailable,
                    "Refuse a missing or cross-release Windows pair.");
            Require((await client.GetAsync("/downloads/windows/mirror.zip/file")).StatusCode == HttpStatusCode.NotFound,
                "The installer route must not expose other files.");
            Require((await client.GetAsync("/publisherstudio/downloads/windows/winx64.zip/file")).StatusCode == HttpStatusCode.ServiceUnavailable,
                "The installer route must not cross product boundaries.");
            using var resume = new HttpRequestMessage(HttpMethod.Get, directPath);
            resume.Headers.Range = new(2, null);
            using var partial = await client.SendAsync(resume);
            Require(partial.StatusCode == HttpStatusCode.PartialContent &&
                (await partial.Content.ReadAsByteArrayAsync()).SequenceEqual(data[2..]), "Mirror cannot resume.");
            foreach (var path in new[] { "/site-settings.json", "/publisherstudio" + directPath, $"/release-files/{hash}-mirror.zip",
                $"/downloads/{hash}/corrupt.zip/file", "/downloads/unknown/mirror.zip/file" })
                Require((await client.GetAsync(path)).StatusCode == HttpStatusCode.NotFound, path);
            foreach (var page in new[] { home, paired })
                Require(page.Contains("id=\"paw\"") && page.Contains("aria-label=\"Cat paw cursor\"") &&
                    page.Contains("id=\"effects\""), "The paw cursor must have its own control.");
            Require(paired.Contains("Get PublisherStudio") && paired.Contains("Michi0403/BlazorPublisher/releases/latest") &&
                paired.Contains("/publisherstudio/downloads/fixture.zip") && !paired.Contains("Get LocalGPT") &&
                paired.Contains("https://michi0403.github.io/BlazorPublisher/") && !home.Contains("Publisher fixture"),
                "Product content leaked across pages.");
            Require((await client.GetByteArrayAsync("/publisherstudio/downloads/fixture.zip")).SequenceEqual(otherData),
                "Same-name downloads must use the selected project.");
            foreach (var path in new[] { "/", "/publisherstudio", "/docs/", "/docs/api/index.html", "/docs/guide/getting-started.html", "/site.css", "/icon.png", "/features", "/publisherstudio/features", "/sky.css", "/docfx-stars.css", "/paw-cursor.svg", "/docfx-sky.js", "/site.js", "/results.js", "/peanut.js", "/results/latest", "/council-results.json", "/examples/photo-blog.html", "/examples/business-presentation.html" })
            {
                using var head = await client.SendAsync(new(HttpMethod.Head, path));
                Require(head.StatusCode == HttpStatusCode.OK, "HEAD " + path);
                Require((await client.GetByteArrayAsync(path)).Length > 0, "Empty resource.");
            }
            using var snapshot = await client.GetAsync("/results/latest");
            var fallback = await client.GetByteArrayAsync("/council-results.json");
            Require(snapshot.Headers.CacheControl?.NoCache == true && snapshot.Headers.ETag is not null &&
                (await snapshot.Content.ReadAsByteArrayAsync()).SequenceEqual(fallback),
                "Offline results must match the bundled public projection.");
            using var probe = new HttpRequestMessage(HttpMethod.Get, "/results/latest");
            probe.Headers.IfNoneMatch.Add(snapshot.Headers.ETag!);
            Require((await client.SendAsync(probe)).StatusCode == HttpStatusCode.NotModified, "Results ETag ignored.");
            foreach (var path in new[] { "/publisherstudio.json", "/publisherstudio-docfx.zip", "/docfx.zip", "/catalog.json", "/LocalGPT.Public.dll", "/api/ssh/profiles", "/downloads/private.txt" })
                Require((await client.GetAsync(path)).StatusCode == HttpStatusCode.NotFound, path);
            foreach (var method in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete, HttpMethod.Patch })
                foreach (var path in new[] { "/", "/results/latest", "/publisherstudio", "/publisherstudio/downloads/fixture.zip" })
                    Require((await client.SendAsync(new(method, path))).StatusCode == HttpStatusCode.MethodNotAllowed, "Write allowed.");
            using var range = new HttpRequestMessage(HttpMethod.Get, "/downloads/fixture.zip");
            range.Headers.Range = new(1, 3);
            using var response = await client.SendAsync(range);
            Require(response.StatusCode == HttpStatusCode.PartialContent &&
                (await response.Content.ReadAsByteArrayAsync()).SequenceEqual(data[1..4]), "Range mismatch.");
            Console.WriteLine("Passed public SSR, local checksum, mirror policy, DocFX, range, hidden resources and read-only HTTP.");
        }
        finally { if (!host.HasExited) { host.Kill(); await host.WaitForExitAsync(); } }
    }

    File.Delete(settingsPath);
    cache.Delete(true);
    await Catalog(null);

    async Task<string> Package()
    {
        var line = await Run(true, utility, "pack", site, incoming);
        var digest = line.Trim().Split(' ')[^1];
        Require(digest.Length == 64 && digest.All(char.IsAsciiHexDigitUpper), "Invalid package digest.");
        return digest;
    }
    async Task PermitFixture(string digest) => await File.WriteAllTextAsync(Path.Combine(approved, digest), digest);
    var original = await Package();
    await Run(false, utility, "select", original);
    Require(!Directory.Exists(current), "Selected unapproved site.");
    await PermitFixture(original);
    await Run(true, utility, "select", original);
    var firstTarget = new DirectoryInfo(current).LinkTarget!;
    Require(firstTarget.StartsWith(original + "-", StringComparison.Ordinal), "Wrong release.");
    await Run(true, Path.Combine(current, "LocalGPT.Public.dll"), "--verify");
    var invalid = Path.Combine(temp.FullName, "invalid.zip");
    foreach (var name in new[] { "../escape", "/absolute", "sub/../../escape", "wwwroot/link", "catalog.json" })
    {
        File.Copy(Path.Combine(incoming, $"site-{original}.zip"), invalid, true);
        using (var zip = ZipFile.Open(invalid, ZipArchiveMode.Update))
        {
            var entry = zip.CreateEntry(name);
            if (name.EndsWith("link", StringComparison.Ordinal)) entry.ExternalAttributes = unchecked((int)0xA1FF0000);
        }
        var digest = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(invalid)));
        File.Move(invalid, Path.Combine(incoming, $"site-{digest}.zip"));
        await PermitFixture(digest);
        await Run(false, utility, "select", digest);
        Require(new DirectoryInfo(current).LinkTarget == firstTarget, "Bad archive changed selected site.");
    }
    content["news"]![0]!["title"] = "Second release";
    await Catalog(null);
    var updated = await Package();
    await PermitFixture(updated);
    await Run(true, utility, "select", updated);
    Require(new DirectoryInfo(current).LinkTarget!.StartsWith(updated + "-", StringComparison.Ordinal), "Selection failed.");
    await Run(true, utility, "select", original);
    Require(new DirectoryInfo(current).LinkTarget!.StartsWith(original + "-", StringComparison.Ordinal), "Rollback failed.");
    var active = new DirectoryInfo(current).LinkTarget;
    await File.AppendAllTextAsync(Path.Combine(incoming, $"site-{updated}.zip"), "changed");
    await Run(false, utility, "select", updated);
    Require(new DirectoryInfo(current).LinkTarget == active, "Tampering changed selection.");
    Console.WriteLine("Passed independent approval, archive containment, link, duplicate, tamper, selection and rollback checks.");
}
finally { temp.Delete(true); }

Process Start(params string[] arguments)
{
    var info = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    foreach (var argument in arguments) info.ArgumentList.Add(argument);
    info.Environment["DOTNET_USE_POLLING_FILE_WATCHER"] = "1";
    info.Environment["DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE"] = "false";
    info.Environment["PublicSite__MirrorHosts"] = "";
    info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
    info.Environment["DOTNET_ENVIRONMENT"] = "Production";
    return Process.Start(info) ?? throw new InvalidOperationException();
}

async Task<string> Run(bool success, params string[] arguments)
{
    using var process = Start(arguments);
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    var text = await output;
    Require(success == (process.ExitCode == 0), $"Unexpected result for {Path.GetFileName(arguments[0])}. {text} {await error}");
    return text;
}

static void Require(bool good, string why) { if (!good) throw new InvalidDataException(why); }
