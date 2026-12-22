using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Summarizes examples selected for the learning exchange.</summary>
public sealed partial class LearningExchange
{
    internal sealed record ExampleSummary(int Rows, int Repeats, int MultipleAnswers, Part? DistinctFile);

    private Manifest DistinctVersion(Manifest original, string id, ExampleSummary? summary)
    {
        try
        {
            if (original.Source.Format != "examples" || summary?.DistinctFile is not { } file)
                throw new InvalidOperationException("Select a training dataset with repeated examples.");
            return original with { Source = original.Source with { Parent = id }, Files = [file] };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.DistinctVersion failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<(Part File, ExampleSummary Summary)> InspectExamplesAsync(
        string path, Stream? output, CancellationToken token, List<ModelTrainingExample>? training = null)
    {
        try
        {
            var bytes = await ReadLimitedAsync(path, 16 * 1024 * 1024, token);
            var original = new Part("examples.jsonl", bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
            var seen = new HashSet<ModelTrainingExample>();
            var answers = new Dictionary<string, string>(StringComparer.Ordinal);
            var multiple = new HashSet<string>(StringComparer.Ordinal);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            using var reader = new StringReader(new UTF8Encoding(false, true).GetString(bytes));
            int count = 0, length = 0;
            while (reader.ReadLine() is { } line)
            {
                token.ThrowIfCancellationRequested();
                if (line.Length > 65536 || ++count > 10000) throw new InvalidDataException("Training examples exceed limits.");
                var row = JsonSerializer.Deserialize<ModelTrainingExample>(line, json);
                if (row is null || string.IsNullOrWhiteSpace(row.Prompt) || string.IsNullOrWhiteSpace(row.Completion))
                    throw new InvalidDataException("Use only prompt and completion strings.");

                if (training is { Count: >= 255 })
                    throw new InvalidOperationException("Reserve at least one of the 256 examples for local evaluation.");
                training?.Add(row);

                // Keep distinct spelling and every alternative answer. NUTS normalization is diagnostic only.
                if (!seen.Add(row)) continue;
                var key = new NutsTaskText(row.Prompt).Sha256;
                if (!answers.TryAdd(key, row.Completion) && answers[key] != row.Completion) multiple.Add(key);
                var first = Encoding.UTF8.GetBytes(line + "\n");
                length += first.Length;
                hash.AppendData(first);
                if (output is not null) await output.WriteAsync(first, token);
            }
            if (count == 0) throw new InvalidDataException("Supply at least one example.");
            Part? distinct = count == seen.Count ? null :
                new(original.Name, length, Convert.ToHexString(hash.GetHashAndReset()));
            return (original, new(count, count - seen.Count, multiple.Count, distinct));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.InspectExamplesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
