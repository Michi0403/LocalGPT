using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Replays related benchmark cases to measure transfer between tasks.</summary>
public sealed partial class ModelTrainingService
{
    private sealed record DxAnswer(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("arguments")] JsonElement Arguments);

    private readonly JsonSerializerOptions proofJson = new()
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private InvalidOperationException InvalidSplit()
    {
        try
        {
            return new("The training rows, held-out rows and reviewed sources do not agree. Prepare the dataset again.");
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.InvalidSplit failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<T> ReadProofAsync<T>(string path, string? expectedHash, CancellationToken token) where T : class
    {
        try
        {
            try
            {
                await using var file = File.OpenRead(path);
                using var digest = SHA256.Create();
                await using var input = new CryptoStream(file, digest, CryptoStreamMode.Read);
                var value = await JsonSerializer.DeserializeAsync<T>(input, proofJson, token).ConfigureAwait(false);
                if (value is null || expectedHash != null && Convert.ToHexString(digest.Hash!) != expectedHash)
                    throw InvalidSplit();
                return value;
            }
            catch (JsonException) { throw InvalidSplit(); }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ReadProofAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task ReplayFamiliesAsync(DatasetReceipt dataset, string familyPath, string trainFile, string evaluationFile,
        List<KnowledgeRevision>? revisions, string dxPath, CancellationToken token)
    {
        try
        {
            var manifest = await ReadProofAsync<FamilyManifest>(familyPath, dataset.FamiliesSha256, token).ConfigureAwait(false);
            var rows = manifest.Rows;
            if (manifest.SchemaVersion != 1 || rows.Count is < 3 or > 256 || rows.Any(row => row is null || string.IsNullOrWhiteSpace(row.Family))
                || rows.Count(row => !row.Evaluation) < 2 || !rows.Any(row => row.Evaluation))
                throw InvalidSplit();

            var fixtures = dataset.DxEvaluationSha256 is null ? null :
                await ReadProofAsync<List<DxCaseReceipt>>(dxPath, dataset.DxEvaluationSha256, token).ConfigureAwait(false);
            if (fixtures is null ? revisions?.Count != rows.Count :
                fixtures.Count != rows.Count(row => row.Evaluation)
                || fixtures.Any(f => f is null || string.IsNullOrWhiteSpace(f.Label) || f.Label.Length > 120)
                || fixtures.DistinctBy(f => f.Label.Trim(), StringComparer.OrdinalIgnoreCase).Count() != fixtures.Count)
                throw InvalidSplit();

            // Preparation preserves input order in the manifest but writes the two partitions separately.
            var descriptors = fixtures is null ? null : functions.GetFunctions().Where(f => f.AvailableToAi && f.SupportsDirectInvocation)
                .ToDictionary(f => f.Name, StringComparer.Ordinal);
            var trainingCalls = new List<DxAnswer>();
            await ReplayPartitionAsync(trainFile, dataset.TrainSha256, false).ConfigureAwait(false);
            await ReplayPartitionAsync(evaluationFile, dataset.EvaluationSha256, true).ConfigureAwait(false);
            RequireReviewedSplit(rows);

            async Task ReplayPartitionAsync(string path, string expectedHash, bool evaluation)
            {
                await using var file = File.OpenRead(path);
                using var digest = SHA256.Create();
                await using var input = new CryptoStream(file, digest, CryptoStreamMode.Read);
                using var reader = new StreamReader(input, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: false);
                var heldOut = 0;
                try
                {
                    for (var index = 0; index < rows.Count; index++)
                    {
                        token.ThrowIfCancellationRequested();
                        var row = rows[index];
                        if (row.Evaluation != evaluation) continue;
                        var line = await reader.ReadLineAsync(token).ConfigureAwait(false) ?? throw InvalidSplit();
                        var example = JsonSerializer.Deserialize<ModelTrainingExample>(line, proofJson);
                        if (example is null || string.IsNullOrWhiteSpace(example.Prompt) || example.Prompt.Length > 8000 ||
                            string.IsNullOrWhiteSpace(example.Completion) ||
                            CanonicalFamilyReceipt(row.Family, evaluation, example.Prompt, line, row.Source, row.SourceRevision) != row)
                            throw InvalidSplit();

                        if (revisions is not null)
                        {
                            var revision = revisions[index];
                            if (row.Source != revision.KnowledgeId.ToString("D") || row.SourceRevision != revision.ContentSha256
                                || revision.Evaluation != evaluation
                                || Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(example.Completion))) != revision.ContentSha256)
                                throw InvalidSplit();
                            continue;
                        }

                        // Compare the recorded call, current descriptor and held-out key without dispatching a function.
                        var call = JsonSerializer.Deserialize<DxAnswer>(example.Completion, proofJson);
                        if (call is null || call.Name != row.Source || call.Arguments.ValueKind != JsonValueKind.Object
                            || !descriptors!.TryGetValue(row.Source, out var descriptor) || descriptor.ParameterSchemaSha256 != row.SourceRevision)
                            throw InvalidSplit();
                        if (!evaluation)
                        {
                            trainingCalls.Add(call);
                            continue;
                        }

                        var fixture = fixtures![heldOut++];
                        if (fixture.Function != call.Name || fixture.SchemaHash != row.SourceRevision
                            || fixture.ExpectedResult is { } expected && (expected.ValueKind != JsonValueKind.Object
                                || !expected.EnumerateObject().Any() || !descriptor.IsReadOnly || !descriptor.SupportsAutomaticInvocation)
                            || !JsonElement.DeepEquals(fixture.Arguments, call.Arguments)
                            || trainingCalls.Any(train => train.Name == call.Name && JsonElement.DeepEquals(train.Arguments, call.Arguments)))
                            throw InvalidSplit();
                    }
                    if (await reader.ReadLineAsync(token).ConfigureAwait(false) != null || Convert.ToHexString(digest.Hash!) != expectedHash)
                        throw InvalidSplit();
                }
                catch (JsonException) { throw InvalidSplit(); }
                catch (DecoderFallbackException) { throw InvalidSplit(); }
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.ReplayFamiliesAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
