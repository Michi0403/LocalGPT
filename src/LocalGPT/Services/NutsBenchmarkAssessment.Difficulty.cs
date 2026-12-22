using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Groups benchmark exercises by task and difficulty.</summary>
public sealed partial class NutsBenchmarkAssessment
{
    internal const int FirstPassThreshold = 4;

    private string ExerciseKey(NutsBenchmarkCase item, NutsBenchmarkScenario scenario)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            item.Name, item.TeamKey, item.Role, item.Family, item.Difficulty, item.Prompt,
            expected = item.Expected.OrderBy(pair => pair.Key, StringComparer.Ordinal),
            attachments = scenario.Attachments?.Select(file => new { file.Path, file.Sha256 })
        }, JsonOptions)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.ExerciseKey failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsDifficultyPlan CreateDifficultyPlan(NutsBenchmarkScenario scenario,
        IReadOnlyDictionary<string, int> passes, string? notice, CancellationToken token)
    {
        try
        {
            var batches = new List<NutsBenchmarkScenario>();
            var rows = new List<NutsDifficultyRow>();
            var plan = new NutsDifficultyPlan(rows, batches, notice);
            foreach (var item in scenario.Cases)
            {
                token.ThrowIfCancellationRequested();
                var level = item.Difficulty?.Level ?? 1;
                var count = passes.GetValueOrDefault(item.Name);
                var row = new NutsDifficultyRow(item.Name, level, count, null, null);
                if (count >= FirstPassThreshold)
                {
                    try
                    {
                        var child = HarderCase(item, level + 1, ExerciseKey(item, scenario));
                        if (level == 1) child = AddRelatedExercise(scenario, item, child, batches.Count + 1);
                        var batch = batches.LastOrDefault();
                        if (batch == null || !TryAppend(batch, child))
                        {
                            batch = PracticeBatch(scenario, batches.Count + 1);
                            if (TryAppend(batch, child)) batches.Add(batch);
                            else batch = null;
                        }
                        row = batch == null ? row with { Notice = "Needs editing to fit the scenario limits." }
                            : row with { Batch = batches.Count };
                    }
                    catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
                    {
                        row = row with { Notice = "Review the answer depth or size before adding a level." };
                    }
                }
                rows.Add(row);
            }
            return plan;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.CreateDifficultyPlan failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private bool TryAppend(NutsBenchmarkScenario batch, NutsBenchmarkCase child)
    {
        try
        {
            batch.Cases.Add(child);
            var accepted = false;
            try
            {
                ValidateDefinition(batch);
                accepted = Serialize(batch).Length <= MaximumScenarioCharacters;
            }
            catch (Exception ex) when (ex is ArgumentException or JsonException or InvalidOperationException)
            {
                // A smaller batch or a standalone exercise may still fit.
            }
            finally
            {
                if (!accepted) batch.Cases.RemoveAt(batch.Cases.Count - 1);
            }
            return accepted;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.TryAppend failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsBenchmarkScenario PracticeBatch(NutsBenchmarkScenario scenario, int number)
    {
        try
        {
            return new()
    {
        Name = $"NUTS · harder practice {number} · {ShortLabel(scenario.Name, 80)}",
        Attachments = scenario.Attachments?.ToList()
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.PracticeBatch failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private NutsBenchmarkCase AddRelatedExercise(NutsBenchmarkScenario scenario, NutsBenchmarkCase source, NutsBenchmarkCase child, int batch)
    {
        try
        {
            var peer = scenario.Cases.Where(other => other.Difficulty == null && other.Prompt != source.Prompt &&
                other.TeamKey == source.TeamKey && other.Role == source.Role && other.Family == source.Family)
                .OrderBy(other => other.Name, StringComparer.Ordinal).FirstOrDefault();
            if (peer == null) return child;
            var prompt = child.Prompt + "\nAlso solve this related exercise from the same role. Put its full response object " +
                $"in a third field \"related\". Its formatting rules apply inside that field only.\n[Related task]\n{peer.Prompt}\n[End related task]";
            var combined = new NutsBenchmarkCase
            {
                Name = child.Name, Difficulty = child.Difficulty, TeamKey = child.TeamKey, Role = child.Role,
                Family = child.Family, Prompt = prompt,
                Expected = new(child.Expected) { ["related"] = JsonSerializer.SerializeToElement(peer.Expected, JsonOptions) }
            };
            // A large related question should never prevent an otherwise valid promotion.
            return TryAppend(PracticeBatch(scenario, batch), combined) ? combined : child;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.AddRelatedExercise failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ShortLabel(string label, int limit)
    {
        try
        {
            return label.Length <= limit ? label :
        label[..(char.IsHighSurrogate(label[limit - 1]) ? limit - 1 : limit)];
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.ShortLabel failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Solve the original exercise, then reconcile an ordered stream against its answer.
    // The operation stream is derived only from public prompt text, never from the hidden key.
    private NutsBenchmarkCase HarderCase(NutsBenchmarkCase item, int level, string parent)
    {
        try
        {
            var original = item.Difficulty?.OriginalName ?? item.Name.Trim();
            var field = item.Expected.OrderBy(pair => pair.Key, StringComparer.Ordinal).First();
            var (total, rule) = AuditStart(field.Value);
            if (item.Difficulty != null && item.Expected.TryGetValue("audit", out var previous) &&
                previous.ValueKind == JsonValueKind.Array && previous.GetArrayLength() > 0 &&
                previous[previous.GetArrayLength() - 1].ValueKind == JsonValueKind.Number &&
                previous[previous.GetArrayLength() - 1].TryGetInt32(out var last) && last is >= -10000000 and <= 10000000)
            {
                field = new("audit", previous);
                (total, rule) = (last, "the last integer in the array");
            }

            var seed = SHA256.HashData(Encoding.UTF8.GetBytes(item.Prompt));
            var events = new List<string>();
            var audit = new List<int>();
            var steps = Math.Min(20, 2 + level);
            var cancelled = 1 + seed[0] % (steps - 1);
            for (var i = 1; i <= steps; i++)
            {
                var change = (i % 2 == 0 ? -1 : 1) * (1 + seed[i] % 19);
                events.Add($"{i}={change}");
                if (i == cancelled) continue;
                total += change;
                audit.Add(total);
            }
            events.Insert(steps - 1, events[cancelled == 1 ? 1 : 0]);

            var prompt = $"Level {level}. Solve the complete task between the markers. Its response instructions apply inside the field \"answer\" only.\n" +
                $"[Begin level {level - 1}]\n{item.Prompt}\n[End level {level - 1}]\n" +
                $"Now audit field {JsonSerializer.Serialize(field.Key)} of that answer. Start with {rule}. " +
                $"Read adjustments (ID=delta) in order: {string.Join(", ", events)}. Ignore cancelled ID {cancelled} and every repeated ID. " +
                "Return one JSON object with \"answer\" (the complete previous answer object) and \"audit\" (the running totals after each applied adjustment, excluding the starting value).";
            return new()
            {
                Name = $"L{level} · {ShortLabel(original, 86)} · {parent[..12]}",
                TeamKey = item.TeamKey, Role = item.Role, Family = item.Family,
                Difficulty = new(level, original, parent), Prompt = prompt,
                Expected = new()
                {
                    ["answer"] = JsonSerializer.SerializeToElement(item.Expected, JsonOptions),
                    ["audit"] = JsonSerializer.SerializeToElement(audit, JsonOptions)
                }
            };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.HarderCase failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private (int Start, string Rule) AuditStart(JsonElement value)
    {
        try
        {
            return value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetInt32(out var n) && n is >= -10000000 and <= 10000000 =>
            (n, "the integer value"),
        JsonValueKind.Number => (Math.Sign(value.GetDouble()), "the sign of the number (-1, 0 or 1)"),
        JsonValueKind.String => (value.GetString()!.EnumerateRunes().Count(), "the decoded string length in Unicode code points"),
        JsonValueKind.False or JsonValueKind.True => (value.GetBoolean() ? 1 : 0, "1 for true or 0 for false"),
        JsonValueKind.Array => (value.GetArrayLength(), "the number of array elements"),
        JsonValueKind.Object => (value.EnumerateObject().Count(), "the number of top-level properties in the field"),
        _ => (0, "zero for null")
    };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("NutsBenchmarkAssessment.AuditStart failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
