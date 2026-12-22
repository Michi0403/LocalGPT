using System.Text.Json.Nodes;

namespace LocalGPT.Services;

internal sealed class GraftWhisperCheckpointEvidence(ILogger diagnosticLogger, GraftImageLoraDeploymentStore files)
{
    internal async Task<IReadOnlyList<GraftImageLoraDeploymentStore.FileDigest>> InspectAsync(string root, string approvedWeights,
        CancellationToken cancellationToken)
    {
        try
        {
            files.EnsureRegular(root, root, expectDirectory: true);
            var names = new[] { "added_tokens.json", "config.json", "generation_config.json", "merges.txt", "model.safetensors",
                "normalizer.json", "preprocessor_config.json", "special_tokens_map.json", "tokenizer.json", "tokenizer_config.json", "vocab.json" };
            var receipts = new List<GraftImageLoraDeploymentStore.FileDigest>();
            foreach (var file in names)
            {
                var path = Path.Combine(root, file);
                files.EnsureRegular(root, path, expectDirectory: false);
                var isWeights = file == "model.safetensors";
                var length = new FileInfo(path).Length;
                if (length <= 0 || length > (isWeights ? 256L : 4L) * 1024 * 1024)
                    throw new InvalidOperationException("A Whisper checkpoint file is outside the maintained size limits.");
                var hash = await files.HashAsync(path, cancellationToken).ConfigureAwait(false);
                if (isWeights && !string.Equals(hash, approvedWeights, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The installed Whisper safetensors do not match the approved checkpoint weights.");
                receipts.Add(new(file, hash));
            }
            return receipts;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftWhisperCheckpointEvidence.InspectAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal GraftWhisperComparison Compare(JsonObject verification, int clips)
    {
        try
        {
            var baseline = Measure(verification["baseline"]);
            var adapted = Measure(verification["adapted"]);
            if (baseline.Words != adapted.Words)
                throw new InvalidOperationException("Whisper reported different reference word counts for the same held-out split.");
            return new(clips, baseline.Words, baseline.Errors, adapted.Errors);

            (int Words, int Errors) Measure(JsonNode? value)
            {
                // Insertions can legitimately drive word error rate above one.
                if (clips is < 1 or > 16 || value is not JsonObject row ||
                    row["examples"] is not JsonValue count || !count.TryGetValue<int>(out var examples) || examples != clips ||
                    row["reference_words"] is not JsonValue reference || !reference.TryGetValue<int>(out var words) || words < clips ||
                    row["word_errors"] is not JsonValue mistakes || !mistakes.TryGetValue<int>(out var errors) || errors < 0 ||
                    row["word_error_rate"] is not JsonValue rate || !rate.TryGetValue<double>(out var wer) ||
                    !double.IsFinite(wer) || wer < 0 || Math.Abs(wer - (double)errors / words) > 1e-12)
                    throw new InvalidOperationException("Whisper returned missing or inconsistent held-out word error measurements.");
                return (words, errors);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("GraftWhisperCheckpointEvidence.Compare failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}

/// <summary>Paired held-out measurements. A lower error count alone cannot qualify an adapter for deployment.</summary>
internal sealed record GraftWhisperComparison(int Clips, int ReferenceWords, int BaseErrors, int AdapterErrors)
{
    public int ErrorsAvoided => BaseErrors - AdapterErrors;
    public string WordErrorTrend => ErrorsAvoided switch { > 0 => "Improved", < 0 => "Regressed", _ => "Unchanged" };
}
