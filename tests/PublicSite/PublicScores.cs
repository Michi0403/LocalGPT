using System.Text.Json;
using LocalGPT.PublicSite;
using System.Text.RegularExpressions;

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
        foreach (var invalid in new[] { new byte[CouncilSnapshot.Limit + 1], "{\"extra\":1,"u8.ToArray().Concat(bytes.Skip(1)).ToArray(),
            "{\"schema\":1,"u8.ToArray().Concat(bytes.Skip(1)).ToArray() })
        {
            try { CouncilSnapshot.Read(invalid); }
            catch (Exception ex) when (ex is JsonException or InvalidDataException) { continue; }
            throw new InvalidDataException("Invalid payload was accepted.");
        }
        Console.WriteLine("Passed Council identity, outcome, workbook, size, duplicate and extra field checks.");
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

    internal static void Check(string file)
    {
        var data = CouncilSnapshot.Read(File.ReadAllBytes(file));
        var roles = data.Roles;
        var models = data.Models;
        if (data.Schema != 1 || data.Through == default || roles.Length != 35 ||
            roles.DistinctBy(x => x.Key).Count() != 35 || !roles[^1].Key.StartsWith("workbook/", StringComparison.Ordinal) ||
            roles[^1].Planned != 2 || roles[..^1].Sum(x => x.Planned) * models.Length != 56800 ||
            models.Length != 160 || models.DistinctBy(x => x.Model).Count() != 120 ||
            models.DistinctBy(x => (x.Model, x.Platform)).Count() != models.Length)
            throw new InvalidDataException("Unexpected public result set.");
        foreach (var row in models)
        {
            if (!Regex.IsMatch(row.Model, @"\A[a-zA-Z0-9._:/-]+\z") || row.Platform is not ("Mac" or "RTX") ||
                row.Scores.Length != roles.Length || row.Scores[^1] is not [2, _, _, _])
                throw new InvalidDataException("Unexpected public model.");
        }
        // Keep the published first-try comparison tied to the same workbook data as the grid.
        if (models.Single(row => row.Platform == "Mac" && row.Model == "qwen2.5-coder:7b").Scores[^1] is not [2, 1, 1, 0] ||
            models.Single(row => row.Platform == "Mac" && row.Model == "qwen2.5-coder:14b").Scores[^1] is not [2, 2, 2, 0])
            throw new InvalidDataException("Review the stock example against the public results.");
        Console.WriteLine("Passed typed checks for the 160 public configurations and 35 roles.");
    }
}
