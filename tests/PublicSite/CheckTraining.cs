using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

internal static class CheckTraining
{
    internal static async Task Run(HttpClient client, bool localFixture = false)
    {
        var html = await client.GetStringAsync("/training");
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
        if ((await client.GetAsync("/training/incoming/examples.jsonl")).StatusCode != HttpStatusCode.NotFound ||
            (await client.PostAsync("/training/catalog.json", null)).StatusCode != HttpStatusCode.MethodNotAllowed)
            throw new InvalidDataException("Unexpected training endpoint access.");
    }
}
