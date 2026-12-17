using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.Learning;

internal static class CheckTraining
{
    internal static async Task Run(HttpClient client, bool localFixture = false)
    {
        var html = await client.GetStringAsync("/training");
        if (!html.Contains("id=\"taco-models\"") || !html.Contains("id=\"share-weights\"") ||
            !html.Contains("https://huggingface.co/new") || !html.Contains("id=\"download-card\"") ||
            !html.Contains("SmolLM2-135M-Instruct-Q4_K_M.gguf") ||
            !html.Contains("/training/taco-help/1.0.0/examples.jsonl"))
            throw new InvalidDataException("Missing Taco models, practice pack or external sharing tools.");
        if (localFixture && (!html.Contains("id=\"media-results\"") || !html.Contains("id=\"learning-results\"") ||
            !html.Contains("id=\"host-results\"") || html.Split("data-evidence=").Length != 20 ||
            !html.Contains("Whisper Tiny") || !html.Contains("InstructPix2Pix") || !html.Contains("CogVideoX") ||
            !html.Contains("58 / 65") || !html.Contains("15,751 cases open") || !html.Contains("VALIDATION-20261217-RX-ACORN.md")))
            throw new InvalidDataException("Missing linked media, training or hardware test records.");
        using var expected = typeof(CheckTraining).Assembly.GetManifestResourceStream("training-index")!;
        var index = await client.GetByteArrayAsync("/training/catalog.json");
        if (index.Length != expected.Length || !SHA256.HashData(index).SequenceEqual(SHA256.HashData(expected)))
            throw new InvalidDataException("The deployment catalog differs from the reviewed version.");
        var catalog = JsonSerializer.Deserialize<JsonElement>(index);
        if (catalog.GetProperty("schema").GetInt32() != 1 || catalog.GetProperty("packs").GetArrayLength() < 2)
            throw new InvalidDataException("Incomplete catalog.");
        foreach (var pack in catalog.GetProperty("packs").EnumerateArray())
        foreach (var file in pack.GetProperty("files").EnumerateArray())
        {
            var name = file.GetProperty("name").GetString();
            var path = $"/training/{pack.GetProperty("id")}/{pack.GetProperty("version")}/{name}";
            using var head = await client.SendAsync(new(HttpMethod.Head, path));
            using var get = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead);
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            await using var data = await get.Content.ReadAsStreamAsync(limit.Token);
            var expectedSize = file.GetProperty("bytes").GetInt64();
            if (!html.Contains($"v{pack.GetProperty("version")}") || html.Contains("@pack.") || !html.Contains(path) || !head.IsSuccessStatusCode || !get.IsSuccessStatusCode ||
                head.Content.Headers.ContentLength != expectedSize || get.Content.Headers.ContentLength != expectedSize ||
                get.Content.Headers.ContentDisposition?.FileName != name ||
                !Convert.ToHexString(await SHA256.HashDataAsync(data, limit.Token)).Equals(file.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Training download integrity failed.");
            using var part = await client.SendAsync(new(HttpMethod.Get, path) { Headers = { Range = new(0, 3) } });
            if (part.StatusCode != HttpStatusCode.PartialContent || part.Content.Headers.ContentRange?.Length != expectedSize ||
                (await part.Content.ReadAsByteArrayAsync()).Length != 4)
                throw new InvalidDataException("Training range failed.");
        }
        if (!localFixture) return;
        var catalogText = WebUtility.HtmlDecode(html);
        var cards = catalogText.Split("<article>").Skip(1).Select(part => part.Split("</article>", 2)[0]).ToArray();
        foreach (var model in BrowserHelperModelCatalog.Models)
        {
            if (model.BrowserCandidate != (model.Bytes <= 384L * 1024 * 1024) ||
                !cards.Any(card => card.Contains(model.Name) && card.Contains(model.DownloadUrl) &&
                    card.Contains(model.DeviceFit) && card.Contains(model.MemoryGuide)))
                throw new InvalidDataException($"Missing or inconsistent device guidance for {model.Label}.");
        }
        if (!catalogText.Contains(BrowserHelperModelCatalog.NativeAcceleration) ||
            !catalogText.Contains(BrowserHelperModelCatalog.NpuNote))
            throw new InvalidDataException("Missing model device, memory or accelerator guidance.");
        var first = BrowserHelperModelCatalog.Models.First();
        if (first.MirrorPath is null || (first with { License = "unknown" }).MirrorPath is not null ||
            (first with { Revision = new string('0', 40) }).MirrorPath is not null ||
            BrowserHelperModelCatalog.Models.Any(m => !m.BrowserCandidate && m.MirrorPath is not null) ||
            html.Contains(first.MirrorPath) || !html.Contains(first.DownloadUrl) ||
            (await client.GetAsync(first.MirrorPath)).StatusCode != HttpStatusCode.NotFound ||
            (await client.PostAsync(first.MirrorPath, null)).StatusCode != HttpStatusCode.MethodNotAllowed ||
            !(await client.GetStringAsync("/models/NOTICE.txt")).Contains(first.Revision) ||
            !(await client.GetStringAsync("/models/Apache-2.0.txt")).Contains("Apache License"))
            throw new InvalidDataException("Browser model mirror policy or attribution failed.");
        if ((await client.GetAsync("/training/incoming/examples.jsonl")).StatusCode != HttpStatusCode.NotFound ||
            (await client.PostAsync("/training/catalog.json", null)).StatusCode != HttpStatusCode.MethodNotAllowed)
            throw new InvalidDataException("Unexpected training endpoint access.");
    }
}
