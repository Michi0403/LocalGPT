using LocalGPT.BusinessObjects;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

// Only these fixed admission messages are suitable for the operator. Never return storage exceptions or receipt data.
/// <summary>Indicates that a NUTS training dataset failed review.</summary>
internal sealed class NutsDatasetValidationException(string message) : InvalidOperationException(message);

internal sealed record NutsDatasetReview(string DatasetSha256, int Routes, int TrainingExamples, int TrainingFamilies,
    int TrainingPasses, int TrainingFailures, int ValidationExamples, int ValidationFamilies, int ValidationPasses,
    int ValidationFailures, bool WorkbookProposalOnly,
    int TrainingWithReferences, int TrainingPassesWithReferences, int ValidationWithReferences, int ValidationPassesWithReferences);

public sealed partial class NutsNeuralPolicyService
{
    internal async Task<NutsDatasetReview> ReviewDatasetAsync(NutsPolicyScope scope, IReadOnlyList<NutsDatasetSelection> dataset,
        NutsTrainingRecipe recipe, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (!learning.Enabled)
                throw new NutsDatasetValidationException("Enable Council learning before checking a dataset.");
            ValidateScope(scope);
            await using var db = await database.CreateDbContextAsync(token).ConfigureAwait(false);
            // Keep all observations and reservations in one SQLite snapshot without reserving the writer.
            await db.Database.OpenConnectionAsync(token).ConfigureAwait(false);
            await using var snapshot = ((SqliteConnection)db.Database.GetDbConnection()).BeginTransaction(deferred: true);
            await using var read = await db.Database.UseTransactionAsync(snapshot, token).ConfigureAwait(false);
            var (rows, _) = ResolveDataset(db, scope, dataset, recipe, token);
            var (examples, training, validation, routes) = ranker.Prepare(rows, recipe, token);
            token.ThrowIfCancellationRequested();
            return new(ranker.Hash(examples), routes.Length,
                training.Length, training.DistinctBy(x => new NutsTaskText(x.Family).Normalized).Count(),
                training.Count(x => x.Passed), training.Count(x => !x.Passed),
                validation.Length, validation.DistinctBy(x => new NutsTaskText(x.Family).Normalized).Count(),
                validation.Count(x => x.Passed), validation.Count(x => !x.Passed), IsWorkbookProposal(scope),
                training.Count(x => x.ReferenceInputSha256 != null), training.Count(x => x.ReferenceInputSha256 != null && x.Passed),
                validation.Count(x => x.ReferenceInputSha256 != null), validation.Count(x => x.ReferenceInputSha256 != null && x.Passed));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralPolicyService.ReviewDatasetAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
