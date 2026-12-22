using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Reviews the inputs and results of local exchange training.</summary>
public sealed partial class LearningExchange
{
    private sealed record LocalReview(int Schema, string PackageId, string[] TrainingFamilies, EvaluationRow[] Evaluation);
    private sealed record EvaluationRow(string Family, string Prompt, string Completion);
    internal sealed record ReviewedRow(string Family, ModelTrainingExample Example, bool Evaluation);
    internal sealed record TrainingInputs(ModelTrainingExchangeReview Summary, List<ReviewedRow> Rows);

    internal IDisposable HoldPackage(string id)
    {
        try
        {
            return OpenPackageLock(id, exclusive: false);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.HoldPackage failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private string ReviewPath(string id)
    {
        try
        {
            if (!IsId(id)) throw new InvalidDataException("Invalid package identity.");
            return Path.Combine(Area("reviews"), id + ".json");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.ReviewPath failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal async Task CreateReviewTemplateAsync(LocalAiModelInstallation model, string id, CancellationToken token)
    {
        try
        {
            using var lease = HoldPackage(id);
            var item = await PreviewAsync(model, id, Operation.Export, null, token);
            if (model.Capabilities.Count != 0 || item.Examples is not { Rows: >= 2 and <= 255, Repeats: 0 } summary)
                throw new InvalidOperationException("Select two to 255 distinct training examples for a text checkpoint.");
            var file = ReviewPath(id);
            var pending = file + "." + Guid.NewGuid().ToString("N") + ".pending";
            var template = new LocalReview(1, id, Enumerable.Repeat("", summary.Rows).ToArray(), [new("", "", "")]);
            try
            {
                await using (var stream = new FileStream(pending, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    await JsonSerializer.SerializeAsync(stream, template, new JsonSerializerOptions(json) { WriteIndented = true }, token);
                token.ThrowIfCancellationRequested();
                File.Move(pending, file);
            }
            finally { File.Delete(pending); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.CreateReviewTemplateAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    // Only the active package contributes training rows. Nothing from the private review goes into a portable manifest.
    internal async Task<TrainingInputs> ReadTrainingInputsAsync(LocalAiModelInstallation model, string id, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            using var lease = HoldPackage(id);
            var file = ReviewPath(id);
            Check(file, false);
            var bytes = await ReadLimitedAsync(file, 16 * 1024 * 1024, token);
            var review = JsonSerializer.Deserialize<LocalReview>(bytes, json);
            if (review is not { Schema: 1, TrainingFamilies.Length: >= 2 and <= 255, Evaluation.Length: >= 1 }
                || review.PackageId != id || review.TrainingFamilies.Length + review.Evaluation.Length > 256)
                throw new InvalidOperationException("Use one family per training row and reserve independent local evaluation examples.");

            var training = new List<ModelTrainingExample>();
            var checkpoint = await CheckpointAsync(model, token);
            var item = await InspectAsync(Folder("library", id), id, model, checkpoint, true, null, token, training);
            if (RequiresTextReview(item.Package))
                throw new InvalidOperationException("Review this legacy package against the current tokenizer and templates before training.");
            if (model.Capabilities.Count != 0 || item.Examples is null || training.Count != review.TrainingFamilies.Length)
                throw new InvalidOperationException("The selected text package and its private family list must match.");

            var rows = new List<ReviewedRow>();
            var trainingFamilies = new HashSet<string>(StringComparer.Ordinal);
            var evaluationFamilies = new HashSet<string>(StringComparer.Ordinal);
            var prompts = new HashSet<string>(StringComparer.Ordinal);
            var answers = new HashSet<string>(StringComparer.Ordinal);
            var shared = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < training.Count; i++) Add(review.TrainingFamilies[i], training[i], false);
            foreach (var test in review.Evaluation)
            {
                if (test is null) throw new InvalidOperationException("Complete every evaluation row.");
                Add(test.Family, new(test.Prompt, test.Completion), true);
            }
            if (trainingFamilies.Overlaps(evaluationFamilies))
                throw new InvalidOperationException("Keep each task family entirely in training or entirely in evaluation.");

            return new(new(model.InstallationId, id, item.Package.Checkpoint, Convert.ToHexString(SHA256.HashData(bytes)),
                training.Count, review.Evaluation.Length, trainingFamilies.Count, evaluationFamilies.Count, shared.Count), rows);

            void Add(string family, ModelTrainingExample row, bool evaluation)
            {
                token.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(family) || family.Length > 120 || string.IsNullOrWhiteSpace(row.Prompt)
                    || row.Prompt.Length > 8000 || string.IsNullOrWhiteSpace(row.Completion) || row.Completion.Length > 32000)
                    throw new InvalidOperationException("Check the family, prompt and answer lengths in each example.");
                if (!prompts.Add(new NutsTaskText(row.Prompt).Sha256))
                    throw new InvalidOperationException("Use a unique normalized prompt for each training and evaluation row.");
                (evaluation ? evaluationFamilies : trainingFamilies).Add(new NutsTaskText(family).Normalized);
                var answer = new NutsTaskText(row.Completion).Sha256;
                if (!evaluation) answers.Add(answer);
                else if (answers.Contains(answer)) shared.Add(answer);
                rows.Add(new(family, row, evaluation));
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("LearningExchange.ReadTrainingInputsAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
