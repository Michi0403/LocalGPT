using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Services.OneWire;

internal sealed partial class WorkbookGoalRecovery
{
    private void CheckBalanceProof(object goals, GoalExecutionCheckpoint restored, Guid run, ReceiverFixture paired)
    {
        var step = restored.Receipts.Single();
        var input = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(paired.Workbook)));
        var checks = step.Evidence.Where(item => item.BalanceCheck is not null).ToArray();
        Require(checks.Length == (paired.Revised ? 2 : 1) && checks[0].Kind == "WorkbookBalanceCheck" &&
            checks[0].Succeeded == !paired.Revised && checks.All(item => item.CouncilRunId == run) &&
            checks[^1].BalanceCheck!.ReviewSha256 == input &&
            checks[^1].BalanceCheck!.AnswerSha256 == Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(paired.Source))),
            "the independent check did not bind the original answer and final review");
        if (paired.Revised)
            Require(checks[0].BalanceCheck!.ReviewSha256 is null && checks[^1].Kind == "WorkbookBalanceRevision" &&
                checks[^1].BalanceCheck!.ChangedCells.SequenceEqual(["B2", "B3", "B4"]), "wrong arithmetic revision scope");
        bool Matches(string hash) => (bool)Call(goals, "MatchesWorkbookReview", restored, step, hash)!;
        Require(Matches(input) && !Matches(new string('F', 64)), "a different approved input matched the check");
        step.Answer += " ";
        Require(!Matches(input), "changed author evidence matched the check");
        step.Answer = paired.Source;
        var context = restored.ExternalProjectContextJson;
        var changed = JsonNode.Parse(context)!;
        changed["WorkbookBalanceRows"]![0]![1] = 123;
        restored.ExternalProjectContextJson = changed.ToJsonString();
        Require(!Matches(input), "a different opening quantity matched the check");
        restored.ExternalProjectContextJson = context;
        checks[0].CouncilRunId = Guid.NewGuid();
        Require(!Matches(input), "a different run matched the check");
        checks[0].CouncilRunId = run;
        step.Evidence.Add(checks[^1]);
        Require(!Matches(input), "a duplicate check was accepted");
        step.Evidence.Clear();
        Require(!Matches(input), "a missing check was accepted");
        Console.WriteLine("Passed cold balance proof, source, input, task, run, duplicate and missing proof controls.");
    }

    private void CheckBalanceInputs(AcornWorkbookPolicy policy, ReceiverFixture paired)
    {
        var facts = JsonSerializer.Deserialize<JsonElement>(paired.BalanceContext!).GetProperty("WorkbookBalanceRows");
        var original = paired.Workbook;
        void Reject(JsonElement supplied, JsonElement proposed)
        {
            object?[] values = [supplied, proposed, null, null];
            Require(!(bool)Call(policy, "TryReviewBalances", values)!, "ambiguous balance request was accepted");
        }
        foreach (var invalid in new[] { "null", "[]", "{}", """[["A",0,1,2]]""", """[null,null]""" })
            Reject(JsonSerializer.Deserialize<JsonElement>(invalid), original);
        void ChangeFacts(Action<JsonNode> edit)
        {
            var changed = JsonNode.Parse(facts.GetRawText())!;
            edit(changed);
            Reject(JsonSerializer.SerializeToElement(changed), original);
        }
        ChangeFacts(node => node[1]![0] = "Acorn North");
        ChangeFacts(node => node[0]![1] = -1);
        ChangeFacts(node => node[0]![1] = 2.5);
        ChangeFacts(node => node[0]![2] = "2");
        ChangeFacts(node => node[1]![3] = 2147483648L);
        ChangeFacts(node => node[0]!.AsArray().Add(4));
        void ChangeWorkbook(Action<JsonNode> edit)
        {
            var changed = JsonNode.Parse(original.GetRawText())!;
            edit(changed["rows"]!);
            Reject(facts, JsonSerializer.SerializeToElement(changed));
        }
        ChangeWorkbook(rows => rows[1]![0] = "Wrong item");
        ChangeWorkbook(rows => rows[2]![1] = "2");
        ChangeWorkbook(rows => rows[2]![1] = false);
        ChangeWorkbook(rows => rows[3]![1] = "=SUM(B2:B3)");
        ChangeWorkbook(rows => rows[1]![1] = new JsonObject { ["sum"] = "B3:B3" });
        ChangeWorkbook(rows => rows.AsArray().RemoveAt(2));
        ChangeWorkbook(rows => rows[0]![0] = null);
        ChangeWorkbook(rows => rows[3]![0] = " ");
        Console.WriteLine("Passed 19 malformed movement, row identity, value type and formula controls.");
    }
}
