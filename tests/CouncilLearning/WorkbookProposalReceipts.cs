using System.Reflection;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using LocalGPT.Services.OneWire;
using Microsoft.Extensions.DependencyInjection;

internal static class WorkbookProposalReceipts
{
    internal static async Task VerifyAsync(TestFactory factory, CouncilLearningCandidateService learning)
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        const string evaluator = "acorn.workbook.proposal-envelope";
        const string typed = "acorn.workbook.typed-cells";
        const string balance = "acorn.workbook.balance-v1";
        var scope = new NutsPolicyScope("Workbook QA", "Writer", Guid.NewGuid(), Guid.NewGuid(), evaluator, "1");
        var policy = new AcornWorkbookPolicy();
        var parse = typeof(AcornWorkbookPolicy).GetMethod("TryReadResultCandidate", members)!;
        var bind = typeof(AcornWorkbookPolicy).GetMethod("TryBindWorksheetName", members)!;
        var proposed = JsonSerializer.SerializeToElement(new { sheetName = "SeedInventory",
            rows = new object[][] { ["Variety", "Available"], ["Aster", 11], ["Poppy", 14], ["Total", new { sum = "B2:B3" }] } });
        void Bind(JsonElement context, bool allowed, string expected = "SeedInventory")
        {
            object?[] parameters = [context, proposed, null];
            if ((bool)bind.Invoke(policy, parameters)! != allowed ||
                allowed && (parameters[2] is not JsonElement result || result.GetProperty("sheetName").GetString() != expected ||
                    result.GetProperty("rows").GetRawText() != proposed.GetProperty("rows").GetRawText()))
                throw new InvalidOperationException("The worksheet binding changed a typed cell, ignored a name or accepted invalid context.");
        }
        Bind(JsonSerializer.SerializeToElement(new { WorkbookTitle = "Separate document title" }), true);
        Bind(JsonSerializer.SerializeToElement(new { ExactWorksheetName = "Seed inventory" }), true, "Seed inventory");
        foreach (object? invalid in new object?[] { null, 2, " ", "a/b", "'sheet", "tab\tname", new string('a', 32) })
            Bind(JsonSerializer.SerializeToElement(new { ExactWorksheetName = invalid }), false);
        using var duplicate = JsonDocument.Parse("""{"ExactWorksheetName":"A","ExactWorksheetName":"B"}""");
        Bind(duplicate.RootElement, false);
        var invalidSheet = JsonSerializer.SerializeToElement(new { sheetName = "A/B", rows = new[] { new[] { 1 } } });
        if ((bool)bind.Invoke(policy, [JsonSerializer.SerializeToElement(new { }), invalidSheet, null])! ||
            !(bool)bind.Invoke(policy, [JsonSerializer.SerializeToElement(new { ExactWorksheetName = "A B" }), invalidSheet, null])!)
            throw new InvalidOperationException("Validate the final worksheet name after applying the operator's override.");
        var submit = typeof(AcornWorkbookPolicy).GetMethod("CanSubmitCells", members)!;
        bool CanSubmit(params object?[][] rows) =>
            (bool)submit.Invoke(policy, [JsonSerializer.SerializeToElement(new { sheetName = "Test", rows })])!;
        if (!(bool)submit.Invoke(policy, [proposed])! || !CanSubmit([true, null, "001", "🍂"], [1, 2], [3, 4], [new { sum = "A2:B3" }]) ||
            !CanSubmit([new { sum = "A2:A2" }], [2]) || CanSubmit([null, " "]) ||
            CanSubmit(["\u0001"]) || CanSubmit([new string('a', 32768)]) || CanSubmit([1234567890123456m]) ||
            CanSubmit([new { formula = "B2:B3" }]) || CanSubmit([new { sum = "A1:A1", extra = true }]) ||
            CanSubmit([new[] { 1, 2 }]) || CanSubmit([1], [new { sum = "A1:A1" }], [new { sum = "A2:A2" }]) ||
            CanSubmit(Enumerable.Repeat(Enumerable.Repeat<object?>(1, 64).ToArray(), 129).ToArray()))
            throw new InvalidDataException("A typed workbook cell was misclassified before review.");
        foreach (var range in new[] { "A1:A1", "B2:B4", "A2:B3", "B2:B2", "A3:A2", "a2:a3", "A02:A3",
            "A2:A257", "BM2:BM3", "$A$2:$A$3", "A2", "A2:A3:A4", "Sheet!A2:A3", "A2:A3\0" })
            if (CanSubmit(["header"], [1, true], [2], [new { sum = range }]))
                throw new InvalidDataException("An invalid or nonnumeric SUM range reached review.");
        Console.WriteLine("Passed typed workbook cell, bounded range, forward reference and rejected SUM checks.");
        Console.WriteLine("Passed exact worksheet name, legacy title, typed SUM and invalid binding checks.");
        var observe = typeof(CouncilLearningCandidateService).GetMethod("ObserveWorkbookProposalAsync", members)!;
        var workbookFlag = typeof(MultiModelCouncilRequest).GetProperty("PrepareVerifiedWorkbook", members)!;
        var dataset = new List<NutsDatasetSelection>();
        var cellDataset = new List<NutsDatasetSelection>();
        string[] texts = ["""{ "sheetName":"Inventory", "rows":[["Oak",3]] }""", "Cells are ready.",
            """{ "sheetName":"Hours", "rows":[["Mon",8]] }""",
            """{ "sheetName":"Costs", "rows":[["Cost"],[2],[{"sum":"A1:A2"}]] }"""];
        bool Accepts(string answer) => (bool)parse.Invoke(policy, [new MultiModelCouncilResult { FinalAnswer = answer }, null])!;
        if (!Accepts($"``` JSON  \r\n{texts[0]}\r\n  ```") || Accepts("```json\n```") ||
            Accepts($"```python\n{texts[0]}\n```") || Accepts($"Here is the result\n{texts[0]}") ||
            Accepts($"```json\n{texts[0]}\n```\n```json\n{texts[2]}\n```"))
            throw new InvalidDataException("A workbook proposal must be one complete object or one unambiguous JSON fence.");
        for (var index = 0; index < texts.Length; index++)
        {
            var model = index is 1 or 3 ? "B" : "A";
            var route = new ProviderModelReference { ModelName = model, ProviderName = "Fixture", Endpoint = "http://localhost:3001",
                IsReachable = true, RevisionDigest = "tested-" + model };
            var step = new MultiModelCouncilStep { Role = scope.Role, Phase = "Consensus", ModelName = route.SelectionKey,
                ProviderName = route.ProviderName, ProviderEndpoint = route.Endpoint, ProviderModelName = model,
                VisibleContent = texts[index], CompletedAtUtc = DateTime.UtcNow };
            // Only the first provider received a document on its single successful transmission.
            if (index != 3)
            {
                step.ProjectContext = new CouncilContextReceipt("enabled", [], [
                    new(400, "failed", [Guid.NewGuid()]) { InputConditionsSha256 = new string('B', 64) },
                    new(200, "accepted", index == 1 ? [] : [Guid.NewGuid()]) { InputConditionsSha256 = new string('A', 64) }
                ]);
                if (index == 2) step.ProjectContext.OllamaResponses.Add(new(200, "retry", [Guid.NewGuid()])
                    { InputConditionsSha256 = new string('C', 64) });
            }
            var run = new MultiModelCouncilResult { RunId = Guid.NewGuid(), ProjectId = scope.ProjectId,
                ProjectRevisionId = scope.ProjectRevisionId, CouncilTeamKey = scope.TeamKey, ModelSelections = [route],
                Steps = [step], FinalAnswer = step.VisibleContent };
            var family = "workbook-fixture-" + index;
            var request = new MultiModelCouncilRequest { Prompt = family, SaveToMemory = true };
            object?[] parsed = [run, null];
            bool? cellsAccepted = (bool)parse.Invoke(policy, parsed)! ? (bool)submit.Invoke(policy, [parsed[1]])! : null;
            Task Observe() => (Task)observe.Invoke(learning, [request, run, cellsAccepted, CancellationToken.None])!;
            if (index == 0)
            {
                await Observe();
                workbookFlag.SetValue(request, true);
                request.SaveToMemory = false;
                await Observe();
                request.SaveToMemory = true;
                run.Steps.Add(step);
                await Observe();
                run.Steps.RemoveAt(1);
                step.Error = "Provider failed";
                await Observe();
                step.Error = null;
                if ((await learning.GetEvidenceAsync()).Any(row => row.RunId == run.RunId))
                    throw new InvalidOperationException("An unconsented, ambiguous or failed workbook proposal was attributed.");
            }
            workbookFlag.SetValue(request, true);
            await Observe();
            await Observe();
            var receipts = (await learning.GetEvidenceAsync()).Where(row => row.RunId == run.RunId).ToArray();
            var receipt = receipts.Single(row => row.Evaluator == evaluator);
            if (receipts.Any(row => row.ExecutionConditionsSha256 != (index == 0 ? new string('A', 64) : null)))
                throw new InvalidDataException("Acorn misattributed a reference to a failed, empty or ambiguous transmission.");
            if (receipt.Passed != (index != 1) || receipt.ModelRevision != route.RevisionDigest || receipt.RouteKey != route.SelectionKey)
                throw new InvalidOperationException("The workbook handoff parser's verdict was lost or assigned to another model.");
            dataset.Add(new(receipt.Id, family, index == 2));
            var cells = receipts.SingleOrDefault(row => row.Evaluator == typed);
            if (index == 1)
            {
                if (cells is not null) throw new InvalidDataException("A malformed envelope received a cell verdict.");
                continue;
            }
            if (cells is null || cells.Passed != (index != 3) || cells.EvaluatorRevision != "1" ||
                cells.SourceSha256 != receipt.SourceSha256 || cells.ModelRevision != receipt.ModelRevision ||
                cells.RouteKey != receipt.RouteKey || cells.CandidateId == receipt.CandidateId)
                throw new InvalidDataException("Typed cell and envelope evidence were lost, conflated or misattributed.");
            cellDataset.Add(new(cells.Id, family, index == 2));
        }
        var training = new NutsNeuralPolicyService(factory, learning, new NutsNeuralRanker(), new NutsTransferEvaluation(), new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider());
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        var jsonType = typeof(NutsNeuralPolicyService).Assembly.GetType("LocalGPT.Services.Helpers.DxAiFunctionJsonService", true)!;
        var json = (IDxAiFunctionJsonService)ActivatorUtilities.CreateInstance(services, jsonType);
        var function = new NutsNeuralPolicyFunction(training, json);
        var inspect = new NutsNeuralInspectFunction(training, json);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        DxAiFunctionInvocationRequest TrainingRequest(NutsPolicyScope scope, List<NutsDatasetSelection> dataset) =>
            new() { RequestedBy = "Workbook QA", OperationId = Guid.NewGuid(),
            Parameters = JsonSerializer.SerializeToElement(new { action = "train", scope, dataset,
                recipe = new NutsTrainingRecipe(3, 5, .1, 25) }, options) };
        Task<DxAiFunctionInvocationResult> ReviewAsync(NutsPolicyScope target, List<NutsDatasetSelection> selection) =>
            inspect.InvokeAsync(new()
            {
                Parameters = JsonSerializer.SerializeToElement(new { scope = target, dataset = selection,
                    recipe = new NutsTrainingRecipe(3, 5, .1, 25) }, options)
            });
        var cellScope = scope with { Evaluator = typed };
        var mixed = TrainingRequest(cellScope, [dataset[0], .. cellDataset.Skip(1)]);
        mixed.UserConfirmed = true;
        var rejected = await function.InvokeAsync(mixed);
        if (rejected.Succeeded || rejected.Error?.Contains("exact scope", StringComparison.Ordinal) != true)
            throw new InvalidDataException("Cell training accepted a structure-only observation.");
        var balanceScope = scope with { Evaluator = balance };
        var movements = await BalanceReceiptsAsync(balanceScope, learning, policy);
        var balanceDataset = movements.Take(3).ToList();
        async Task RejectBalanceAsync(List<NutsDatasetSelection> selection, string reason)
        {
            var preview = await ReviewAsync(balanceScope, selection);
            if (preview.Succeeded || preview.Error?.Contains(reason, StringComparison.Ordinal) != true)
                throw new InvalidDataException("Review accepted an invalid or overlapping movement dataset.");
            var attempted = TrainingRequest(balanceScope, selection);
            attempted.UserConfirmed = true;
            var response = await function.InvokeAsync(attempted);
            if (response.Succeeded || response.Error?.Contains(reason, StringComparison.Ordinal) != true)
                throw new InvalidDataException("A mixed or leaking balance dataset was not rejected as expected. " + response.Error);
        }
        await RejectBalanceAsync([cellDataset[0], .. balanceDataset.Skip(1)], "exact scope");
        await RejectBalanceAsync([.. balanceDataset, movements[3]], "same stock movements");
        var revisions = new HashSet<string>();
        foreach (var (target, examples) in new[] { (scope, dataset), (cellScope, cellDataset), (balanceScope, balanceDataset) })
        {
            await using var audit = factory.CreateDbContext();
            var before = await audit.NutsNeuralRecords.CountAsync();
            var preview = await ReviewAsync(target, examples);
            var report = JsonSerializer.SerializeToElement(preview.Value);
            if (!preview.Succeeded || !report.GetProperty("WorkbookProposalOnly").GetBoolean() ||
                report.GetProperty("TrainingWithReferences").GetInt32() != (target == balanceScope ? 0 : 1) ||
                report.GetProperty("TrainingPassesWithReferences").GetInt32() != (target == balanceScope ? 0 : 1) ||
                report.GetProperty("ValidationWithReferences").GetInt32() != 0 ||
                report.GetProperty("TrainingExamples").GetInt32() != examples.Count(x => !x.Validation) ||
                report.GetProperty("ValidationExamples").GetInt32() != examples.Count(x => x.Validation) ||
                await audit.NutsNeuralRecords.CountAsync() != before)
                throw new InvalidOperationException("Dataset inspection changed workbook history or overstated the result.");
            var command = TrainingRequest(target, examples);
            if ((await function.InvokeAsync(command)).Succeeded)
                throw new InvalidOperationException("Workbook training ran without approval.");
            command.UserConfirmed = true;
            var result = await function.InvokeAsync(command);
            if (!result.Succeeded || result.Value is not JsonElement value || value.GetProperty("Status").GetString() != "Trained candidate" ||
                value.GetProperty("DatasetSha256").GetString() != report.GetProperty("DatasetSha256").GetString() ||
                !revisions.Add(value.GetProperty("Revision").GetString()!))
                throw new InvalidOperationException("The workbook receipts did not train distinct NUTS candidates. " + result.Error);
            var inspection = await inspect.InvokeAsync(new()
            {
                Parameters = JsonSerializer.SerializeToElement(new { scope = target, policy = value.GetProperty("Revision") }, options)
            });
            if (!inspection.Succeeded) throw new InvalidDataException(inspection.Error);
            var details = JsonSerializer.SerializeToElement(inspection.Value);
            var assisted = details.GetProperty("Examples").EnumerateArray()
                .Where(row => row.TryGetProperty("ReferenceInputSha256", out _)).ToArray();
            if (assisted.Length != (target == balanceScope ? 0 : 1) ||
                assisted.Any(row => row.GetProperty("ReferenceInputSha256").GetString() != new string('A', 64)))
                throw new InvalidDataException("NUTS lost the reference input or counted an unassisted workbook example.");
            if (details.GetProperty("ExampleCount").GetInt32() != examples.Count ||
                details.GetProperty("Target").GetString()!.Contains("SUM range", StringComparison.Ordinal) != (target == cellScope) ||
                details.GetProperty("Target").GetString()!.Contains("stock movements", StringComparison.Ordinal) != (target == balanceScope) ||
                details.GetProperty("Examples").EnumerateArray().Any(row =>
                    row.TryGetProperty("WorkbookMovementsSha256", out _) != (target == balanceScope)) ||
                !details.GetProperty("ProvenanceCurrent").GetBoolean())
                throw new InvalidDataException("Workbook inspection mixed evaluator targets or lost the dataset provenance.");
            var candidate = (await learning.GetCandidatesAsync()).Single(c =>
                c.Evidence.Any(row => row.Evaluator == target.Evaluator && row.Passed == false));
            var history = (Task)typeof(NutsNeuralPolicyService).GetMethod("GetCandidateInterventionsAsync", members)!
                .Invoke(training, [candidate, CancellationToken.None])!;
            await history;
            var interventions = JsonSerializer.SerializeToElement(history.GetType().GetProperty("Result")!.GetValue(history));
            if (interventions.GetArrayLength() != 1 ||
                interventions[0].GetProperty("Revision").GetString() != value.GetProperty("Revision").GetString() ||
                !interventions[0].GetProperty("Status").GetString()!.Contains("Activation unavailable", StringComparison.Ordinal))
                throw new InvalidDataException("Workbook proposal training was shown as eligible for activation.");
            foreach (var action in new[] { "freeze", "activate" })
            {
                command.OperationId = Guid.NewGuid();
                command.Parameters = JsonSerializer.SerializeToElement(new { action, scope = target, policy = value.GetProperty("Revision") }, options);
                var transition = await function.InvokeAsync(command);
                if (transition.Succeeded || transition.Error?.Contains("workbook delivery outcomes", StringComparison.Ordinal) != true)
                    throw new InvalidOperationException("A proposal-only policy reached delivery qualification.");
            }
            if (target == balanceScope)
            {
                await RejectBalanceAsync([.. balanceDataset.Skip(1), movements[3]], "same stock movements");
                await using var db = factory.CreateDbContext();
                var original = db.CouncilLearningEvidence.Single(x => x.Id == balanceDataset[0].EvidenceId);
                var example = details.GetProperty("Examples").EnumerateArray().Single(x =>
                    x.GetProperty("EvidenceId").GetString() == original.Id);
                if (example.GetProperty("WorkbookMovementsSha256").GetString() != original.RelatedSourceSha256)
                    throw new InvalidDataException("A trained example lost its independent movements.");
                // Simulate damage in the disposable SQLite profile and inspect through a new service.
                original.RelatedSourceSha256 = new string('B', 64);
                await db.SaveChangesAsync();
                var reopened = new NutsNeuralInspectFunction(new NutsNeuralPolicyService(factory, learning,
                    new NutsNeuralRanker(), new NutsTransferEvaluation(), new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider()), json);
                var stale = await reopened.InvokeAsync(new()
                {
                    Parameters = JsonSerializer.SerializeToElement(new { scope = target, policy = value.GetProperty("Revision") }, options)
                });
                if (!stale.Succeeded || JsonSerializer.SerializeToElement(stale.Value).GetProperty("ProvenanceCurrent").GetBoolean())
                    throw new InvalidDataException("Changed movement data retained current provenance.");
                original.RelatedSourceSha256 = "";
                await db.SaveChangesAsync();
                await RejectBalanceAsync(balanceDataset, "digest");
            }
        }
        Console.WriteLine("Passed workbook structure, typed cell and balance training, movement provenance, split isolation and activation refusal.");
    }

    private static async Task<List<NutsDatasetSelection>> BalanceReceiptsAsync(NutsPolicyScope scope,
        CouncilLearningCandidateService learning, AcornWorkbookPolicy policy)
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        var review = typeof(AcornWorkbookPolicy).GetMethod("TryReviewBalances", members)!;
        var observe = typeof(CouncilLearningCandidateService).GetMethod("ObserveWorkbookBalanceAsync", members)!;
        var selections = new List<NutsDatasetSelection>();
        for (var index = 0; index < 4; index++)
        {
            var model = index == 1 ? "B" : "A";
            var opening = index == 3 ? 5 : 5 + index;
            var facts = JsonSerializer.SerializeToElement(new object[][] { ["Pear", opening, 3, 1] });
            var proposed = JsonSerializer.SerializeToElement(new { sheetName = "Stock",
                rows = new object[][] { ["Item", "Closing"], ["Pear", index == 1 ? 0 : opening + 2], ["Total", new { sum = "B2:B2" }] } });
            object?[] args = [facts, proposed, null, null];
            if (!(bool)review.Invoke(policy, args)! || args[3] is not string[] changes || (changes.Length == 0) != (index != 1))
                throw new InvalidDataException("Unexpected balance check in the training fixture.");
            var route = new ProviderModelReference { ModelName = model, ProviderName = "Fixture", Endpoint = "http://localhost:3001",
                IsReachable = true, RevisionDigest = "tested-" + model };
            var step = new MultiModelCouncilStep { Role = scope.Role, Phase = "Consensus", ModelName = route.SelectionKey,
                ProviderName = route.ProviderName, ProviderEndpoint = route.Endpoint, ProviderModelName = model,
                VisibleContent = proposed.GetRawText(), CompletedAtUtc = DateTime.UtcNow };
            var run = new MultiModelCouncilResult { RunId = Guid.NewGuid(), ProjectId = scope.ProjectId,
                ProjectRevisionId = scope.ProjectRevisionId, CouncilTeamKey = scope.TeamKey, ModelSelections = [route],
                Steps = [step], FinalAnswer = step.VisibleContent };
            var family = "balance-fixture-" + index;
            var request = new MultiModelCouncilRequest { Prompt = family, SaveToMemory = true };
            typeof(MultiModelCouncilRequest).GetProperty("PrepareVerifiedWorkbook", members)!.SetValue(request, true);
            var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(facts)));
            await (Task)observe.Invoke(learning, [request, run, digest, changes.Length == 0, CancellationToken.None])!;
            var item = (await learning.GetEvidenceAsync()).Single(x => x.RunId == run.RunId);
            if (item.Evaluator != scope.Evaluator || item.Passed != (index != 1) || item.RelatedSourceSha256 != digest)
                throw new InvalidDataException("The corrected worksheet replaced the original verdict.");
            selections.Add(new(item.Id, family, index >= 2));
        }
        return selections;
    }
}
