using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Validation.Neural;

internal sealed class DatasetReview(TestFactory factory, IDxAiFunctionJsonService json)
{
    private readonly JsonSerializerOptions web = new(JsonSerializerDefaults.Web);

    private Task<DxAiFunctionInvocationResult> Invoke(NutsNeuralPolicyService service, object body,
        CancellationToken token = default) =>
        new NutsNeuralInspectFunction(service, json).InvokeAsync(new()
        {
            Parameters = JsonSerializer.SerializeToElement(body, web)
        }, token);

    internal async Task RejectAsync(NutsNeuralPolicyService service, object body, string reason)
    {
        var result = await Invoke(service, body);
        if (result.Succeeded || result.Error?.Contains(reason, StringComparison.OrdinalIgnoreCase) != true)
            throw new InvalidDataException($"Missing dataset rejection for {reason}.");
    }

    internal async Task<string> CheckAsync(NutsNeuralPolicyService service, NutsPolicyScope scope, NutsTrainingRecipe recipe,
        IReadOnlyList<NutsDatasetSelection> dataset, bool controls = false)
    {
        var body = new { scope, recipe, dataset };
        var function = new NutsNeuralInspectFunction(service, json);
        if (function.Descriptor is not { IsReadOnly: true, SupportsAutomaticInvocation: false, AvailableToAi: false })
            throw new InvalidDataException("Dataset inspection must remain operator-only.");
        await using var db = factory.CreateDbContext();
        var counts = (db.NutsNeuralRecords.Count(), db.CouncilLearningEvidence.Count(), db.CouncilLearningDecisions.Count());
        // A proposal check must not try to reserve SQLite's single writer.
        await using var writer = await db.Database.BeginTransactionAsync();
        var result = await Invoke(service, body);
        var again = await Invoke(service, new { scope, recipe, dataset = dataset.Reverse() });
        var report = JsonSerializer.SerializeToElement(result.Value);
        if (!result.Succeeded || !again.Succeeded || !JsonElement.DeepEquals(report, JsonSerializer.SerializeToElement(again.Value)) ||
            report.GetProperty("TrainingExamples").GetInt32() != dataset.Count(x => !x.Validation) ||
            report.GetProperty("ValidationExamples").GetInt32() != dataset.Count(x => x.Validation) ||
            report.GetProperty("TrainingPasses").GetInt32() == 0 || report.GetProperty("TrainingFailures").GetInt32() == 0 ||
            report.GetProperty("Routes").GetInt32() != 2 || report.GetProperty("WorkbookProposalOnly").GetBoolean() ||
            report.GetRawText().Contains(scope.TeamKey) || report.EnumerateObject().Any(x =>
                x.Value.ValueKind == JsonValueKind.String && x.Name != "DatasetSha256" ||
                x.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object))
            throw new InvalidDataException("Dataset preview lost its split, leaked details or changed on replay.");

        if (controls)
        {
            await RejectAsync(service, new { scope, recipe, dataset, action = "train" }, "only scope");
            await RejectAsync(service, new { scope, recipe, dataset, page = 0 }, "only scope");
            await RejectAsync(service, new { scope, recipe, dataset, userConfirmed = true }, "only scope");
            await RejectAsync(service, new { scope, recipe = recipe with { Epochs = 0 }, dataset }, "epochs");
            await RejectAsync(service, new { scope, recipe, dataset = dataset.Take(2) }, "between 3");
            await RejectAsync(service, new { scope, recipe, dataset = dataset.Append(dataset[0]) }, "unique");
            await RejectAsync(service, new { scope, recipe, dataset = dataset.Where(x => !x.Validation) }, "validation family");
            await RejectAsync(service, new { scope = scope with { ProjectId = Guid.NewGuid() }, recipe, dataset }, "exact scope");
            var missingSplit = JsonSerializer.SerializeToNode(body, web)!.AsObject();
            missingSplit["dataset"]![0]!.AsObject().Remove("validation");
            await RejectAsync(service, missingSplit, "validation flag");
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try
            {
                await Invoke(service, body, cancelled.Token);
                throw new InvalidDataException("Cancelled review returned a result.");
            }
            catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
        }
        await writer.RollbackAsync();
        if (counts != (db.NutsNeuralRecords.Count(), db.CouncilLearningEvidence.Count(), db.CouncilLearningDecisions.Count()))
            throw new InvalidDataException("Review changed the policy journal, decisions or evidence.");
        return report.GetProperty("DatasetSha256").GetString()!;
    }
}
