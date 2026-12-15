using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.PublicSite;

internal sealed record CouncilSnapshot(int Schema, DateTimeOffset Through, CouncilRole[] Roles, CouncilRow[] Models)
{
    internal const int Limit = 192 * 1024;
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true, MaxDepth = 8
    };

    internal byte[] Json() => JsonSerializer.SerializeToUtf8Bytes(this, Format);

    internal static CouncilSnapshot Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > Limit) throw new InvalidDataException("Council snapshot too large.");
        var data = JsonSerializer.Deserialize<CouncilSnapshot>(bytes, Format);
        if (data is not { Schema: 1, Roles.Length: 35, Models.Length: 160 } || data.Through == default ||
            data.Through.Offset != TimeSpan.Zero || data.Through > DateTimeOffset.UtcNow.AddMinutes(5) ||
            data.Roles.Any(role => role is null || role.Planned is < 1 or > 355) ||
            data.Models.Any(row => row is null || row.Scores.Length != data.Roles.Length))
            throw new InvalidDataException("Unexpected Council snapshot.");
        foreach (var row in data.Models)
            for (int i = 0; i < row.Scores.Length; i++)
            {
                if (row.Scores[i] is not { } score) continue;
                if (score is not [var done, var passed, var first, var unknown] || done < 1 ||
                    done > data.Roles[i].Planned || passed < 0 || passed > done || first < 0 || first > passed ||
                    unknown < 0 || unknown > done - passed)
                    throw new InvalidDataException("Invalid Council count.");
            }
        return data;
    }

    // Only new final outcomes are appendable. The reviewed workbook, roles and route identities stay fixed.
    internal bool Advances(CouncilSnapshot previous)
    {
        if (Through <= previous.Through || !Roles.SequenceEqual(previous.Roles)) return false;
        bool grew = false;
        foreach (var (row, old) in Models.Zip(previous.Models))
        {
            if (row.Model != old.Model || row.Platform != old.Platform ||
                row.Scores[^1] is not { } workbook || old.Scores[^1] is not { } prior ||
                !workbook.SequenceEqual(prior)) return false;
            for (int i = 0; i < Roles.Length - 1; i++)
            {
                var before = old.Scores[i];
                var after = row.Scores[i];
                if (before is null)
                {
                    grew |= after is not null;
                    continue;
                }
                // First passes, ungraded, retry passes and graded misses must each be cumulative.
                if (after is null || after[2] < before[2] || after[3] < before[3] ||
                    after[1] - after[2] < before[1] - before[2] ||
                    after[0] - after[1] - after[3] < before[0] - before[1] - before[3]) return false;
                grew |= after[0] > before[0];
            }
        }
        return grew;
    }
}

internal sealed record CouncilRole(string Key, int Planned);
internal sealed record CouncilRow(string Model, string Platform, int[]?[] Scores);
