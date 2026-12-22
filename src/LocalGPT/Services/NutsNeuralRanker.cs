using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>A one-hot provider route and revision selects an input row. A tanh hidden layer and sigmoid output
/// estimate the probability of passing the scope's objective evaluator. Training minimizes binary cross entropy.</summary>
public sealed class NutsNeuralRanker(ILogger<NutsNeuralRanker> diagnosticLogger)
{
    internal string Hash<T>(T value)
    {
        try
        {
            return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralRanker.Hash failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal (NutsTrainingExample[] Examples, NutsTrainingExample[] Training, NutsTrainingExample[] Validation,
        NutsRouteRevision[] Routes) Prepare(IReadOnlyList<NutsTrainingExample> rows, NutsTrainingRecipe recipe,
        CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (recipe.HiddenUnits is < 1 or > 64 || recipe.Epochs is < 1 or > 1000 ||
                !double.IsFinite(recipe.LearningRate) || recipe.LearningRate is <= 0 or > 1 ||
                (long)recipe.Epochs * recipe.HiddenUnits * rows.Count > 64_000_000)
                throw new NutsDatasetValidationException("Choose 1–64 hidden units, 1–1000 epochs and a learning rate in (0, 1].");
            var examples = rows.OrderBy(x => x.EvidenceId, StringComparer.Ordinal).ToArray();
            if (examples.Length == 0 || examples.Any(x => string.IsNullOrWhiteSpace(x.EvidenceId) || string.IsNullOrWhiteSpace(x.Family) || x.RunId == Guid.Empty ||
                string.IsNullOrWhiteSpace(x.Route.RouteKey) || string.IsNullOrWhiteSpace(x.Route.ModelRevision) ||
                !IsDigest(x.PromptSha256) || !IsDigest(x.SourceSha256) || string.IsNullOrWhiteSpace(x.EvidenceKind)) ||
                examples.DistinctBy(x => x.EvidenceId).Count() != examples.Length)
                throw new NutsDatasetValidationException("Each example needs unique, attributable, revision-bound objective evidence.");
            if (examples.GroupBy(x => new NutsTaskText(x.Family).Normalized).Any(g => g.Select(x => x.Validation).Distinct().Count() > 1) ||
                examples.GroupBy(x => x.PromptSha256, StringComparer.OrdinalIgnoreCase).Any(g => g.Select(x => new NutsTaskText(x.Family).Normalized).Distinct().Count() > 1) ||
                examples.GroupBy(x => (x.RunId, x.Route)).Any(g => g.Count() > 1))
                throw new NutsDatasetValidationException("Keep each task family and its equivalent wordings in one split, with one outcome per Council run and route.");
            var training = examples.Where(x => !x.Validation).ToArray();
            var validation = examples.Where(x => x.Validation).ToArray();
            var routes = training.Select(x => x.Route).Distinct().OrderBy(x => x.RouteKey, StringComparer.Ordinal)
                .ThenBy(x => x.ModelRevision, StringComparer.Ordinal).ToArray();
            if (validation.Length == 0 || training.Select(x => x.Passed).Distinct().Count() != 2 || routes.Length < 2 ||
                validation.Any(x => !routes.Contains(x.Route)) || routes.Select(x => x.RouteKey).Distinct(StringComparer.OrdinalIgnoreCase).Count() != routes.Length)
                throw new NutsDatasetValidationException("Training needs two exact routes, observed passes and failures, and a separate validation family on known revisions.");

            return (examples, training, validation, routes);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralRanker.Prepare failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal NutsTrainedPolicy Train(NutsPolicyScope scope, IReadOnlyList<NutsTrainingExample> rows,
        NutsTrainingRecipe recipe, CancellationToken token)
    {
        try
        {
            var (examples, training, validation, routes) = Prepare(rows, recipe, token);
            var indices = routes.Select((route, index) => (route, index)).ToDictionary(x => x.route, x => x.index);
            var random = new Random(recipe.Seed);
            var input = routes.Select(_ => Enumerable.Range(0, recipe.HiddenUnits).Select(_ => random.NextDouble() - .5).ToArray()).ToArray();
            var bias = new double[recipe.HiddenUnits];
            var output = Enumerable.Range(0, recipe.HiddenUnits).Select(_ => random.NextDouble() - .5).ToArray();
            double intercept = 0;
            var hidden = new double[bias.Length];
            for (int epoch = 0; epoch < recipe.Epochs; epoch++)
            {
                foreach (var example in training)
                {
                    token.ThrowIfCancellationRequested();
                    var row = input[indices[example.Route]];
                    var error = Predict(row, bias, output, intercept, hidden) - (example.Passed ? 1 : 0);
                    for (int h = 0; h < hidden.Length; h++)
                    {
                        var delta = recipe.LearningRate * error * output[h] * (1 - hidden[h] * hidden[h]);
                        row[h] -= delta;
                        bias[h] -= delta;
                        output[h] -= recipe.LearningRate * error * hidden[h];
                    }
                    intercept -= recipe.LearningRate * error;
                }
            }
            var weights = new NutsRankerWeights(input, bias, output, intercept);
            double loss = validation.Average(x =>
            {
                var probability = Predict(input[indices[x.Route]], bias, output, intercept, hidden);
                return -Math.Log(Math.Max(1e-15, x.Passed ? probability : 1 - probability));
            });
            return new(1, scope, Hash(examples), recipe, examples, routes, weights, loss);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralRanker.Train failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal IReadOnlyDictionary<string, double> Score(NutsTrainedPolicy policy, IReadOnlyList<NutsRouteRevision> routes)
    {
        try
        {
            if (policy.SchemaVersion != 1 || routes.Count != policy.Routes.Count || !routes.ToHashSet().SetEquals(policy.Routes))
                throw new InvalidOperationException("The selected routes or revisions differ from this policy's training scope.");
            var w = policy.Weights;
            var hidden = new double[w.HiddenBias.Length];
            return policy.Routes.Select((route, i) => (route.RouteKey, Score: Predict(w.Input[i], w.HiddenBias, w.Output, w.OutputBias, hidden)))
                .ToDictionary(x => x.RouteKey, x => x.Score, StringComparer.Ordinal);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralRanker.Score failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    internal bool IsDigest(string? hash)
    {
        try
        {
            return hash is { Length: 64 } && hash.All(Uri.IsHexDigit);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralRanker.IsDigest failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private double Predict(double[] input, double[] bias, double[] output, double intercept, double[] hidden)
    {
        try
        {
            double logit = intercept;
            for (int h = 0; h < hidden.Length; h++)
            {
                hidden[h] = Math.Tanh(input[h] + bias[h]);
                logit += output[h] * hidden[h];
            }
            return 1 / (1 + Math.Exp(-logit));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            diagnosticLogger.LogError("NutsNeuralRanker.Predict failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
