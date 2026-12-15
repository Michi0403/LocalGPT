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
    private async Task CheckPreparedWorkbookFileAsync(IServiceProvider services, LocalGptMemoryDbContext db,
        IDxAiFunctionHandler handler, NutsWorkbookCheck original, CancellationToken token)
    {
        var home = services.GetRequiredService<ILocalGptApplicationPathService>().GetLayout().UserDataRoot;
        var profile = Path.GetDirectoryName(db.Database.GetDbConnection().DataSource)!;
        var directory = Path.Combine(home, "WorkbookReviews");
        Require(Path.GetFileName(profile).StartsWith("workbook-audit-", StringComparison.Ordinal) &&
            Path.GetFullPath(directory).StartsWith(Path.GetFullPath(profile) + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            !Directory.Exists(directory), "expected a fresh disposable workbook review folder");
        Directory.CreateDirectory(directory);

        string Digest(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
        var families = Enumerable.Range(0, 251).Select(i => new NutsWorkbookFamily("large-" + i, Digest("large prompt " + i),
            i == 250, i == 250 ? null : Digest("large worksheet " + i), Digest("large movement " + i))).ToArray();
        var bytes = JsonSerializer.SerializeToUtf8Bytes(families, JsonSerializerOptions.Web);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var check = original with { Families = families, Comparison = original.Comparison! with
            { FamiliesSha256 = hash, ReferenceSourceSha256 = Digest("large private reference") } };
        var goals = services.GetRequiredService<IGoalExecutionService>();
        var screened = await goals.CheckWorkbookAsync(check, token);
        Require(screened.ComparisonPlan is { PlannedRuns: 2259 } && bytes.Length > 64_000, "large reference plan was not screened");
        var plan = screened.ComparisonPlan!;
        var document = JsonSerializer.Deserialize<JsonElement>(plan.PlanBytes);
        var id = document.GetProperty("TrialId").GetGuid();
        var time = document.GetProperty("FrozenAtUtc").GetDateTimeOffset();
        var small = check with { Families = [] };
        var operation = Guid.NewGuid();
        DxAiFunctionInvocationRequest Request(NutsWorkbookCheck input, bool file, bool confirmed = true) => new()
        {
            OperationId = operation, RequestedBy = "Workbook QA", UserConfirmed = confirmed,
            Parameters = JsonSerializer.SerializeToElement(new
            {
                check = input, trialId = id, frozenAtUtc = time, planSha256 = plan.Sha256, usePreparedFamiliesFile = file
            }, JsonSerializerOptions.Web)
        };
        var compact = Request(small, true);
        var command = compact.Parameters.GetRawText();
        var name = handler.Descriptor.Name;
        var workbench = services.GetRequiredService<DxAiFunctionWorkbenchService>();
        Task<DxAiFunctionInvocationResult> Preview(string text) => (Task<DxAiFunctionInvocationResult>)
            Call(workbench, "PreviewInteractiveAsync", name, text, token)!;
        Require((await Preview(Request(check, false).Parameters.GetRawText())).Status == "InvalidParameters" &&
            command.Length < 4096 && !command.Contains("large-0", StringComparison.Ordinal),
            "oversized inline request accepted or file request included family details");
        if ((await Preview(command)).Value is not DxAiFunctionInvocationPreview { RequiresHumanApproval: true } card)
            throw new InvalidDataException("A digest-only reference was not previewable.");
        var pending = await (Task<DxAiFunctionInvocationResult>)Call(workbench, "ExecuteInteractiveAsync", name, command,
            card.PreviewFingerprint, token)!;
        Require(pending.Status == "HumanApprovalPending" && await db.DeferredDxAiInvocations.AsNoTracking()
            .AnyAsync(x => x.LocalWorkbenchOperator && x.FunctionName == name && x.ParametersJson == command, token),
            "compact approval was changed by the deferred queue");

        // The pending UI card is untouched. Exercise the file controls on a separate synthetic test operation.
        var count = await db.NutsNeuralRecords.CountAsync(token);
        Require(!(await handler.InvokeAsync(compact, token)).Succeeded, "a missing reference file was accepted");
        var path = Path.Combine(directory, hash.ToLowerInvariant() + ".json");
        var wrong = bytes.ToArray();
        wrong[1] ^= 1;
        await File.WriteAllBytesAsync(path, wrong, token);
        Require(!(await handler.InvokeAsync(compact, token)).Succeeded, "changed reference bytes were accepted");
        File.Move(path, path + ".changed");
        await File.WriteAllBytesAsync(path + ".original", bytes, token);
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(path, path + ".original");
            Require(!(await handler.InvokeAsync(compact, token)).Succeeded, "a linked reference file was followed");
            File.Move(path, path + ".link");
        }
        File.Copy(path + ".original", path);
        Require(!(await handler.InvokeAsync(Request(small, true, false), token)).Succeeded &&
            !(await handler.InvokeAsync(Request(check, true), token)).Succeeded &&
            await db.NutsNeuralRecords.CountAsync(token) == count, "a rejected reference consumed the test approval");
        var accepted = await handler.InvokeAsync(compact, token);
        Require(accepted.Succeeded && ((JsonElement)accepted.Value!).GetProperty("PlannedRuns").GetInt32() == 2259,
            "the exact large plan did not survive review");
        File.Move(path, path + ".archived");
        await using var reopened = services.CreateAsyncScope();
        var other = reopened.ServiceProvider.GetServices<IDxAiFunctionHandler>().Single(x => x.Descriptor.Name == name);
        var replay = await other.InvokeAsync(compact, token);
        Require(replay.Succeeded && JsonElement.DeepEquals((JsonElement)accepted.Value!, (JsonElement)replay.Value!) &&
            !(await other.InvokeAsync(Request(small with { Comparison = small.Comparison! with { MaxActions = 99 } }, true), token)).Succeeded &&
            (await goals.CheckWorkbookAsync(check, token)).Finding == "ReservedFamily" &&
            await db.NutsNeuralRecords.CountAsync(token) == count + 4, "archiving the reference lost or duplicated the reservation");
        Console.WriteLine($"Passed approval boundary and archived file replay for {bytes.Length} bytes in a {command.Length}-character request.");
    }
}
