using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

internal static class PublicScores
{
    private sealed record Snapshot(int Schema, DateTimeOffset Through, Role[] Roles, Row[] Models);
    private sealed record Role(string Key, int Planned);
    private sealed record Row(string Model, string Platform, int[]?[] Scores);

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
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        var data = JsonSerializer.Deserialize<Snapshot>(File.ReadAllBytes(file), options)!;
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
            foreach (var (score, role) in row.Scores.Zip(roles))
            {
                if (score is null) continue;
                if (score is not [var done, var correct, var first, var unknown] || score.Any(v => v < 0) ||
                    first > correct || correct > done || unknown > done - correct || done > role.Planned)
                    throw new InvalidDataException("Inconsistent Council results.");
            }
        }
        // Keep the published first-try comparison tied to the same workbook data as the grid.
        if (models.Single(row => row.Platform == "Mac" && row.Model == "qwen2.5-coder:7b").Scores[^1] is not [2, 1, 1, 0] ||
            models.Single(row => row.Platform == "Mac" && row.Model == "qwen2.5-coder:14b").Scores[^1] is not [2, 2, 2, 0])
            throw new InvalidDataException("Review the stock example against the public results.");
        Console.WriteLine("Passed typed checks for the 160 public configurations and 35 roles.");
    }
}
