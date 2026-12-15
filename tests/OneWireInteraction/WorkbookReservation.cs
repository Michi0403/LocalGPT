using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    // Called only after the isolated, synthetic stock comparison and all read-only snapshots have passed.
    private async Task CheckWorkbookReservationAsync(IServiceProvider services, LocalGptMemoryDbContext db,
        NutsWorkbookCheck check, NutsWorkbookPlan preview, List<NutsDatasetSelection> dataset, CancellationToken token)
    {
        const string name = "localgpt.nuts.reserve_workbook";
        var handlers = services.GetServices<IDxAiFunctionHandler>().ToDictionary(x => x.Descriptor.Name);
        var handler = handlers[name];
        Require(handler.Descriptor is { AvailableToAi: false, IsReadOnly: false, RequiresHumanConfirmation: true,
            SupportsDirectInvocation: true, SupportsDeferredApprovalRequest: true, SupportsAutomaticInvocation: false,
            ApprovalRequiredBeforeCompletion: true }, "reservation must require operator review");
        var schema = JsonSerializer.Deserialize<JsonElement>(handler.Descriptor.ParameterSchemaJson);
        Require(schema.GetProperty("properties").TryGetProperty("planSha256", out _), "missing reservation contract");

        var proposal = JsonSerializer.Deserialize<JsonElement>(preview.PlanBytes);
        var id = proposal.GetProperty("TrialId").GetGuid();
        var timestamp = proposal.GetProperty("FrozenAtUtc").GetDateTimeOffset();
        var operation = Guid.NewGuid();
        DxAiFunctionInvocationRequest Request(bool confirmed, string hash, Guid? other = null, NutsWorkbookCheck? changed = null) =>
            new()
            {
                RequestedBy = "Workbook QA", OperationId = other ?? operation, UserConfirmed = confirmed,
                Parameters = JsonSerializer.SerializeToElement(new
                {
                    check = changed ?? check, trialId = id, frozenAtUtc = timestamp, planSha256 = hash
                }, JsonSerializerOptions.Web)
            };
        var approval = Request(true, preview.Sha256);
        var count = await db.NutsNeuralRecords.CountAsync(token);
        var catalog = services.GetRequiredService<IDxAiFunctionCatalogService>();
        await catalog.SynchronizeAsync();
        var workbench = services.GetRequiredService<DxAiFunctionWorkbenchService>();
        var names = await (Task<IReadOnlyList<string>>)Call(workbench, "GetInteractiveFunctionNamesAsync", token)!;
        var registry = services.GetRequiredService<IDxAiFunctionRegistry>();
        Require(names.Contains(name) && !(await catalog.GetAiFunctionsAsync()).Any(x => x.Function.Name == name) &&
            (await catalog.GetByFunctionNameAsync(name)) is { ExposeToOneWire: false, AllowRemoteInvocation: false } &&
            (await registry.InvokeAsync(name, new() { PreviewOnly = true, Parameters = approval.Parameters }, token))
                .Status == "DisabledByUserPolicy", "reservation is not restricted to the local operator");
        var text = approval.Parameters.GetRawText();
        Task<DxAiFunctionInvocationResult> Preview(string value) =>
            (Task<DxAiFunctionInvocationResult>)Call(workbench, "PreviewInteractiveAsync", name, value, token)!;
        var maximum = text.Insert(1, new string(' ', 64_000 - text.Length));
        Require((await Preview(maximum)).Value is DxAiFunctionInvocationPreview { RequiresHumanApproval: true },
            "exactly 64000 characters must fit the deferred queue");
        var cards = await db.HumanCollaborationRequests.CountAsync(token);
        var oversized = maximum.Insert(1, " ");
        var refused = await Preview(oversized);
        var blocked = await (Task<DxAiFunctionInvocationResult>)Call(workbench, "ExecuteInteractiveAsync", name, oversized,
            "stale-preview", token)!;
        var after = await db.HumanCollaborationRequests.CountAsync(token);
        var queued = await db.DeferredDxAiInvocations.CountAsync(x => x.FunctionName == name, token);
        Require(refused.Status == "InvalidParameters" && blocked.Status == "InvalidParameters" && after == cards && queued == 0,
            "oversized reservation left a review card or entered the deferred queue");
        var shown = await Preview(text);
        if (shown.Value is not DxAiFunctionInvocationPreview { IsReadOnly: false, RequiresHumanApproval: true } card)
            throw new InvalidDataException("Failed workbook reservation preview " + shown.Status);
        Task<DxAiFunctionInvocationResult> Submit(string input) => (Task<DxAiFunctionInvocationResult>)Call(workbench,
            "ExecuteInteractiveAsync", name, input, card.PreviewFingerprint, token)!;
        Require((await Submit(Request(false, new string('0', 64)).Parameters.GetRawText())).Status == "StalePreview",
            "changed reservation reused the original workbench preview");
        var pending = await Submit(text);
        Require(pending.Status == "HumanApprovalPending" && await db.DeferredDxAiInvocations.AsNoTracking()
                .CountAsync(x => x.FunctionName == name && x.LocalWorkbenchOperator, token) == 1 &&
            await db.NutsNeuralRecords.CountAsync(token) == count,
            "workbench reservation did not wait for review " + pending.Status);

        // The workbench card stays pending. The separate handler controls use synthetic approvals in this profile.
        Require(!(await handler.InvokeAsync(Request(false, preview.Sha256), token)).Succeeded &&
            !(await handler.InvokeAsync(Request(true, new string('0', 64)), token)).Succeeded &&
            !(await handler.InvokeAsync(Request(true, preview.Sha256, changed: check with
                { Comparison = check.Comparison! with { MaxActions = 7 } }), token)).Succeeded &&
            !await db.NutsNeuralRecords.AnyAsync(x => x.Kind == "workbook-reservation", token),
            "unconfirmed, changed or unrelated comparison was reserved");

        var first = check.Families[0];
        var late = new CouncilLearningEvidence { Id = Guid.NewGuid().ToString("N"), RunId = Guid.NewGuid(),
            PromptSha256 = first.PromptSha256.ToLowerInvariant() };
        db.CouncilLearningEvidence.Add(late);
        await db.SaveChangesAsync(token);
        Require(!(await handler.InvokeAsync(approval, token)).Succeeded && await db.NutsNeuralRecords.CountAsync(token) == count,
            "a newly observed task was reserved or a refused action consumed its approval");
        db.CouncilLearningEvidence.Remove(late);
        await db.SaveChangesAsync(token);

        var accepted = await handler.InvokeAsync(approval, token);
        Require(accepted.Succeeded, "reviewed workbook reservation failed");
        var result = (JsonElement)accepted.Value!;
        Require(result.GetProperty("WorkbookReservationId").GetGuid() == id &&
            result.GetProperty("ReservedAtUtc").GetDateTimeOffset() >= timestamp &&
            result.GetProperty("StrategyPlanSha256").GetString() == preview.Sha256 &&
            result.GetProperty("PlannedRuns").GetInt32() == 459 && !result.GetProperty("CanDispatch").GetBoolean() &&
            !result.GetProperty("CanActivate").GetBoolean(), "reservation differs from the reviewed plan");
        await using var reopened = services.CreateAsyncScope();
        var fresh = reopened.ServiceProvider.GetServices<IDxAiFunctionHandler>().ToDictionary(x => x.Descriptor.Name);
        var replay = await fresh[name].InvokeAsync(approval, token);
        Require(replay.Succeeded && JsonElement.DeepEquals(result, (JsonElement)replay.Value!) &&
            !(await fresh[name].InvokeAsync(Request(true, new string('1', 64)), token)).Succeeded &&
            !(await fresh[name].InvokeAsync(Request(true, preview.Sha256, Guid.NewGuid()), token)).Succeeded,
            "replay changed the reservation or admitted a conflicting approval");

        var goals = reopened.ServiceProvider.GetRequiredService<IGoalExecutionService>();
        var inspect = fresh["localgpt.nuts.inspect"];
        async Task<JsonElement> Schedule(string expected)
        {
            var report = await inspect.InvokeAsync(new DxAiFunctionInvocationRequest
            {
                RequestedBy = "Workbook QA", Parameters = JsonSerializer.SerializeToElement(
                    new { scope = check.Scope, trialId = id, page = 0 }, JsonSerializerOptions.Web)
            }, token);
            Require(report.Succeeded, "inspection could not reopen a reserved workbook trial");
            var page = JsonSerializer.SerializeToElement(report.Value);
            Require(page.GetProperty("Finding").GetString() == expected && !page.GetProperty("CanDispatch").GetBoolean() &&
                !page.GetProperty("CanActivate").GetBoolean() && page.GetProperty("Slots").GetArrayLength() ==
                    (expected == "ScheduleVerified" ? 50 : 0), "unexpected workbook schedule status or unsafe permissions");
            return page;
        }
        var verified = await Schedule("ScheduleVerified");
        db.CouncilLearningEvidence.Add(late);
        await db.SaveChangesAsync(token);
        await Schedule("PreviousObservation");
        db.CouncilLearningEvidence.Remove(late);
        await db.SaveChangesAsync(token);
        var movement = first with { Id = "other", PromptSha256 = new string('F', 64) };
        Require((await goals.CheckWorkbookAsync(check, token)).Finding == "ReservedFamily" &&
            (await goals.CheckWorkbookAsync(check with { Comparison = null, Families = [movement] }, token)).Finding == "MovementOverlap",
            "a new service scope lost the reserved family or movement evidence");
        async Task<bool> Dataset(bool train, NutsDatasetSelection[] rows)
        {
            var recipe = new NutsTrainingRecipe(3, 5, .1, 25);
            var scope = check.Scope;
            var parameters = train ? JsonSerializer.SerializeToElement(new { action = "train", scope, recipe, dataset = rows }, JsonSerializerOptions.Web)
                : JsonSerializer.SerializeToElement(new { scope, recipe, dataset = rows }, JsonSerializerOptions.Web);
            var function = fresh[train ? "localgpt.nuts.policy" : "localgpt.nuts.inspect"];
            return (await function.InvokeAsync(new DxAiFunctionInvocationRequest { RequestedBy = "Workbook QA",
                UserConfirmed = train, OperationId = Guid.NewGuid(), Parameters = parameters }, token)).Succeeded;
        }
        Require(await Dataset(false, dataset.ToArray()), "unrelated training evidence was blocked");
        var collision = dataset.ToArray();
        collision[0] = collision[0] with { Family = first.Id.ToUpperInvariant() };
        Require(!await Dataset(false, collision) && !await Dataset(true, collision), "reserved family entered training");
        var evidence = await db.CouncilLearningEvidence.SingleAsync(x => x.Id == dataset[0].EvidenceId, token);
        var originalMovement = evidence.RelatedSourceSha256;
        evidence.RelatedSourceSha256 = first.MovementsSha256!;
        await db.SaveChangesAsync(token);
        await Schedule("StaleProvenance");
        Require(!await Dataset(false, dataset.ToArray()) && !await Dataset(true, dataset.ToArray()),
            "reserved movement entered training under another family");
        evidence.RelatedSourceSha256 = originalMovement;
        await db.SaveChangesAsync(token);

        var row = await db.NutsNeuralRecords.SingleAsync(x => x.Kind == "workbook-reservation", token);
        var original = row.Payload;
        row.Payload = original + " ";
        await db.SaveChangesAsync(token);
        Require((await goals.CheckWorkbookAsync(check, token)).Finding == "HistoryUnavailable" &&
            !(await fresh[name].InvokeAsync(approval, token)).Succeeded && !await Dataset(false, dataset.ToArray()),
            "a changed reservation remained authoritative");
        row.Payload = original;
        await db.SaveChangesAsync(token);
        var key = row.Key;
        var proof = await db.NutsNeuralRecords.SingleAsync(x => x.Key == "guest-proof:" + key, token);
        // Simulate a partial restore with the approval intact but both plan records missing.
        row.Key = "missing:" + key;
        row.Kind = "missing";
        proof.Key = "missing:guest-proof:" + key;
        await db.SaveChangesAsync(token);
        Require((await goals.CheckWorkbookAsync(check, token)).Finding == "HistoryUnavailable" &&
            !await Dataset(false, dataset.ToArray()), "an orphaned approval released held-out workbook tasks");
        row.Key = key;
        row.Kind = "workbook-reservation";
        proof.Key = "guest-proof:" + key;
        await db.SaveChangesAsync(token);
        Require(await db.NutsNeuralRecords.CountAsync(token) == count + 4 &&
            !await db.NutsNeuralRecords.AnyAsync(x => x.Kind == "decision" || x.Kind == "trial", token) &&
            (await fresh[name].InvokeAsync(approval, token)).Succeeded, "reservation duplicated work or changed policy state");
        Require(JsonElement.DeepEquals(verified, await Schedule("ScheduleVerified")), "rechecking a restored schedule changed its slots");
        Console.WriteLine("Passed workbook reservation confirmation, late exposure, replay, tampering and training isolation.");
        await CheckPreparedWorkbookFileAsync(services, db, handler, check, token);
        await VerifyWorkbookScheduleAsync(services, db, check.Scope, false, token);
    }
}
