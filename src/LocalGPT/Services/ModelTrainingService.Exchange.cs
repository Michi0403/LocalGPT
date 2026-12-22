using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Connects model training with reviewed exchange datasets.</summary>
public sealed partial class ModelTrainingService
{
    private LearningExchange Exchange => exchange ?? throw new InvalidOperationException("The learning exchange is unavailable.");
    private sealed record ExchangeDataset(List<string> Train, List<string> Evaluation, List<FamilyRow> Families);

    private LocalAiModelInstallation ExchangeModel(string installationId)
    {
        try
        {
            var model = runtime.GetInstalledModels().SingleOrDefault(m => m.InstallationId == installationId);
            if (model is null || string.IsNullOrWhiteSpace(installationId) || GetCheckpointProblem(model.LocalPath, model) is not null)
                throw new InvalidOperationException("Select the original registered text checkpoint with local safetensors weights.");
            return model;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ExchangeModel failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void RequireExchangeBase(ModelTrainingExchangeReview review, TrainingBaseReceipt source, string baseFolder)
    {
        try
        {
            var model = ExchangeModel(review.InstallationId);
            if (source.InstallationId != review.InstallationId || source.ModelId != model.ModelId ||
                source.CheckpointRevision != model.Revision || !platform.PathsEqual(model.LocalPath, baseFolder))
                throw new InvalidOperationException("Use the exact checkpointInstallationId from the learning exchange review.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.RequireExchangeBase failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<LearningExchange.TrainingInputs> ReadExchangeAsync(string installationId, string packageId, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            try
            {
                return await Exchange.ReadTrainingInputsAsync(ExchangeModel(installationId), packageId, token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or DecoderFallbackException)
            {
                throw new InvalidOperationException("Check the active example package, checkpoint and private review file.");
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ReadExchangeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<ModelTrainingExchangeReview> ReviewExchangeAsync(string installationId, string packageId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return (await ReadExchangeAsync(installationId, packageId, cancellationToken).ConfigureAwait(false)).Summary;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ReviewExchangeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<ExchangeDataset> ExchangeRowsAsync(ModelTrainingExchangeReview review, CancellationToken token)
    {
        try
        {
            var inputs = await ReadExchangeAsync(review.InstallationId, review.PackageId, token).ConfigureAwait(false);
            if (inputs.Summary != review) throw InvalidSplit();
            var result = new ExchangeDataset([], [], []);
            foreach (var row in inputs.Rows)
            {
                token.ThrowIfCancellationRequested();
                var line = JsonSerializer.Serialize(row.Example);
                var target = row.Evaluation ? result.Evaluation : result.Train;
                target.Add(line);
                result.Families.Add(FamilyReceipt(row.Family, row.Evaluation, row.Example.Prompt, line,
                    row.Evaluation ? "local-evaluation" : "exchange-package",
                    row.Evaluation ? review.ReviewSha256 : review.PackageId));
            }
            RequireReviewedSplit(result.Families);
            return result;
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ExchangeRowsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<string> PrepareExchangeAsync(ModelTrainingExchangeReview review, bool consent, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!consent) throw new InvalidOperationException("Review each example and confirm the private dataset copy.");
            cancellationToken.ThrowIfCancellationRequested();
            using var lease = Exchange.HoldPackage(review.PackageId);
            var data = await ExchangeRowsAsync(review, cancellationToken).ConfigureAwait(false);
            var root = ResolveTrainingRoot();
            CheckExchangePath(root);
            var trainFile = runtimePolicy.GetString("ModelTrainingTrainFileName");
            var evalFile = runtimePolicy.GetString("ModelTrainingEvalFileName");
            var members = new[] { trainFile, evalFile, evalFile + ".pending", "families.json", "dataset.json", "attempts" };
            if (members.Any(m => string.IsNullOrWhiteSpace(m) || m is "." or ".." || m.IndexOfAny(['/', '\\', ':']) >= 0)
                || members.Distinct(StringComparer.OrdinalIgnoreCase).Count() != members.Length)
                throw new InvalidOperationException("Use separate file names within the training job folder.");
            Directory.CreateDirectory(root);
            if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0) throw InvalidSplit();
            var stage = Path.Combine(root, ".exchange-pending-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(stage);
            try
            {
                await WritePreparedDatasetAsync(stage, data.Train, data.Evaluation, null, cancellationToken,
                    families: data.Families, exchangeReview: review).ConfigureAwait(false);
                // The ordinary DX approval includes jobFolder. Its final component commits to the complete dataset receipt.
                var digest = await HashTrainingFileAsync(Path.Combine(stage, "dataset.json"), cancellationToken).ConfigureAwait(false);
                var staged = await ReadProofAsync<DatasetReceipt>(Path.Combine(stage, "dataset.json"), digest, cancellationToken).ConfigureAwait(false);
                if (staged.Exchange != review || staged.Kind != "learning-exchange") throw InvalidSplit();
                VerifyExchangeRows(staged, data, cancellationToken);
                var folder = Path.Combine(root, ExchangeJobName(digest));
                cancellationToken.ThrowIfCancellationRequested();
                if (Directory.Exists(folder))
                {
                    CheckExchangePath(folder);
                    var existing = await InspectDatasetAsync(folder, Path.Combine(folder, trainFile),
                        Path.Combine(folder, evalFile), cancellationToken).ConfigureAwait(false);
                    if (existing.Exchange != review) throw InvalidSplit();
                }
                else Directory.Move(stage, folder);
                return folder;
            }
            finally
            {
                if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.PrepareExchangeAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void CheckExchangePath(string path)
    {
        try
        {
            var userRoot = Path.GetFullPath(paths.GetLayout().UserDataRoot);
            if (!platform.IsSameOrDescendantPath(userRoot, path) || platform.PathsEqual(userRoot, path))
                throw InvalidSplit();
            for (var entry = new DirectoryInfo(path); entry is not null; entry = entry.Parent)
            {
                if (entry.LinkTarget is not null || entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw InvalidSplit();
                if (platform.PathsEqual(entry.FullName, userRoot)) return;
            }
            throw InvalidSplit();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.CheckExchangePath failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ExchangeJobName(string digest)
    {
        try
        {
            return $"exchange-v1-{digest}";
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ExchangeJobName failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string? ExchangeJobDigest(string folder)
    {
        try
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            if (name.Length <= 64 || !name.Equals(ExchangeJobName(name[^64..]), StringComparison.OrdinalIgnoreCase)) return null;
            return name[^64..].ToUpperInvariant();
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ExchangeJobDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task VerifyExchangeSourceAsync(DatasetReceipt dataset, CancellationToken token)
    {
        try
        {
            var data = await ExchangeRowsAsync(dataset.Exchange!, token).ConfigureAwait(false);
            VerifyExchangeRows(dataset, data, token);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.VerifyExchangeSourceAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private void VerifyExchangeRows(DatasetReceipt dataset, ExchangeDataset data, CancellationToken token)
    {
        try
        {
            var families = JsonSerializer.SerializeToUtf8Bytes(new FamilyManifest(1, data.Families));
            if (dataset.FamiliesSha256 != Convert.ToHexString(SHA256.HashData(families)) ||
                dataset.TrainSha256 != HashLines(data.Train) || dataset.EvaluationSha256 != HashLines(data.Evaluation))
                throw InvalidSplit();

            string HashLines(List<string> lines)
            {
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                foreach (var line in lines)
                {
                    token.ThrowIfCancellationRequested();
                    hash.AppendData(Encoding.UTF8.GetBytes(line + Environment.NewLine));
                }
                return Convert.ToHexString(hash.GetHashAndReset());
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.VerifyExchangeRows failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
