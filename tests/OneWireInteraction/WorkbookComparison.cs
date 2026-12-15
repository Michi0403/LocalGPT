using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;

internal sealed partial class WorkbookGoalRecovery
{
    private JsonElement CheckStockComparison(NutsWorkbookPlan preview, NutsWorkbookCheck request, DateTimeOffset start)
    {
        var spec = request.Comparison!;
        Require(preview.PlannedRuns == 459 && preview.Sha256 == Convert.ToHexStringLower(SHA256.HashData(preview.PlanBytes)),
            "unexpected plan bytes or assignment count");
        var text = Encoding.UTF8.GetString(preview.PlanBytes);
        Require(!new[] { "localhost", "paired", "fixture", "Port 0", "Tray 0", "training 0" }
            .Any(s => text.Contains(s, StringComparison.OrdinalIgnoreCase)), "plan leaked route, prompt or training text");
        var plan = JsonSerializer.Deserialize<JsonElement>(text);
        var frozen = plan.GetProperty("FrozenAtUtc").GetDateTimeOffset();
        Require(plan.GetProperty("SchemaVersion").GetInt32() == 1 && plan.GetProperty("TrialId").GetGuid() != Guid.Empty &&
            frozen >= start && frozen <= DateTimeOffset.UtcNow && plan.GetProperty("OrdinarySha256").GetString() == spec.OrdinarySha256 &&
            plan.GetProperty("FixedSha256").GetString() == spec.FixedSha256 && plan.GetProperty("LearnedSha256").GetString() == request.Policy &&
            plan.GetProperty("Repetitions").GetInt32() == spec.Repetitions && plan.GetProperty("MinimumGain").GetDouble() == spec.MinimumGain &&
            plan.GetProperty("MaxActions").GetInt32() == spec.MaxActions && plan.GetProperty("MaxMilliseconds").GetInt32() == spec.MaxMilliseconds,
            "plan did not bind the candidate, review time and common limits");
        var checks = plan.GetProperty("Families");
        Require(checks.GetArrayLength() == request.Families.Count, "comparison dropped a reference");
        for (var i = 0; i < request.Families.Count; i++)
        {
            var family = request.Families[i];
            var rule = family.NegativeControl ? "refuse-order-conflict" : "deliver";
            var expected = family.NegativeControl ? "null" : $"\"{family.ExpectedWorksheetSha256}\"";
            var contract = $$"""{"Protocol":"stock-reference-v2","Rule":"{{rule}}","MovementsSha256":"{{family.MovementsSha256}}","ExpectedWorksheetSha256":{{expected}}}""";
            Require(checks[i].GetProperty("Id").GetString() == family.Id &&
                checks[i].GetProperty("NegativeControl").GetBoolean() == family.NegativeControl &&
                checks[i].GetProperty("PromptSha256").GetString() == family.PromptSha256 &&
                checks[i].GetProperty("VerifierSha256").GetString() == Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(contract))),
                "comparison changed the prompt, movement set, order control or expected worksheet");
        }
        return plan;
    }
}
