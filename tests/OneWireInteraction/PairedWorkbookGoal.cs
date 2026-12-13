using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    private sealed record ReceiverFixture(Guid Operation, Guid Session, JsonElement Workbook, JsonElement Receipt, byte[] Bytes);

    // Transport and Council output are fixtures. The receipt and XLSX come from the separate native receiver.
    private async Task<ReceiverFixture> ReadReceiverAsync(string directory)
    {
        using var result = JsonDocument.Parse(await File.ReadAllBytesAsync(Path.Combine(directory, "workbook-result.json")));
        var receipt = result.RootElement.GetProperty("DocumentCreation").Clone();
        var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, "workbook.xlsx"));
        var operation = receipt.GetProperty("RequestMessageId").GetGuid();
        Require(operation != Guid.Empty && receipt.GetProperty("CorrelationId").GetGuid() == operation &&
            bytes.Length > 0 && result.RootElement.GetProperty("DocumentBytes").GetBytesFromBase64().SequenceEqual(bytes),
            "expected one Goal operation and the original receiver download");
        var workbook = JsonSerializer.SerializeToElement(new
        {
            sheetName = "Inventory & costs",
            rows = new object?[][]
            {
                ["Item", "Quantity", "Approved", "Batch"],
                ["  Acorn\r\nNorth  ", 18, true, "0018"],
                ["Chipmunk", 2, false, null],
                ["Total", new { sum = "B2:B3" }, null, "=HYPERLINK literal"]
            }
        });
        return new(operation, receipt.GetProperty("SessionId").GetGuid(), workbook, receipt, bytes);
    }

    private async Task RecordProposalAsync(IServiceProvider services, Guid run, JsonElement workbook, bool saveToMemory,
        CancellationToken token)
    {
        var learning = services.GetRequiredService<CouncilLearningCandidateService>();
        Require(learning.Enabled, "isolated learning service was disabled");
        var request = new MultiModelCouncilRequest { Prompt = "Fixture inventory workbook", SaveToMemory = saveToMemory };
        typeof(MultiModelCouncilRequest).GetProperty("PrepareVerifiedWorkbook", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(request, true);
        var route = new ProviderModelReference
        {
            ModelName = "paired", ProviderName = "Fixture", Endpoint = "http://localhost:3001",
            IsReachable = true, RevisionDigest = "fixture-inventory-v1"
        };
        var step = new MultiModelCouncilStep
        {
            Role = "Author", Phase = "Consensus", ModelName = route.SelectionKey, ProviderName = route.ProviderName,
            ProviderEndpoint = route.Endpoint, ProviderModelName = route.ModelName,
            VisibleContent = JsonSerializer.Serialize(workbook), CompletedAtUtc = DateTime.UtcNow
        };
        var result = new MultiModelCouncilResult
        {
            RunId = run, CouncilTeamKey = "spreadsheet-team", ModelSelections = [route], Steps = [step],
            FinalAnswer = step.VisibleContent, StartedAtUtc = step.CompletedAtUtc
        };
        var policy = new AcornWorkbookPolicy();
        object?[] candidate = [result, null];
        Require((bool)Call(policy, "TryReadResultCandidate", candidate)! &&
            (bool)Call(policy, "CanSubmitCells", candidate[1])!, "paired proposal failed preflight");
        await (Task)Call(learning, "RememberRunAsync", request, result, token)!;
        await (Task)Call(learning, "ObserveWorkbookProposalAsync", request, result, true, token)!;
    }

    private async Task CheckReceiverAsync(IServiceProvider services, ReceiverFixture paired, GoalExecutionCheckpoint checkpoint,
        bool saveToMemory, CancellationToken token)
    {
        var step = checkpoint.Receipts.Single();
        var outcome = step.Evidence.Single(item => item.Kind == "PublisherDocumentCreationOutcome");
        var proof = outcome.WorkbookExecution!;
        var dispatch = outcome.DeliveryDispatch!;
        var receipt = paired.Receipt;
        var input = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(paired.Workbook)));
        Require(checkpoint.PeerMemoryPreferencesCaptured && checkpoint.SaveToMemory == saveToMemory &&
            proof.PublicationId == receipt.GetProperty("PublicationId").GetGuid() &&
            proof.PageId == receipt.GetProperty("PageId").GetGuid() && proof.ObjectId == receipt.GetProperty("ObjectId").GetGuid() &&
            proof.FileSha256 == Convert.ToHexString(SHA256.HashData(paired.Bytes)) && proof.Decision.Contract.InputSha256 == input &&
            proof.Decision.Id == paired.Operation && proof.Attempt.DecisionId == proof.Decision.Id &&
            proof.Attempt.CouncilRunId == step.CouncilRunId && proof.Attempt.State == "verified",
            "the durable Goal did not bind the exact native workbook and authoring run");
        var learning = services.GetRequiredService<CouncilLearningCandidateService>();
        var evidence = (await learning.GetEvidenceAsync(token)).Where(item => item.RunId == step.CouncilRunId).ToArray();
        if (!saveToMemory)
        {
            Require(evidence.Length == 0, "opted-out native workbook retained learning evidence");
            Console.WriteLine("Passed native workbook Goal recovery with learning opted out.");
            return;
        }
        var consent = evidence.Single(item => item.EvidenceKind == "RunConsent");
        var effect = evidence.Single(item => item.EvidenceKind == "BusinessEffect");
        var targetIdentity = $"{paired.Session:D}/{proof.PublicationId:D}/{proof.PageId:D}/{proof.ObjectId:D}/" +
            $"{proof.Decision.Contract.Verifier}/{input}/{proof.FileSha256}";
        var messageId = paired.Operation;
        var expectedSource = JsonSerializer.SerializeToUtf8Bytes(new { dispatch.WorkItemId, dispatch.CorrelationId, messageId, targetIdentity });
        Require(effect.Evaluator == "publisher.workbook.readback-v1" && effect.CandidateId == consent.Id &&
            effect.SourceSha256 == Convert.ToHexString(SHA256.HashData(expectedSource)) && effect.Passed is null &&
            effect.RouteKey.Length == 0 && effect.ModelRevision.Length == 0,
            "receiver evidence was duplicated, misattributed or converted into a model grade");
        foreach (var evaluator in new[] { "acorn.workbook.proposal-envelope", "acorn.workbook.typed-cells" })
        {
            var proposal = evidence.Single(item => item.Evaluator == evaluator);
            Require(proposal.Passed == true && proposal.ModelRevision == "fixture-inventory-v1" && proposal.SourceSha256 == input &&
                proposal.PromptSha256 == consent.PromptSha256 && proposal.CandidateId != effect.CandidateId,
                "attributed proposal and receiver evidence lost their distinct scopes");
        }
        Console.WriteLine("Passed native XLSX, ACORN decision, ZERG attempt, two NUTS proposal observations and one ungraded receiver effect.");
    }
}
