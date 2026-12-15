using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    public async Task ReopenWorkbookScheduleAsync(IServiceProvider services, string profile)
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await using var scope = services.CreateAsyncScope();
        var source = scope.ServiceProvider;
        var factory = source.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = await factory.CreateDbContextAsync(stop.Token);
        Require(Path.GetFullPath(db.Database.GetDbConnection().DataSource) == Path.Combine(profile, "qa.db") &&
            Path.GetFileName(profile).StartsWith("workbook-audit-", StringComparison.Ordinal) &&
            new DirectoryInfo(profile).LinkTarget is null, "expected the isolated workbook audit database");
        await source.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        await VerifyWorkbookScheduleAsync(source, db,
            new("spreadsheet-team", "Author", null, null, "acorn.workbook.balance-v1", "1"), true, stop.Token);
    }

    private async Task VerifyWorkbookScheduleAsync(IServiceProvider services, LocalGptMemoryDbContext db,
        NutsPolicyScope scope, bool reopened, CancellationToken token)
    {
        const string name = "localgpt.nuts.inspect";
        var profile = Path.GetDirectoryName(db.Database.GetDbConnection().DataSource)!;
        var bytes = await File.ReadAllBytesAsync(Path.Combine(profile, "comparison.json"), token);
        var plan = JsonSerializer.Deserialize<JsonElement>(bytes);
        var id = plan.GetProperty("TrialId").GetGuid();
        var pin = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var families = plan.GetProperty("Families");
        var inspect = services.GetServices<IDxAiFunctionHandler>().Single(x => x.Descriptor.Name == name);
        Task<DxAiFunctionInvocationResult> ReadPage(NutsPolicyScope selected, int page) => inspect.InvokeAsync(
            new DxAiFunctionInvocationRequest { RequestedBy = "Workbook QA", Parameters = JsonSerializer.SerializeToElement(
                new { scope = selected, trialId = id, page }, JsonSerializerOptions.Web) }, token);
        async Task<byte[]> Snapshot() => SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            await db.NutsNeuralRecords.AsNoTracking().OrderBy(x => x.Sequence).ToArrayAsync(token)));
        var before = await Snapshot();
        Require(!(await ReadPage(scope with { Role = "Reviewer" }, 0)).Succeeded &&
            !(await ReadPage(scope with { ProjectId = Guid.NewGuid() }, 0)).Succeeded, "schedule escaped the author's scope");
        var workbench = services.GetRequiredService<DxAiFunctionWorkbenchService>();
        var query = JsonSerializer.Serialize(new { scope, trialId = id, page = 0 }, JsonSerializerOptions.Web);
        var shown = await (Task<DxAiFunctionInvocationResult>)Call(workbench, "PreviewInteractiveAsync", name, query, token)!;
        if (shown.Value is not DxAiFunctionInvocationPreview { IsReadOnly: true, RequiresHumanApproval: false } card)
            throw new InvalidDataException("Failed to preview workbook schedule " + shown.Status);
        var result = await (Task<DxAiFunctionInvocationResult>)Call(workbench, "ExecuteInteractiveAsync",
            name, query, card.PreviewFingerprint, token)!;
        Require(result.Succeeded, "workbench could not inspect the approved schedule");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var position = 0;
        for (var page = 0; page < 10; page++)
        {
            var response = page == 0 ? result : await ReadPage(scope, page);
            Require(response.Succeeded, "a schedule page was unavailable");
            var report = JsonSerializer.SerializeToElement(response.Value);
            var slots = report.GetProperty("Slots");
            Require(report.GetProperty("Finding").GetString() == "ScheduleVerified" &&
                report.GetProperty("StrategyPlanSha256").GetString() == pin && report.GetProperty("Page").GetInt32() == page &&
                report.GetProperty("Pages").GetInt32() == 10 && report.GetProperty("PlannedRuns").GetInt32() == 459 &&
                report.GetProperty("ConditionsSha256").GetString() == plan.GetProperty("ConditionsSha256").GetString() &&
                report.GetProperty("MaxActions").GetInt32() == 4 && report.GetProperty("MaxMilliseconds").GetInt32() == 60000 &&
                slots.GetArrayLength() == (page == 9 ? 9 : 50), "incorrect page, budget or reservation digest");
            var text = report.GetRawText();
            Require(!new[] { "PromptSha256", "Verifier", "Movements", "Worksheet", "NegativeControl", "RouteKey" }
                .Any(x => text.Contains(x, StringComparison.OrdinalIgnoreCase)), "schedule exposed scoring or route details");
            hash.AppendData(Encoding.UTF8.GetBytes(text));
            foreach (var slot in slots.EnumerateArray())
            {
                var family = families[position / 9].GetProperty("Id").GetString();
                var repetition = position / 3 % 3 + 1;
                var expected = new[] { "Ordinary", "Fixed", "Learned" }.OrderBy(arm =>
                    Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { trialId = id, family, repetition, arm }))),
                    StringComparer.Ordinal).ElementAt(position % 3);
                Require(slot.GetProperty("Position").GetInt32() == position + 1 && slot.GetProperty("Family").GetString() == family &&
                    slot.GetProperty("Repetition").GetInt32() == repetition && slot.GetProperty("Strategy").GetString() == expected &&
                    slot.GetProperty("PolicySha256").GetString() == plan.GetProperty(expected + "Sha256").GetString(),
                    "inconsistent strategy order or revision across pages");
                position++;
            }
        }
        Require(position == 459 && (await Snapshot()).SequenceEqual(before), "schedule inspection wrote to the policy journal");
        var fingerprint = hash.GetHashAndReset();
        var path = Path.Combine(profile, "schedule.digest");
        if (reopened) Require((await File.ReadAllBytesAsync(path, token)).SequenceEqual(fingerprint), "schedule changed after restart");
        else
        {
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            await file.WriteAsync(fingerprint, token);
        }
        Console.WriteLine($"Passed all 459 workbook schedule positions and read-only inspection (reopened={reopened}).");
    }
}
