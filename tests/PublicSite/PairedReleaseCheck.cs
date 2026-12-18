using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal sealed class PairedReleaseCheck
{
    // Kestrel and the Plesk static file handler label the same JavaScript bytes differently.
    internal static bool MatchesMediaType(string expected, string? actual) =>
        string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase) ||
        (expected == "text/javascript" && string.Equals(actual, "application/javascript", StringComparison.OrdinalIgnoreCase));

    // Use fixed public paths. Do not follow redirects, forward cookies or fetch remote installer URLs.
    internal async Task VerifyAsync(string release, string origin, bool requireDirect = false)
    {
        if (!Uri.TryCreate(origin, UriKind.Absolute, out var address) ||
            !(address.Scheme == "https" || address is { Scheme: "http", IsLoopback: true }) ||
            address.UserInfo.Length != 0 || address.PathAndQuery != "/" || address.Fragment.Length != 0)
            throw new ArgumentException("Supply an HTTPS site origin or HTTP loopback with no credentials, path or query.");
        using var client = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = false, AutomaticDecompression = DecompressionMethods.All
        })
        {
            BaseAddress = address, Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 4 * 1024 * 1024
        };

        async Task<byte[]> Read(string path, string media, long? expectedBytes = null)
        {
            using var deadline = new CancellationTokenSource(client.Timeout);
            using var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (response.StatusCode != HttpStatusCode.OK || !MatchesMediaType(media, response.Content.Headers.ContentType?.MediaType))
                throw new InvalidDataException($"Incorrect response for {path} (HTTP {(int)response.StatusCode}, expected {media}).");
            // The WebM walkthrough exceeds the general page limit. Bound media by its verified local length.
            await response.Content.LoadIntoBufferAsync(expectedBytes ?? client.MaxResponseContentBufferSize, deadline.Token);
            return await response.Content.ReadAsByteArrayAsync(deadline.Token);
        }

        PublicScores.Check(Path.Combine(release, "wwwroot", "council-results.json"));
        var version = Version.Parse(System.Diagnostics.FileVersionInfo.GetVersionInfo(Path.Combine(release, "LocalGPT.Public.dll")).FileVersion!);
        if (version >= new Version(1, 5, 6))
            PublicScores.CheckLive(Path.Combine(release, "wwwroot", "council-results.json"), await Read("/results/latest", "application/json"));
        if (version >= new Version(1, 5, 5))
            await CheckTraining.Run(client);
        var notice = Encoding.UTF8.GetString(await Read("/impressum", "text/html"));
        if (!notice.Contains("<h1>Impressum</h1>") || !notice.Contains("mailto:info@legendarymichi.eu") ||
            (await client.GetAsync("/site-settings.json")).StatusCode != HttpStatusCode.NotFound)
            throw new InvalidDataException("Incorrect contact page or exposed site configuration.");
        foreach (var publisher in new[] { false, true })
        {
            var prefix = publisher ? "/publisherstudio" : "";
            var product = publisher ? "PublisherStudio" : "LocalGPT";
            var page = Encoding.UTF8.GetString(await Read(publisher ? prefix : "/", "text/html"));
            if (!publisher) PublicScores.CheckExamples(page);
            if (!page.Contains($"Get {product}") || !page.Contains("dxbl-gridlayout") ||
                !page.Contains($"href=\"{prefix}/docs/\"") || !page.Contains("articles/localgpt-and-onewire.html") ||
                !page.Contains("Project news") || !page.Contains("Changelog"))
                throw new InvalidDataException($"Missing product or guide on {product}.");
            using var catalog = JsonDocument.Parse(await File.ReadAllBytesAsync(
                Path.Combine(release, publisher ? "publisherstudio.json" : "catalog.json")));
            var current = catalog.RootElement.GetProperty("changes")[0];
            var codename = current.GetProperty("codename").GetString();
            var releaseTitle = $"{product} {current.GetProperty("version").GetString()} · {codename}";
            if (string.IsNullOrWhiteSpace(codename) || WebUtility.HtmlDecode(page).Split(releaseTitle).Length < 3 ||
                !WebUtility.HtmlDecode(page).Contains($"<strong>{codename}</strong>"))
                throw new InvalidDataException($"Missing release name in {product} downloads, news or changelog.");
            var downloads = catalog.RootElement.GetProperty("downloads");
            var gallery = Encoding.UTF8.GetString(await Read(prefix + "/features", "text/html"));
            if (new[] { page, gallery }.Any(html => !html.Contains("id=\"paw\"") || !html.Contains("id=\"effects\"")))
                throw new InvalidDataException($"Missing independent cursor controls on {product}.");
            if (!page.Contains("href=\"/impressum\"") || !gallery.Contains("href=\"/impressum\"") ||
                !page.Contains($"href=\"{prefix}/features\"") || !gallery.Contains("Feature gallery") || !gallery.Contains("<base href=\"/\"") ||
                (!publisher && !page.Contains("id=\"models\"")) ||
                (publisher && (!gallery.Contains("/examples/photo-blog.html") || !gallery.Contains("/examples/business-presentation.html"))))
                throw new InvalidDataException("Missing gallery, samples or Council grid.");
            var pictures = gallery.Split("src=\"/gallery/").Skip(1).Select(part => part.Split('"')[0]).ToArray();
            var hasGlassTour = !publisher && version >= new Version(1, 5, 7);
            if (hasGlassTour)
            {
                if (!gallery.Contains("poster=\"/gallery/lg-glass.jpg\"") || !gallery.Contains("id=\"glass-guide\""))
                    throw new InvalidDataException("Missing glass walkthrough poster or transcript.");
                pictures = [.. pictures, "lg-glass.jpg"];
            }
            var hasCompanion = !publisher && version >= new Version(1, 5, 9);
            if (hasCompanion)
            {
                if (!gallery.Contains("poster=\"/gallery/lg-companion.png\"") || !gallery.Contains("id=\"companion-guide\"") ||
                    !pictures.Contains("lg-landing-glass.png") || !pictures.Contains("lg-sky-palette.png"))
                    throw new InvalidDataException("Missing companion or theme screenshots.");
                pictures = [.. pictures, "lg-companion.png"];
            }
            if (pictures.Length != (publisher ? 16 : hasCompanion ? 27 : hasGlassTour ? 24 : 20) || pictures.Distinct().Count() != pictures.Length ||
                !gallery.Contains("id=\"together\"") || (!publisher && !gallery.Contains("id=\"benchmark\"")))
                throw new InvalidDataException("Unexpected gallery size.");
            foreach (var picture in pictures)
            {
                var png = hasCompanion && picture is "lg-companion.png" or "lg-landing-glass.png" or "lg-sky-palette.png";
                if ((!png && !System.Text.RegularExpressions.Regex.IsMatch(picture, @"\A[a-z-]+\.jpg\z")) ||
                    !(await Read("/gallery/" + picture, png ? "image/png" : "image/jpeg"))
                        .SequenceEqual(File.ReadAllBytes(Path.Combine(release, "wwwroot", "gallery", picture))))
                    throw new InvalidDataException("Different gallery screenshot.");
            }
            var clips = gallery.Split("src=\"/clips/").Skip(1).Select(part => part.Split('"')[0]).ToArray();
            var hasTrainingStudio = !publisher && version >= new Version(1, 6, 3);
            var hasGallery = version >= new Version(1, 6, 7);
            var galleryStarts = new[] { "0", "3", "6", "12", "16", "20", "24", "30", "36", "42" };
            if (hasGallery)
            {
                var html = Path.Combine(release, "downloads", "CouncilGallery.html");
                if (clips.FirstOrDefault() != "council-gallery.mp4" || !gallery.Contains("id=\"council-gallery\"") ||
                    !gallery.Contains("poster=\"/clips/council-gallery.jpg\"") ||
                    !gallery.Contains("href=\"/examples/council-gallery.pubstudio.json\"") ||
                    File.Exists(html) != gallery.Contains("href=\"/examples/council-gallery\"") ||
                    File.Exists(html) != gallery.Contains("href=\"/examples/council-gallery/offline\"") ||
                    galleryStarts.Any(s => !gallery.Contains($"aria-controls=\"gallery-film gallery-step-{s}\"")))
                    throw new InvalidDataException("Missing Council gallery chapters or project links.");
                if (!publisher)
                {
                    foreach (var (asset, type) in new[] { ("examples/council-gallery.pubstudio.json", "application/json"), ("clips/council-gallery.jpg", "image/jpeg") })
                    {
                        var local = new FileInfo(Path.Combine(release, "wwwroot", asset));
                        if (!(await Read("/" + asset, type, local.Length)).SequenceEqual(File.ReadAllBytes(local.FullName)))
                            throw new InvalidDataException("Different Council gallery asset.");
                    }
                    if (File.Exists(html))
                    {
                        using var preview = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/examples/council-gallery"));
                        if (!preview.IsSuccessStatusCode || !preview.Headers.TryGetValues("Content-Security-Policy", out var policies) ||
                            !policies.Any(p => p.Contains("sandbox allow-scripts;") && p.Contains("connect-src 'none'") && !p.Contains("allow-same-origin")) ||
                            !(await Read("/examples/council-gallery/offline", "application/octet-stream", new FileInfo(html).Length))
                                .SequenceEqual(File.ReadAllBytes(html)))
                            throw new InvalidDataException("Check the sandbox and standalone gallery export.");
                    }
                }
            }
            if (!clips.Skip(hasGallery ? 1 : 0).SequenceEqual(publisher ? ["export-site.mp4", "record-tab.mp4", "transcode.mp4"] : hasTrainingStudio ?
                ["learn-dotnet.webm", "learn-dotnet.mp4", "from-passage-to-project.webm", "from-passage-to-project.mp4",
                    "training-studio.webm", "training-studio.mp4", "companion-tour.mp4", "theme-glass.mp4"] : hasCompanion ?
                ["learn-dotnet.webm", "learn-dotnet.mp4", "companion-tour.mp4", "theme-glass.mp4"] : hasGlassTour ? ["learn-dotnet.webm", "learn-dotnet.mp4", "theme-glass.mp4"] : new[] { "learn-dotnet.webm", "learn-dotnet.mp4" }) ||
                gallery.Contains("autoplay", StringComparison.OrdinalIgnoreCase) || gallery.Split("<video controls").Length != (hasGallery ? 1 : 0) + (hasTrainingStudio ? 6 : publisher || hasCompanion ? 4 : hasGlassTour ? 3 : 2))
                throw new InvalidDataException("Unexpected walkthroughs or playback controls.");
            if (!publisher)
            {
                var starts = gallery.Split("data-start=\"").Skip(1).Select(part => part.Split('"')[0]).ToArray();
                var original = new[] { "0", "8", "20", "36", "48", "64", "72", "84" };
                var expected = hasGallery ? galleryStarts.Concat(original).ToList() : original.ToList();
                if (hasTrainingStudio)
                {
                    foreach (var (film, count) in new[] { ("from-passage-to-project", 11), ("training-studio", 13) })
                    {
                        if (!gallery.Contains($"poster=\"/clips/{film}.jpg\"") ||
                            !(await Read($"/clips/{film}.jpg", "image/jpeg")).SequenceEqual(
                                File.ReadAllBytes(Path.Combine(release, "wwwroot", "clips", film + ".jpg"))))
                            throw new InvalidDataException("Incorrect training walkthrough poster.");
                        for (var index = 0; index < count; index++)
                        {
                            var start = index * 10;
                            expected.Add(start.ToString());
                            if (!gallery.Contains($"id=\"{film}-step-{start}\"") ||
                                !gallery.Contains($"aria-controls=\"{film}-film {film}-step-{start}\""))
                                throw new InvalidDataException("Missing training walkthrough chapter or transcript.");
                        }
                    }
                }
                if (!starts.SequenceEqual(expected) ||
                    original.Any(start => !gallery.Contains($"id=\"step-{start}\"") ||
                        !gallery.Contains($"aria-controls=\"learn-film step-{start}\"")) ||
                    !gallery.Contains("Read all steps") || !gallery.Contains("CouncilKnowledgeEntries") ||
                    !WebUtility.HtmlDecode(gallery).Contains(".NET 10; C# 14; Microsoft docs") ||
                    !WebUtility.HtmlDecode(gallery).Contains("ASP.NET Core 10; Blazor; Microsoft docs"))
                    throw new InvalidDataException("Missing LocalGPT walkthrough chapters, field values or reading guide.");
            }
            foreach (var clip in clips)
            {
                var file = new FileInfo(Path.Combine(release, "wwwroot", "clips", clip));
                var media = clip.EndsWith(".webm", StringComparison.Ordinal) ? "video/webm" : "video/mp4";
                var bytes = await Read("/clips/" + clip, media, file.Length);
                if (!bytes.SequenceEqual(File.ReadAllBytes(file.FullName)))
                    throw new InvalidDataException("Different walkthrough video.");
            }
            var cards = page.Split("<article class=\"download\">").Skip(1).Select(part => part.Split("</article>")[0]).ToArray();
            if (downloads.GetArrayLength() == 0 || cards.Length != downloads.GetArrayLength())
                throw new InvalidDataException($"Unexpected download count on {product}.");
            foreach (var asset in downloads.EnumerateArray())
            {
                var link = asset.TryGetProperty("mirror", out var mirror) && mirror.ValueKind == JsonValueKind.String
                    ? mirror.GetString() : prefix + "/downloads/" + asset.GetProperty("name").GetString();
                var target = $"href=\"{WebUtility.HtmlEncode(link)}\"";
                var hash = $"<code>{asset.GetProperty("sha256").GetString()}</code>";
                if (cards.Count(card => card.Contains(target) && card.Contains(hash)) != 1)
                    throw new InvalidDataException($"Wrong download link or digest on {product}.");
                if (!requireDirect) continue;
                var name = asset.GetProperty("name").GetString()!;
                var digest = asset.GetProperty("sha256").GetString()!;
                var bytes = asset.GetProperty("bytes").GetInt64();
                if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[A-Za-z0-9][A-Za-z0-9._-]{0,159}\z") ||
                    digest.Length != 64 || !digest.All(char.IsAsciiHexDigit) || bytes <= 0)
                    throw new InvalidDataException("Invalid mirror metadata.");
                var direct = $"{prefix}/downloads/{digest}/{name}/file";
                var card = cards.Single(card => card.Contains(hash) && card.Contains(target));
                if (!card.Contains($"class=\"installer\" href=\"{direct}\""))
                    throw new InvalidDataException($"Primary link for {name} has not switched to the website.");
                if (version >= new Version(1, 5, 8) && name.StartsWith("setupwin", StringComparison.Ordinal))
                {
                    var exe = publisher ? "PublisherStudio.Setup.exe" : "LocalGPTInstallerConsole.exe";
                    var suffix = System.Text.RegularExpressions.Regex.Escape(exe);
                    var matches = System.Text.RegularExpressions.Regex.Matches(card,
                        $"href=\"({prefix}/downloads/([0-9a-f]{{64}})/{suffix}/file)\"");
                    if (matches.Count != 1 || !card.Contains($"<code>{matches[0].Groups[2].Value}</code>"))
                        throw new InvalidDataException($"Missing installer console or checksum for {product} {name}.");
                    using var probe = new HttpRequestMessage(HttpMethod.Get, matches[0].Groups[1].Value);
                    probe.Headers.Range = new(0, 1);
                    using var console = await client.SendAsync(probe, HttpCompletionOption.ResponseHeadersRead);
                    if (console.StatusCode != HttpStatusCode.PartialContent || console.Content.Headers.ContentLength != 2 ||
                        console.Content.Headers.ContentRange?.Length is not (> 0 and <= 134217728) ||
                        console.Content.Headers.ContentDisposition?.FileNameStar != exe ||
                        console.Headers.ETag?.Tag != $"\"{matches[0].Groups[2].Value}\"" ||
                        !(await console.Content.ReadAsByteArrayAsync()).AsSpan().SequenceEqual("MZ"u8))
                        throw new InvalidDataException($"Incorrect installer console for {product} {name}.");
                }
                using var head = await client.SendAsync(new(HttpMethod.Head, direct));
                if (head.StatusCode != HttpStatusCode.OK || head.Content.Headers.ContentLength != bytes ||
                    head.Headers.ETag?.Tag != $"\"{digest}\"")
                    throw new InvalidDataException($"Incorrect mirror headers for {name}.");
                if (name.StartsWith("win", StringComparison.Ordinal) || name.StartsWith("setupwin", StringComparison.Ordinal))
                {
                    using var alias = await client.SendAsync(new(HttpMethod.Head, $"{prefix}/downloads/windows/{name}/file"));
                    if (alias.StatusCode != HttpStatusCode.OK || alias.Content.Headers.ContentLength != bytes ||
                        alias.Headers.ETag?.Tag != head.Headers.ETag?.Tag || alias.Headers.CacheControl?.NoStore != true)
                        throw new InvalidDataException($"Incorrect Windows setup endpoint for {name}.");
                }
                using var request = new HttpRequestMessage(HttpMethod.Get, direct);
                request.Headers.Range = new(bytes - 1, bytes - 1);
                using var end = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
                if (end.StatusCode != HttpStatusCode.PartialContent || end.Content.Headers.ContentLength != 1 ||
                    end.Content.Headers.ContentRange?.From != bytes - 1 || end.Content.Headers.ContentRange?.Length != bytes)
                    throw new InvalidDataException($"Range requests unavailable for {name}.");
            }
            using var archive = ZipFile.OpenRead(Path.Combine(release, publisher ? "publisherstudio-docfx.zip" : "docfx.zip"));
            string[] pages = publisher
                ? ["index.html", "api/index.html", "articles/getting-started.html", "articles/localgpt-and-onewire.html"]
                : ["index.html", "api/index.html", "guide/getting-started.html"];
            foreach (var name in pages)
            {
                var path = prefix + "/docs/" + (name == "index.html" ? "" : name);
                var body = await Read(path, "text/html");
                var entry = archive.GetEntry(name);
                if (entry?.Length != body.Length) throw new InvalidDataException($"Different documentation at {path}.");
                await using var input = entry.Open();
                if (!(await SHA256.HashDataAsync(input)).SequenceEqual(SHA256.HashData(body)))
                    throw new InvalidDataException($"Different documentation at {path}.");
            }
            Console.WriteLine($"Passed {product} with {downloads.GetArrayLength()} downloads and {pages.Length} DocFX pages.");
        }
        foreach (var (asset, type) in new[] { ("site.css", "text/css"), ("icon.png", "image/png"),
            ("_framework/blazor.web.js", "text/javascript"), ("sky.css", "text/css"), ("docfx-stars.css", "text/css"), ("paw-cursor.svg", "image/svg+xml"), ("site.js", "text/javascript"), ("docfx-sky.js", "text/javascript"),
            ("results.js", "text/javascript"), ("peanut.js", "text/javascript"), ("council-results.json", "application/json"),
            ("clips/lesson-cover.jpg", "image/jpeg"),
            ("examples/photo-blog.html", "text/html"), ("examples/business-presentation.html", "text/html") })
        {
            if (asset == "docfx-stars.css" && version < new Version(1, 6, 4)) continue;
            var bytes = await File.ReadAllBytesAsync(Path.Combine(release, "wwwroot", asset));
            if (!(await Read("/" + asset, type)).SequenceEqual(bytes)) throw new InvalidDataException($"Wrong {asset}.");
        }
        Console.WriteLine("Passed gallery, examples, results, theme and icon readback.");
    }
}
