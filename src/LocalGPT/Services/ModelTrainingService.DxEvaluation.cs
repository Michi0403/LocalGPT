using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Records the outcome of each evaluated DX function call.</summary>
public sealed partial class ModelTrainingService
{
    private readonly JsonSerializerOptions dxEvidenceJson = new() { AllowDuplicateProperties = false };
    private sealed record DxCaseReceipt(string Label, string Function, JsonElement Arguments, JsonElement? ExpectedResult, string SchemaHash);
    private sealed record DxCaseResult(string Case, string Function, bool ExactFunction, bool ExactArguments,
        string Status, Guid? OperationId, bool EffectVerified);

    /// <inheritdoc />
    public async Task<(string JobFolder, int TrainSamples, int EvalSamples)> BuildDxDatasetAsync(
        string modelKey, IReadOnlyList<ModelTrainingDxCase> cases, CancellationToken cancellationToken = default)
    {
        try
        {
            var key = ValidateTrainingModelKey(modelKey);
            if (cases is not { Count: >= 3 and <= 256 }
                || cases.Any(item => item is null || string.IsNullOrWhiteSpace(item.Label) || item.Label.Length > 120
                    || string.IsNullOrWhiteSpace(item.Prompt) || item.Prompt.Length > 8000 || string.IsNullOrWhiteSpace(item.Function)
                    || item.Arguments.ValueKind != JsonValueKind.Object
                    || item.ExpectedResult is { } expected && (expected.ValueKind != JsonValueKind.Object
                        || !expected.EnumerateObject().Any() || !item.Evaluation))
                || cases.Select(item => item.Label.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != cases.Count
                || cases.Select(item => item.Prompt.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != cases.Count
                || cases.Count(item => !item.Evaluation) < 2 || cases.All(item => !item.Evaluation))
                throw new InvalidOperationException("Provide unique case labels and prompts, at least two training cases and one held-out case. Expected result fields are only used in held-out cases.");

            var descriptors = functions.GetFunctions().Where(item => item.AvailableToAi && item.SupportsDirectInvocation)
                .ToDictionary(item => item.Name, StringComparer.Ordinal);
            var training = new List<string>();
            var evaluation = new List<string>();
            var receipts = new List<DxCaseReceipt>();
            var families = new List<FamilyRow>();
            var trainingCases = cases.Where(item => !item.Evaluation).ToArray();
            if (cases.Where(item => item.Evaluation).Any(test => trainingCases.Any(train =>
                train.Function == test.Function && JsonElement.DeepEquals(train.Arguments, test.Arguments))))
                throw new InvalidOperationException("An evaluation case repeats an exact training function and its typed arguments.");
            foreach (var item in cases)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!descriptors.TryGetValue(item.Function, out var descriptor))
                    throw new InvalidOperationException($"Case '{item.Label}' needs the exact name of a callable DX function.");
                var preview = await functions.InvokeAsync(descriptor.Name, new DxAiFunctionInvocationRequest
                {
                    PreviewOnly = true, Parameters = item.Arguments
                }, cancellationToken).ConfigureAwait(false);
                if (!preview.Succeeded)
                    throw new InvalidOperationException($"Case '{item.Label}' did not pass the DX preview for {descriptor.Name} ({preview.Status}).");
                if (item.ExpectedResult is not null && (!descriptor.IsReadOnly || !descriptor.SupportsAutomaticInvocation
                    || preview.Value is not DxAiFunctionInvocationPreview { RequiresHumanApproval: false }))
                    throw new InvalidOperationException($"Case '{item.Label}' requires explicit approval for live execution. Leave expectedResult out to measure preview success.");

                var completion = JsonSerializer.Serialize(new DxAnswer(descriptor.Name, item.Arguments));
                var line = JsonSerializer.Serialize(new ModelTrainingExample(item.Prompt.Trim(), completion));
                families.Add(FamilyReceipt(item.Family, item.Evaluation, item.Prompt, line, descriptor.Name, preview.SchemaHash));
                if (item.Evaluation)
                {
                    evaluation.Add(line);
                    receipts.Add(new(item.Label, descriptor.Name, item.Arguments, item.ExpectedResult, preview.SchemaHash));
                }
                else
                    training.Add(line);
            }

            RequireReviewedSplit(families);
            var folder = Path.Combine(ResolveTrainingRoot(), $"{key}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(folder);
            var fixturePath = Path.Combine(folder, "dx-evaluation.json");
            await File.WriteAllTextAsync(fixturePath, JsonSerializer.Serialize(receipts), new UTF8Encoding(false), cancellationToken)
                .ConfigureAwait(false);
            await WritePreparedDatasetAsync(folder, training, evaluation, null, cancellationToken, fixturePath, families).ConfigureAwait(false);
            return (folder, training.Count, evaluation.Count);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.BuildDxDatasetAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<JsonNode?> EvaluateDxTrainingAsync(string fixturePath, string outputFolder, CancellationToken cancellationToken)
    {
        try
        {
            var path = Path.Combine(outputFolder, "dx-generations.json");
            try
            {
                var fixtures = JsonSerializer.Deserialize<List<DxCaseReceipt>>(
                    await File.ReadAllTextAsync(fixturePath, cancellationToken).ConfigureAwait(false), dxEvidenceJson)
                    ?? throw new InvalidOperationException("The prepared job has no DX answer key.");
                var generations = JsonSerializer.Deserialize<Dictionary<string, string?[]>>(
                    await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false), dxEvidenceJson);
                if (generations is null || !generations.TryGetValue("base", out var baseline) || baseline.Length != fixtures.Count
                    || !generations.TryGetValue("adapter", out var adapter) || adapter.Length != fixtures.Count)
                    throw new InvalidOperationException("The trainer did not produce both sets of held-out DX generations.");
                var baseResults = new List<DxCaseResult>();
                var adapterResults = new List<DxCaseResult>();
                for (var index = 0; index < fixtures.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    baseResults.Add(await VerifyDxCaseAsync(fixtures[index], baseline[index], cancellationToken).ConfigureAwait(false));
                    adapterResults.Add(await VerifyDxCaseAsync(fixtures[index], adapter[index], cancellationToken).ConfigureAwait(false));
                }
                return JsonSerializer.SerializeToNode(new { baseline = baseResults, adapter = adapterResults },
                    new JsonSerializerOptions(JsonSerializerDefaults.Web));
            }
            finally
            {
                File.Delete(path);
            }
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.EvaluateDxTrainingAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    private async Task<DxCaseResult> VerifyDxCaseAsync(DxCaseReceipt fixture, string? generated, CancellationToken cancellationToken)
    {
        try
        {
            var evidence = new DxCaseResult(fixture.Label, fixture.Function, false, false, "invalid_tool_call", null, false);
            if (generated is null)
                return evidence with { Status = "prompt_over_context_limit" };
            JsonElement call;
            try
            {
                call = JsonSerializer.Deserialize<JsonElement>(generated, dxEvidenceJson);
            }
            catch (JsonException)
            {
                return evidence;
            }
            if (call.ValueKind != JsonValueKind.Object || call.EnumerateObject().Count() != 2
                || !call.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String
                || !call.TryGetProperty("arguments", out var arguments) || arguments.ValueKind != JsonValueKind.Object)
                return evidence;
            if (name.GetString() != fixture.Function)
                return evidence with { Status = "wrong_function" };
            evidence = evidence with { ExactFunction = true };
            if (!JsonElement.DeepEquals(arguments, fixture.Arguments))
                return evidence with { Status = "wrong_arguments" };
            evidence = evidence with { ExactArguments = true };

            var check = await functions.InvokeAsync(fixture.Function, new DxAiFunctionInvocationRequest
            {
                Parameters = fixture.Arguments, PreviewOnly = true, AutomaticInvocation = fixture.ExpectedResult is not null
            }, cancellationToken).ConfigureAwait(false);
            if (!check.Succeeded || check.Value is not DxAiFunctionInvocationPreview preview)
                return evidence with { Status = check.Status };
            if (check.SchemaHash != fixture.SchemaHash)
                return evidence with { Status = "schema_changed" };
            if (fixture.ExpectedResult is not { } expected)
                return evidence with { Status = "preview_passed" };
            if (!preview.IsReadOnly || preview.RequiresHumanApproval)
                return evidence with { Status = "approval_required" };

            // Dispatch the reviewed arguments after the model produces the exact typed call.
            var result = await functions.InvokeAsync(fixture.Function, new DxAiFunctionInvocationRequest
            {
                Parameters = fixture.Arguments, AutomaticInvocation = true, ExpectedPreviewFingerprint = preview.PreviewFingerprint
            }, cancellationToken).ConfigureAwait(false);
            if (result.HandlerDispatched != true || !result.Succeeded)
                return evidence with { Status = result.Status, OperationId = result.OperationId };
            var actual = JsonSerializer.SerializeToElement(result.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var verified = actual.ValueKind == JsonValueKind.Object && expected.EnumerateObject().All(field =>
                actual.TryGetProperty(field.Name, out var value) && JsonElement.DeepEquals(field.Value, value));
            return evidence with { Status = verified ? "effect_verified" : "effect_mismatch", EffectVerified = verified, OperationId = result.OperationId };
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("ModelTrainingService.VerifyDxCaseAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
