using System.Text.Json;
using LocalGPT.PublicSite;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

internal static class PublicScores
{
    internal static void CheckLive(string file, byte[] bytes)
    {
        var baseline = CouncilSnapshot.Read(File.ReadAllBytes(file));
        var served = CouncilSnapshot.Read(bytes);
        if (!served.Json().SequenceEqual(bytes) || (!served.Advances(baseline) && !baseline.Json().SequenceEqual(bytes)))
            throw new InvalidDataException("Stale or unexpected public results.");
        Console.WriteLine($"Verified Council results through {served.Through:O}.");
    }

    internal static void Update(string file, string projection)
    {
        Check(file);
        Check(projection);
        var original = File.ReadAllBytes(file);
        var prior = CouncilSnapshot.Read(original);
        var next = CouncilSnapshot.Read(File.ReadAllBytes(projection));
        Save(file, original, prior, next);
    }

    // Import only the reviewed, prompt-free task projection. Route and role identities come from the grid.
    internal static void ImportCalibration(string file, string platform, string input)
    {
        var original = File.ReadAllBytes(file);
        var prior = CouncilSnapshot.Read(original);
        var data = CouncilSnapshot.Read(original);
        using var document = JsonDocument.Parse(File.ReadAllBytes(input), new JsonDocumentOptions { AllowDuplicateProperties = false });
        var feed = document.RootElement;
        var tasks = feed.GetProperty("tasks").EnumerateArray().ToArray();
        var pairs = feed.GetProperty("tokenPairs").EnumerateArray()
            .Select(pair => new CouncilSetting(pair[0].GetInt32(), pair[1].GetInt32()));
        if (feed.GetProperty("schema").GetInt32() != 1 || data.Settings is null || !pairs.SequenceEqual(data.Settings) ||
            data.Tasks is null || tasks.Length != data.Tasks.Length ||
            !feed.GetProperty("outcomes").EnumerateArray().Select(x => x.GetString())
                .SequenceEqual(["firstTryPasses", "retryPasses", "formatFailures", "wrongAnswers", "ungraded"]))
            throw new InvalidDataException("Review the task or setting definition.");
        for (int i = 0; i < tasks.Length; i++)
        {
            var task = data.Tasks[i];
            var role = data.Roles[task.Role].Key.Split('/', 3)[2];
            if (tasks[i].GetProperty("name").GetString() != task.Name || tasks[i].GetProperty("role").GetString() != role)
                throw new InvalidDataException("Review task identity or order.");
        }
        CouncilCalibration Measurement(JsonElement item)
        {
            var metrics = new CouncilCalibration(item.GetProperty("retryCalls").GetInt32(),
                item.GetProperty("medianSeconds").GetDouble(), item.GetProperty("p95Seconds").GetDouble(),
                item.GetProperty("sampledAllocation").GetString()!,
                item.GetProperty("taskOutcomes").EnumerateArray().Select(code => code.GetString()!).ToArray());
            if (!ValidAllocation(metrics.SampledAllocation))
                throw new InvalidDataException("Unexpected allocation evidence.");
            var codes = string.Concat(metrics.TaskOutcomes);
            int category = 0;
            foreach (var key in feed.GetProperty("outcomes").EnumerateArray())
            {
                if (codes.Count(c => c == '0' + category) != item.GetProperty(key.GetString()!).GetInt32())
                    throw new InvalidDataException("Aggregate and task outcomes disagree.");
                category++;
            }
            return metrics;
        }
        var seen = new HashSet<int>();
        int FindRoute(JsonElement item)
        {
            var name = item.GetProperty("name").GetString();
            int index = Array.FindIndex(data.Models, row => row.Model == name && row.Platform == platform);
            if (index < 0 || !seen.Add(index)) throw new InvalidDataException("Unknown or duplicate public route.");
            return index;
        }
        foreach (var item in feed.GetProperty("models").EnumerateArray())
        {
            int index = FindRoute(item);
            var row = data.Models[index];
            var metrics = Measurement(item);
            var scores = metrics.Totals(data);
            for (int i = 0; i < scores.Length; i++) scores[i] ??= row.Scores[i];
            data.Models[index] = row with { Scores = scores, Calibration = metrics };
        }
        if (feed.TryGetProperty("recoveries", out var recoveries))
            foreach (var item in recoveries.EnumerateArray())
            {
                int index = FindRoute(item);
                var recovery = new CouncilRecovery(Measurement(item.GetProperty("original")),
                    Measurement(item.GetProperty("continuation")));
                data.Models[index] = data.Models[index] with { Recovery = recovery };
            }
        if (seen.Count == 0) throw new InvalidDataException("No completed routes.");
        var next = data with { Through = feed.GetProperty("throughUtc").GetDateTimeOffset() };
        Save(file, original, prior, CouncilSnapshot.Read(next.Json()));
    }

    // A larger context can move some layers to CPU on the same route.
    private static bool ValidAllocation(string? text) =>
        text == "unmeasured" || text is { Length: > 0 and <= 200 } &&
        text.Split(" · ").All(group => Regex.IsMatch(group,
            @"\A(?:all VRAM|partial VRAM|CPU)(?: / (?:all VRAM|partial VRAM|CPU))*; sampled contexts [0-9]+(?:, [0-9]+)*\z"));

    private static void Save(string file, byte[] original, CouncilSnapshot prior, CouncilSnapshot next)
    {
        Check(next);
        var bytes = next.Json();
        if (bytes.SequenceEqual(prior.Json()))
        {
            Console.WriteLine("Council results unchanged.");
            return;
        }
        if (!next.Advances(prior)) throw new InvalidDataException("Review changed identities, scores or timestamps.");
        var temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) stream.Write(bytes);
            if (!File.ReadAllBytes(file).SequenceEqual(original)) throw new IOException("Concurrent Council update.");
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
        Console.WriteLine($"Updated the aggregate through {next.Through:O}.");
    }

    internal static void TestUpdates(string file)
    {
        const string allocation = "all VRAM; sampled contexts 2048, 9728 · partial VRAM; sampled contexts 17408";
        if (!ValidAllocation(allocation) || !ValidAllocation("CPU; sampled contexts 2048") ||
            !ValidAllocation("unmeasured") || ValidAllocation(allocation + " · unmeasured") ||
            ValidAllocation(allocation + " · CPU") || ValidAllocation(allocation + "\n"))
            throw new InvalidDataException("Incorrect per-context allocation validation.");
        var bytes = File.ReadAllBytes(file);
        CouncilSnapshot Example() => CouncilSnapshot.Read(bytes);
        var start = Example() with { Through = DateTimeOffset.UtcNow.AddMinutes(-2) };
        var next = Example() with { Through = start.Through.AddMinutes(1) };
        start.Models[0].Scores[0] = [3, 2, 1, 0];
        next.Models[0].Scores[0] = [4, 2, 1, 1];
        if (!next.Advances(start) || start.Advances(next) || next.Advances(next))
            throw new InvalidDataException("Bad snapshot ordering.");
        void Reject(CouncilSnapshot value)
        {
            if (value.Advances(start)) throw new InvalidDataException("Invalid update accepted.");
        }
        foreach (var score in new int[]?[] { null, [2,2,1,0], [4,2,2,0], [4,2,1,2], [4,2,0,1] })
        {
            var changed = Example() with { Through = next.Through };
            changed.Models[0].Scores[0] = score;
            Reject(changed);
        }
        var copy = CouncilSnapshot.Read(next.Json());
        copy.Models[0] = copy.Models[0] with { Model = "other" };
        Reject(copy);
        copy = CouncilSnapshot.Read(next.Json());
        copy.Roles[0] = copy.Roles[0] with { Key = "other" };
        Reject(copy);
        copy = CouncilSnapshot.Read(next.Json());
        copy.Models[0].Scores[^1]![2] ^= 1;
        Reject(copy);
        if (start.Hardware is not null)
        {
            copy = CouncilSnapshot.Read(next.Json());
            copy.Hardware![0] = copy.Hardware[0] with { Memory = "different" };
            Reject(copy);
            copy = CouncilSnapshot.Read(next.Json());
            copy.Tasks![0] = copy.Tasks[0] with { Name = "other" };
            Reject(copy);
            copy = CouncilSnapshot.Read(next.Json());
            copy.Settings![0] = copy.Settings[0] with { Output = 99 };
            Reject(copy);
            int measured = Array.FindIndex(next.Models, row => row.Calibration is not null);
            var completed = next.Models[measured];
            var metrics = completed.Calibration!;
            var earlier = CouncilSnapshot.Read(next.Json()) with { Through = start.Through };
            var pending = completed.Scores.Select((score, i) =>
                earlier.Roles[i].Key.StartsWith("council/", StringComparison.Ordinal) ? null : score).ToArray();
            earlier.Models[measured] = completed with { Calibration = null, Scores = pending };
            if (!next.Advances(earlier)) throw new InvalidDataException("A completed route did not advance the grid.");
            copy = CouncilSnapshot.Read(next.Json());
            copy.Models[measured] = completed with { Calibration = null };
            if (copy.Advances(earlier)) throw new InvalidDataException("Missing task evidence was accepted.");
            copy.Models[measured] = completed with { Calibration = metrics with { RetryCalls = metrics.RetryCalls + 1 } };
            Reject(copy);
            void ExpectInvalid(CouncilSnapshot invalid)
            {
                try { CouncilSnapshot.Read(invalid.Json()); }
                catch (InvalidDataException) { return; }
                throw new InvalidDataException("An inconsistent task projection was accepted.");
            }
            if (next.Media is { Length: > 0 } media)
            {
                var sample = media[0];
                Reject(next with { Media = null });
                Reject(next with { Media = [.. media.Reverse()] });
                ExpectInvalid(next with { Media = [sample, sample] });
                ExpectInvalid(next with { Media = [sample with { Verified = sample.Files + 1 }] });
                ExpectInvalid(next with { Media = [sample with { Kind = "image", Files = sample.Requests + 1 }] });
                ExpectInvalid(next with { Media = [sample with { Platform = "unknown" }] });
                ExpectInvalid(next with { Media = [sample with { Kind = "council" }] });
                ExpectInvalid(next with { Media = [sample with { Kind = "exchange", Verified = 4 }] });
                ExpectInvalid(next with { Media = [sample with { Files = null }] });
                ExpectInvalid(next with { Media = [sample with { Kind = "motion", Change = new(0, 0, 9) }] });
                ExpectInvalid(next with { Media = [new("Test", "RX", "motion", Change: new(0, 10, 9))] });
                ExpectInvalid(next with { Media = [new("Test", "RX", "blue", Change: new(0, 0, 9))] });
            }
            copy = CouncilSnapshot.Read(next.Json());
            copy.Models[measured].Scores[0] = null;
            ExpectInvalid(copy);
            copy = CouncilSnapshot.Read(next.Json());
            copy.Models[measured].Calibration!.TaskOutcomes[0] = "00005";
            ExpectInvalid(copy);
            copy = CouncilSnapshot.Read(next.Json());
            copy.Models[1] = copy.Models[0];
            ExpectInvalid(copy);
            var first = metrics with { RetryCalls = 0, TaskOutcomes = metrics.TaskOutcomes.Select(_ => "-----").ToArray() };
            var later = metrics with { RetryCalls = 0, TaskOutcomes = metrics.TaskOutcomes.Select(_ => "00000").ToArray() };
            first.TaskOutcomes[0] = "0?---";
            later.TaskOutcomes[0] = "--000";
            var split = new CouncilRecovery(first, later);
            copy = CouncilSnapshot.Read(earlier.Json()) with { Through = next.Through };
            copy.Models[measured] = earlier.Models[measured] with { Recovery = split };
            var reviewed = CouncilSnapshot.Read(copy.Json());
            if (!reviewed.Advances(earlier) || (next with { Through = next.Through.AddSeconds(1) }).Advances(reviewed))
                throw new InvalidDataException("Recovery review was lost or replaced.");
            copy.Models[measured] = completed with { Recovery = split };
            ExpectInvalid(copy);
            copy.Models[measured] = earlier.Models[measured] with { Recovery = split };
            later.TaskOutcomes[0] = "-0000"; // Attempted replay of an uncertain send.
            ExpectInvalid(copy);
            later.TaskOutcomes[0] = "---00"; // A case is still missing.
            ExpectInvalid(copy);
        }
        foreach (var invalid in new[] { new byte[CouncilSnapshot.Limit + 1], "{\"extra\":1,"u8.ToArray().Concat(bytes.Skip(1)).ToArray(),
            "{\"schema\":1,"u8.ToArray().Concat(bytes.Skip(1)).ToArray() })
        {
            try { CouncilSnapshot.Read(invalid); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException) { continue; }
            throw new InvalidDataException("Invalid payload was accepted.");
        }
        Console.WriteLine("Passed hardware, task, Council identity, outcome, workbook, size, duplicate and extra field checks.");
    }

    internal static void CheckExamples(string page)
    {
        if (!page.Contains("id=\"peanut\"") || !page.Contains("id=\"touch-scratch\"") ||
            page.Split("class=\"peanut-voice\"").Length != 3 ||
            !page.Contains("id=\"training\"") || page.Split("class=\"comparison\"").Length != 7 ||
            !page.Contains("20 of 81") || !page.Contains("43 of 81") || !page.Contains("0 of 4") ||
            !page.Contains("id=\"workbook-example\"") || !page.Contains("25 packs") ||
            !page.Contains("21 packs") || !page.Contains("=SUM(B2:B3)") ||
            !page.Contains("data-model=\"qwen2.5-coder:7b\"") || !page.Contains("data-model=\"qwen2.5-coder:14b\""))
            throw new InvalidDataException("Missing training results or stock workbook comparison.");
    }

    internal static void Check(string file) => Check(CouncilSnapshot.Read(File.ReadAllBytes(file)));

    private static void Check(CouncilSnapshot data)
    {
        var roles = data.Roles;
        var models = data.Models;
        // Pin every closed Mac/RTX score and both workbook controls, independently of new hardware.
        if (roles.Length < 35 || models.Length < 160) throw new InvalidDataException("Missing historical results.");
        var baseline = new CouncilSnapshot(1, DateTimeOffset.Parse("2026-12-16T14:03:59.380432+00:00"),
            roles[..35], models[..160].Select(row => new CouncilRow(row.Model, row.Platform, row.Scores[..35])).ToArray());
        if (Convert.ToHexStringLower(SHA256.HashData(baseline.Json())) != "af8fe46c6565d247b249509c817f7f9e6beb61265644a44e9cd53cb49d66145a")
            throw new InvalidDataException("The closed Mac and RTX results changed.");
        foreach (var row in models)
        {
            if (!Regex.IsMatch(row.Model, @"\A[a-zA-Z0-9._:/-]+\z") ||
                !Regex.IsMatch(row.Platform, @"\A[a-zA-Z0-9._-]+\z"))
                throw new InvalidDataException("Unexpected public model.");
        }
        // Keep the published first-try comparison tied to the same workbook data as the grid.
        if (models.Single(row => row.Platform == "Mac" && row.Model == "qwen2.5-coder:7b").Scores[34] is not [2, 1, 1, 0] ||
            models.Single(row => row.Platform == "Mac" && row.Model == "qwen2.5-coder:14b").Scores[34] is not [2, 2, 2, 0])
            throw new InvalidDataException("Review the stock example against the public results.");
        Console.WriteLine($"Verified {models.Length} public configurations, {roles.Length} roles and the closed Mac/RTX scores.");
    }
}
