using System.Text.Json;
using System.Text.Json.Serialization;

namespace LocalGPT.PublicSite;

/// <summary>Represents one published set of Council results.</summary>
internal sealed record CouncilSnapshot(int Schema, DateTimeOffset Through, CouncilRole[] Roles, CouncilRow[] Models,
    CouncilHardware[]? Hardware = null, CouncilTask[]? Tasks = null, CouncilSetting[]? Settings = null,
    CouncilMedia[]? Media = null)
{
    internal const int Limit = 512 * 1024;
    private static readonly JsonSerializerOptions Format = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true, MaxDepth = 8, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    internal byte[] Json() => JsonSerializer.SerializeToUtf8Bytes(this, Format);

    internal static CouncilSnapshot Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > Limit) throw new InvalidDataException("Council snapshot too large.");
        var data = JsonSerializer.Deserialize<CouncilSnapshot>(bytes, Format);
        if (data is not { Schema: 1, Roles.Length: > 0, Models.Length: > 0 } || data.Through == default ||
            data.Through.Offset != TimeSpan.Zero || data.Through > DateTimeOffset.UtcNow.AddMinutes(5) ||
            data.Roles.Any(role => role is null || role.Planned is < 1 or > 355) ||
            data.Roles.DistinctBy(role => role.Key).Count() != data.Roles.Length ||
            data.Models.Any(row => row is null || row.Scores.Length != data.Roles.Length) ||
            data.Models.DistinctBy(row => (row.Model, row.Platform)).Count() != data.Models.Length)
            throw new InvalidDataException("Unexpected Council snapshot.");
        data.CheckCatalog();
        foreach (var row in data.Models)
        {
            if (row.Recovery is { } recovery)
            {
                if (row.Calibration is not null || row.Scores.Where((_, i) =>
                        data.Roles[i].Key.StartsWith("council/", StringComparison.Ordinal)).Any(s => s is not null))
                    throw new InvalidDataException("Recovery measurements cannot contribute to calibration scores.");
                recovery.Validate(data);
            }
            if (row.Calibration is { } calibration)
            {
                var totals = calibration.Totals(data);
                for (int i = 0; i < totals.Length; i++)
                    if (totals[i] is { } expected && (row.Scores[i] is not { } actual || !actual.SequenceEqual(expected)))
                        throw new InvalidDataException("Task outcomes disagree with the Council score.");
            }
            for (int i = 0; i < row.Scores.Length; i++)
            {
                if (row.Scores[i] is not { } score) continue;
                if (score is not [var done, var passed, var first, var unknown] || done < 1 ||
                    done > data.Roles[i].Planned || passed < 0 || passed > done || first < 0 || first > passed ||
                    unknown < 0 || unknown > done - passed)
                    throw new InvalidDataException("Invalid Council count.");
            }
        }
        return data;
    }

    private void CheckCatalog()
    {
        // Legacy projections have no per-task evidence. Never infer their individual task outcomes.
        if (Hardware is null && Tasks is null && Settings is null && Media is null &&
            Models.Length == 160 && Roles.Length == 35 && Models.All(r => r.Calibration is null && r.Recovery is null)) return;
        if (Hardware is not { Length: > 0 } || Hardware.Any(h => h is null || string.IsNullOrWhiteSpace(h.Platform) ||
                string.IsNullOrWhiteSpace(h.Device) || string.IsNullOrWhiteSpace(h.Memory)) ||
            Hardware.DistinctBy(h => h.Platform).Count() != Hardware.Length ||
            Models.Any(row => !Hardware.Any(h => h.Platform == row.Platform)) ||
            Settings is not { Length: > 0 } || Settings.Any(s => s is null || s.Context <= 0 || s.Output <= 0) ||
            Settings.Distinct().Count() != Settings.Length ||
            Tasks is not { Length: > 0 } || Tasks.Any(t => t is null || string.IsNullOrWhiteSpace(t.Name) ||
                t.Role < 0 || t.Role >= Roles.Length ||
                !Roles[t.Role].Key.StartsWith("council/", StringComparison.Ordinal)) ||
            Tasks.DistinctBy(t => t.Name).Count() != Tasks.Length)
            throw new InvalidDataException("Invalid hardware or calibration catalog.");
        if (Media is { } media && (media.Any(m => m is null || !Hardware.Any(h => h.Platform == m.Platform) ||
                m.Model.Length is 0 or > 120 || string.IsNullOrWhiteSpace(m.Model) || m.Model.Any(char.IsControl) ||
                !m.IsValid() ||
                Models.Any(row => row.Model == m.Model && row.Platform == m.Platform)) ||
                media.DistinctBy(m => (m.Model, m.Platform)).Count() != media.Length))
            throw new InvalidDataException("Invalid media evidence.");
        var counts = new int[Roles.Length];
        foreach (var task in Tasks) counts[task.Role] += Settings.Length;
        for (int i = 0; i < Roles.Length; i++)
            if (Roles[i].Key.StartsWith("council/", StringComparison.Ordinal) && counts[i] != Roles[i].Planned)
                throw new InvalidDataException("Calibration plan disagrees with role counts.");
    }

    // Roster changes ship with a reviewed site build. A feed refresh can only add verified outcomes.
    internal bool Advances(CouncilSnapshot previous)
    {
        if (Through <= previous.Through || Models.Length != previous.Models.Length ||
            !(Media ?? []).SequenceEqual(previous.Media ?? []) ||
            !Roles.SequenceEqual(previous.Roles) || !(Hardware ?? []).SequenceEqual(previous.Hardware ?? []) ||
            !(Tasks ?? []).SequenceEqual(previous.Tasks ?? []) || !(Settings ?? []).SequenceEqual(previous.Settings ?? []))
            return false;
        bool grew = false;
        foreach (var (row, old) in Models.Zip(previous.Models))
        {
            if (row.Model != old.Model || row.Platform != old.Platform ||
                (old.Calibration is { } saved && !saved.Matches(row.Calibration)) ||
                (old.Recovery is { } prior && !prior.Matches(row.Recovery))) return false;
            grew |= old.Recovery is null && row.Recovery is not null;
            for (int i = 0; i < Roles.Length; i++)
            {
                var before = old.Scores[i];
                var after = row.Scores[i];
                if (!Roles[i].Key.StartsWith("council/", StringComparison.Ordinal))
                {
                    if (!(before ?? []).SequenceEqual(after ?? [])) return false;
                    continue;
                }
                if (before is null)
                {
                    if (after is not null && Tasks is not null && row.Calibration is null) return false;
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
internal sealed record CouncilHardware(string Platform, string Device, string Memory);
internal sealed record CouncilTask(string Name, int Role);
internal sealed record CouncilSetting(int Context, int Output);
internal sealed record CouncilMedia(string Model, string Platform, string Kind, int? Requests = null,
    int? Files = null, int? Verified = null, CouncilMediaChange? Change = null)
{
    internal bool IsValid()
    {
        if (Change is { } result)
            return Requests is null && Files is null && Verified is null &&
                result.Before >= 0 && result.After >= 0 &&
                result.Before <= result.Total && result.After <= result.Total &&
                (Kind, result.Total) is ("blue", 289) or ("motion", 9) or ("errors", 26);
        return Requests is >= 0 && Files is >= 0 && Verified is >= 0 && Verified <= Files && Files <= Requests &&
            (Kind is "image" or "edit" or "video" or "animate" or "audio" or "speech" ||
             (Kind == "exchange" && Requests == 5 && Verified == 5));
    }
}

internal sealed record CouncilMediaChange(int Before, int After, int Total);
internal sealed record CouncilRow(string Model, string Platform, int[]?[] Scores,
    CouncilCalibration? Calibration = null, CouncilRecovery? Recovery = null);

// Each position belongs to exactly one measurement. '?' is an unresolved send, '-' is outside that measurement.
internal sealed record CouncilRecovery(CouncilCalibration Original, CouncilCalibration Continuation)
{
    internal bool Matches(CouncilRecovery? next) => next is not null &&
        Original.Matches(next.Original) && Continuation.Matches(next.Continuation);

    internal void Validate(CouncilSnapshot data)
    {
        Original.Totals(data, split: true);
        Continuation.Totals(data, split: true);
        var first = string.Concat(Original.TaskOutcomes);
        var later = string.Concat(Continuation.TaskOutcomes);
        if (!first.Any(c => c != '-') || !later.Any(c => c != '-') ||
            first.Zip(later).Any(pair => (pair.First == '-') == (pair.Second == '-')) ||
            Continuation.RetryCalls != 0)
            throw new InvalidDataException("Invalid or overlapping missing-case measurements.");
    }
}

internal sealed record CouncilCalibration(int RetryCalls, double MedianSeconds, double P95Seconds,
    string SampledAllocation, string[] TaskOutcomes)
{
    internal bool Matches(CouncilCalibration? next) => next is not null &&
        RetryCalls == next.RetryCalls && MedianSeconds == next.MedianSeconds && P95Seconds == next.P95Seconds &&
        SampledAllocation == next.SampledAllocation && TaskOutcomes.SequenceEqual(next.TaskOutcomes);

    internal int[]?[] Totals(CouncilSnapshot data, bool split = false)
    {
        if (data.Tasks is not { } tasks || data.Settings is not { } settings || TaskOutcomes.Length != tasks.Length ||
            RetryCalls < 0 || MedianSeconds < 0 || P95Seconds < MedianSeconds || !double.IsFinite(P95Seconds) ||
            SampledAllocation.Length is 0 or > 200 || SampledAllocation.Any(char.IsControl))
            throw new InvalidDataException("Invalid calibration metrics.");
        var totals = new int[]?[data.Roles.Length];
        int recovered = 0;
        for (int i = 0; i < tasks.Length; i++)
        {
            if (TaskOutcomes[i] is not { } outcomes || outcomes.Length != settings.Length)
                throw new InvalidDataException("Incomplete calibration task.");
            var score = totals[tasks[i].Role] ??= new int[4];
            foreach (char outcome in outcomes)
            {
                if (split && outcome is '-' or '?') continue;
                score[0]++;
                switch (outcome)
                {
                    case '0': score[1]++; score[2]++; break;
                    case '1': score[1]++; recovered++; break;
                    case '2' or '3': break; // Format failure or incorrect answer.
                    case '4': score[3]++; break;
                    default: throw new InvalidDataException("Unknown task outcome.");
                }
            }
        }
        if (RetryCalls < recovered) throw new InvalidDataException("Missing calibration retries.");
        return totals;
    }
}
