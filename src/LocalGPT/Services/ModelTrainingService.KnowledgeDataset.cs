using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Prepares and verifies training datasets built from approved knowledge revisions.</summary>
public sealed partial class ModelTrainingService
{
    private sealed record DatasetReceipt(string Kind, string TrainSha256, string EvaluationSha256, string? KnowledgeRevisionsSha256,
        string? DxEvaluationSha256 = null, string? FamiliesSha256 = null)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public ModelTrainingExchangeReview? Exchange { get; init; }
        public string FamilyQualification => FamiliesSha256 == null ? "Unverified" : "OperatorReviewed";
    }

    private sealed record FamilyRow(string Family, bool Evaluation, string PromptSha256, string RowSha256, string Source, string SourceRevision);
    private sealed record FamilyManifest(int SchemaVersion, IReadOnlyList<FamilyRow> Rows);
    private sealed record KnowledgeRevision(Guid KnowledgeId, string ContentSha256, bool Evaluation)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? PassageRevision { get; init; }
    }

    // Two different excerpts (or revisions) of the same article are not independent validation material.
    private string? CheckPassageSplit(CouncilKnowledgeEntry entry, bool evaluation, Dictionary<string, bool> splits)
    {
        try
        {
            if (entry.Scope != CouncilKnowledgeEntry.PassageScope) return null;
            var document = entry.Tags.Split(';', StringSplitOptions.TrimEntries)
                .FirstOrDefault(t => t.StartsWith("document:", StringComparison.Ordinal))?["document:".Length..];
            if (document is not { Length: 64 } || !document.All(Uri.IsHexDigit) ||
                entry.SourceHash.Length != 64 || !entry.SourceHash.All(Uri.IsHexDigit))
                throw new InvalidOperationException("Keep the passage's original document identity and revision.");
            foreach (var key in new[] { document, entry.SourceHash })
            {
                if (splits.TryGetValue(key, out var previous) && previous != evaluation)
                    throw new InvalidOperationException("Keep all passages of one document in the same split. Hold out a different source.");
                splits[key] = evaluation;
            }
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(document + entry.CouncilConsentFingerprint())));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.CheckPassageSplit failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
    private sealed record CheckpointFileReceipt(string FileName, string Sha256);

    /// <inheritdoc />
    public async Task<(string JobFolder, int TrainSamples, int EvalSamples)> BuildKnowledgeDatasetAsync(
        string modelKey, IReadOnlyList<ModelTrainingKnowledgeSample> samples, CancellationToken cancellationToken = default)
    {
        try
        {
            var key = ValidateTrainingModelKey(modelKey);
            if (samples is not { Count: >= 3 and <= 256 } ||
                samples.Any(sample => sample is null || sample.KnowledgeId == Guid.Empty
                    || sample.ContentSha256?.Length != 64 || string.IsNullOrWhiteSpace(sample.Prompt) || sample.Prompt.Length > 8_000)
                || samples.Count(sample => !sample.Evaluation) < 2 || samples.All(sample => !sample.Evaluation)
                || samples.Select(sample => sample.KnowledgeId).Distinct().Count() != samples.Count
                || samples.Select(sample => sample.Prompt.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != samples.Count)
                throw new InvalidOperationException("Provide 3–256 unique approved samples, including at least two training samples and one held-out evaluation sample.");

            var train = new List<string>();
            var evaluation = new List<string>();
            var provenance = new List<KnowledgeRevision>();
            var documents = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            var families = new List<FamilyRow>();
            var seenHashes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sample in samples)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = await knowledge.GetEntryAsync(sample.KnowledgeId, cancellationToken).ConfigureAwait(false);
                var hash = entry is null ? null : knowledge.InspectTrainingRevision(entry, DateTime.UtcNow).ContentSha256;
                if (entry is null || hash is null)
                    throw new InvalidOperationException($"Knowledge entry {sample.KnowledgeId} needs a current, user-verified source excerpt.");

                if (!hash.Equals(sample.ContentSha256, StringComparison.OrdinalIgnoreCase) || !seenHashes.Add(hash))
                    throw new InvalidOperationException($"Knowledge entry {sample.KnowledgeId} has changed or duplicates another selected answer.");

                var destination = sample.Evaluation ? evaluation : train;
                var line = JsonSerializer.Serialize(new ModelTrainingExample(sample.Prompt, entry.Content));
                destination.Add(line);
                families.Add(FamilyReceipt(sample.Family, sample.Evaluation, sample.Prompt, line, sample.KnowledgeId.ToString("D"), hash));
                provenance.Add(new(sample.KnowledgeId, hash, sample.Evaluation)
                    { PassageRevision = CheckPassageSplit(entry, sample.Evaluation, documents) });
            }

            RequireReviewedSplit(families);
            var folder = Path.Combine(ResolveTrainingRoot(), $"{key}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder);
            var encoding = new UTF8Encoding(false);
            var revisionsFile = Path.Combine(folder, "knowledge-revisions.json");
            await File.WriteAllTextAsync(revisionsFile, JsonSerializer.Serialize(provenance), encoding, cancellationToken).ConfigureAwait(false);
            await WritePreparedDatasetAsync(folder, train, evaluation, revisionsFile, cancellationToken, families: families).ConfigureAwait(false);
            return (folder, train.Count, evaluation.Count);
        }
        catch (OperationCanceledException exception)
        {
            logger.LogDebug(exception, "Preparing a knowledge training dataset was canceled.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning("Preparing a knowledge training dataset failed with {ExceptionType}.", exception.GetType().Name);
            throw;
        }
    }

    private string ValidateTrainingModelKey(string modelKey)
    {
        try
        {
            var key = (modelKey ?? string.Empty).Trim();
            var maximumLength = runtimePolicy.GetInt("ModelTrainingModelKeyMaximumLength");
            if (key.Length == 0 || key.Length > maximumLength || key.Any(character => !(char.IsLetterOrDigit(character) || character is '-' or '_' or '.')))
                throw new InvalidOperationException($"modelKey must have 1 to {maximumLength} letters, digits, '-', '_' or '.' (limit: runtime value ModelTrainingModelKeyMaximumLength).");
            return key;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ValidateTrainingModelKey failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private FamilyRow FamilyReceipt(string? family, bool evaluation, string prompt, string line, string source, string sourceRevision)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(family) || family.Length > 120 || string.IsNullOrWhiteSpace(sourceRevision))
                throw new InvalidOperationException("Every governed example requires a reviewed family of 1–120 characters and a source revision.");
            return CanonicalFamilyReceipt(family, evaluation, prompt, line, source, sourceRevision);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.FamilyReceipt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private FamilyRow CanonicalFamilyReceipt(string family, bool evaluation, string prompt, string line, string source, string sourceRevision)
    {
        try
        {
            return new(new NutsTaskText(family).Normalized, evaluation, new NutsTaskText(prompt).Sha256,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(line))), source, sourceRevision);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.CanonicalFamilyReceipt failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void RequireReviewedSplit(IReadOnlyList<FamilyRow> families)
    {
        try
        {
            if (families.GroupBy(x => x.Family).Any(g => g.Select(x => x.Evaluation).Distinct().Count() > 1)
                || families.DistinctBy(x => x.PromptSha256).Count() != families.Count)
                throw new InvalidOperationException("Use unique normalized prompts and keep equivalent tasks in the same family and split.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.RequireReviewedSplit failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task WritePreparedDatasetAsync(string folder, IEnumerable<string> train, IEnumerable<string> evaluation,
        string? revisionsFile, CancellationToken cancellationToken, string? dxFixtureFile = null, List<FamilyRow>? families = null,
        ModelTrainingExchangeReview? exchangeReview = null)
    {
        try
        {
            var encoding = new UTF8Encoding(false);
            string? familiesSha256 = null;
            if (families != null)
            {
                var manifest = JsonSerializer.SerializeToUtf8Bytes(new FamilyManifest(1, families));
                await File.WriteAllBytesAsync(Path.Combine(folder, "families.json"), manifest, cancellationToken).ConfigureAwait(false);
                familiesSha256 = Convert.ToHexString(SHA256.HashData(manifest));
            }
            var trainFile = Path.Combine(folder, runtimePolicy.GetString("ModelTrainingTrainFileName"));
            var evaluationFile = Path.Combine(folder, runtimePolicy.GetString("ModelTrainingEvalFileName"));
            var pendingEvaluationFile = evaluationFile + ".pending";
            await File.WriteAllLinesAsync(trainFile, train, encoding, cancellationToken).ConfigureAwait(false);
            await File.WriteAllLinesAsync(pendingEvaluationFile, evaluation, encoding, cancellationToken).ConfigureAwait(false);
            var receipt = new DatasetReceipt(dxFixtureFile is not null ? "dx-functions" : revisionsFile is null ? "identity" : "reviewed-knowledge",
                await HashTrainingFileAsync(trainFile, cancellationToken).ConfigureAwait(false),
                await HashTrainingFileAsync(pendingEvaluationFile, cancellationToken).ConfigureAwait(false),
                revisionsFile is null ? null : await HashTrainingFileAsync(revisionsFile, cancellationToken).ConfigureAwait(false),
                dxFixtureFile is null ? null : await HashTrainingFileAsync(dxFixtureFile, cancellationToken).ConfigureAwait(false), familiesSha256);
            if (exchangeReview is not null) receipt = receipt with { Kind = "learning-exchange", Exchange = exchangeReview };
            await File.WriteAllTextAsync(Path.Combine(folder, "dataset.json"), JsonSerializer.Serialize(receipt), encoding, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(pendingEvaluationFile, evaluationFile);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.WritePreparedDatasetAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<DatasetReceipt> InspectDatasetAsync(string folder, string trainFile, string evaluationFile, CancellationToken cancellationToken)
    {
        try
        {
            var receiptPath = Path.Combine(folder, "dataset.json");
            var revisionsPath = Path.Combine(folder, "knowledge-revisions.json");
            var dxFixturePath = Path.Combine(folder, "dx-evaluation.json");
            var hasRevisions = File.Exists(revisionsPath);
            var hasDxFixture = File.Exists(dxFixturePath);
            var familyPath = Path.Combine(folder, "families.json");
            var actual = new DatasetReceipt(hasDxFixture ? "dx-functions" : hasRevisions ? "reviewed-knowledge" : "identity",
                await HashTrainingFileAsync(trainFile, cancellationToken).ConfigureAwait(false),
                await HashTrainingFileAsync(evaluationFile, cancellationToken).ConfigureAwait(false),
                hasRevisions ? await HashTrainingFileAsync(revisionsPath, cancellationToken).ConfigureAwait(false) : null,
                hasDxFixture ? await HashTrainingFileAsync(dxFixturePath, cancellationToken).ConfigureAwait(false) : null,
                File.Exists(familyPath) ? await HashTrainingFileAsync(familyPath, cancellationToken).ConfigureAwait(false) : null);
            var exchangeDigest = ExchangeJobDigest(folder);
            if (!File.Exists(receiptPath))
            {
                if (exchangeDigest is not null || hasRevisions || hasDxFixture || actual.FamiliesSha256 != null)
                    throw new InvalidOperationException("Prepare the dataset again to record its reviewed split before training.");
                return actual with { Kind = "legacy-unverified" };
            }
            var prepared = await ReadProofAsync<DatasetReceipt>(receiptPath, exchangeDigest, cancellationToken).ConfigureAwait(false);
            if (exchangeDigest is not null || prepared.Exchange is not null)
            {
                if (exchangeDigest is null || hasRevisions || hasDxFixture || prepared.Exchange is not { } review ||
                    prepared != (actual with { Kind = "learning-exchange", Exchange = review }))
                    throw InvalidSplit();
                await VerifyExchangeSourceAsync(prepared, cancellationToken).ConfigureAwait(false);
                return prepared;
            }
            if (actual != prepared || hasDxFixture && hasRevisions)
                throw new InvalidOperationException("The prepared dataset or its source receipt has changed. Prepare the approved dataset again.");
            List<KnowledgeRevision>? revisions = null;
            if (hasRevisions)
            {
                revisions = await ReadProofAsync<List<KnowledgeRevision>>(revisionsPath, actual.KnowledgeRevisionsSha256, cancellationToken).ConfigureAwait(false);
                if (revisions.Count is < 3 or > 256 || revisions.Any(r => r is null || r.KnowledgeId == Guid.Empty || string.IsNullOrWhiteSpace(r.ContentSha256))
                    || revisions.DistinctBy(r => r.KnowledgeId).Count() != revisions.Count
                    || revisions.DistinctBy(r => r.ContentSha256).Count() != revisions.Count)
                    throw new InvalidOperationException("The prepared dataset is missing its reviewed source revisions.");
                var snapshotUtc = DateTime.UtcNow;
                var documents = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (var revision in revisions)
                {
                    var entry = await knowledge.GetEntryAsync(revision.KnowledgeId, cancellationToken).ConfigureAwait(false);
                    if (entry is null || knowledge.InspectTrainingRevision(entry, snapshotUtc).ContentSha256 != revision.ContentSha256 ||
                        CheckPassageSplit(entry, revision.Evaluation, documents) != revision.PassageRevision)
                        throw new InvalidOperationException($"Knowledge entry {revision.KnowledgeId} needs a current reviewed revision. Prepare the dataset again.");
                }
            }
            if (actual.FamiliesSha256 is not null)
                await ReplayFamiliesAsync(actual, familyPath, trainFile, evaluationFile, revisions, dxFixturePath, cancellationToken).ConfigureAwait(false);
            return actual;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.InspectDatasetAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task VerifyMlxEvaluationAsync(JsonObject config, JsonObject response, JsonObject verification,
        DatasetReceipt dataset, IReadOnlyList<CheckpointFileReceipt> adapterFiles, CancellationToken cancellationToken)
    {
        try
        {
            var training = config["train_dataset"]!.GetValue<string>();
            var evaluation = config["eval_dataset"]!.GetValue<string>();
            var data = Path.Combine(config["output_dir"]!.GetValue<string>(), "mlx_data");
            var examples = 0;
            await foreach (var line in File.ReadLinesAsync(evaluation, cancellationToken).ConfigureAwait(false))
                if (!string.IsNullOrWhiteSpace(line))
                    examples++;

            if (dataset.TrainSha256 != await HashTrainingFileAsync(training, cancellationToken).ConfigureAwait(false)
                || dataset.TrainSha256 != await HashTrainingFileAsync(Path.Combine(data, "train.jsonl"), cancellationToken).ConfigureAwait(false)
                || dataset.EvaluationSha256 != await HashTrainingFileAsync(evaluation, cancellationToken).ConfigureAwait(false)
                || dataset.EvaluationSha256 != await HashTrainingFileAsync(Path.Combine(data, "valid.jsonl"), cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("The MLX training or validation split changed during the attempt.");

            bool MatchesFile(string key, string name) => adapterFiles.Any(file => file.FileName == name
                && verification[key]?.GetValue<string>() == file.Sha256);
            bool MatchesLoss(string key) => verification[key]?.GetValue<double>() is double loss && double.IsFinite(loss)
                && loss >= 0 && response[key]?.GetValue<double>() == loss;
            var steps = config["max_steps"]!.GetValue<int>();
            if (response["backend"]?.GetValue<string>() != "mlx" || response["requires_independent_benchmark"]?.GetValue<bool>() != true
                || response["schedule"]?["mode"]?.GetValue<string>() != "mlx_iterations"
                || response["schedule"]?["effective_step_budget"]?.GetValue<int>() != steps
                || response["schedule_observed"]?["last_reported_step"]?.GetValue<int>() != steps
                || verification["method"]?.GetValue<string>() != "mlx_reload_and_evaluate"
                || verification["evaluator"]?.GetValue<string>() != "mlx-chat-completion-v1"
                || verification["evaluation_sha256"]?.GetValue<string>() != dataset.EvaluationSha256
                || !MatchesFile("adapter_sha256", "adapters.safetensors") || !MatchesFile("adapter_config_sha256", "adapter_config.json")
                || examples == 0 || verification["examples"]?.GetValue<int>() != examples || response["eval_examples"]?.GetValue<int>() != examples
                || verification["scored_tokens"]?.GetValue<long>() is not long tokens || tokens < examples
                || tokens > (long)examples * (config["max_sequence_length"]!.GetValue<int>() - 1)
                || verification["tokenization_sha256"]?.GetValue<string>() is not { Length: 64 } digest || !digest.All(char.IsAsciiHexDigit)
                || !MatchesLoss("baseline_eval_loss") || !MatchesLoss("eval_loss"))
                throw new InvalidOperationException("MLX validation does not match the saved adapter, data or reported scores.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.VerifyMlxEvaluationAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<string> HashTrainingFileAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, FileOptions.Asynchronous | FileOptions.SequentialScan);
            return Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.HashTrainingFileAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<IReadOnlyList<CheckpointFileReceipt>> InspectTrainingCheckpointAsync(string folder, CancellationToken cancellationToken)
    {
        try
        {
            var files = Directory.EnumerateFiles(folder)
                .Where(path => Path.GetExtension(path) is ".safetensors" or ".json" or ".model" or ".txt" or ".jinja")
                .OrderBy(path => Path.GetFileName(path), StringComparer.Ordinal);
            var receipts = new List<CheckpointFileReceipt>();
            foreach (var file in files)
                receipts.Add(new(Path.GetFileName(file), await HashTrainingFileAsync(file, cancellationToken).ConfigureAwait(false)));
            if (!receipts.Any(item => item.FileName.EndsWith(".safetensors", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("The checkpoint has no safetensors weights to verify.");
            return receipts;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.InspectTrainingCheckpointAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
