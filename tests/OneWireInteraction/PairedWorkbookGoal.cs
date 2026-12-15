using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Controller;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using LocalGPT.Services;
using LocalGPT.Services.OneWire;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    private sealed record ReceiverFixture(Guid Operation, Guid Session, JsonElement Workbook, JsonElement Receipt, byte[] Bytes,
        string Source, bool EncodedOverride, string? BalanceContext, bool Revised);

    // Capture only the request for review. Never invoke a peer or return a confirmation.
    private sealed class ReviewCapture(IAmbientLocalGptContext ambient, Guid run, Guid operation) : IDxAiFunctionRegistry
    {
        public JsonElement Payload { get; private set; }

        public IReadOnlyList<DxaichatFunctionInfo> GetFunctions() => [];

        public Task<DxAiFunctionInvocationResult> InvokeAsync(string functionName, DxAiFunctionInvocationRequest request,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Payload.ValueKind != JsonValueKind.Undefined || functionName != Broker ||
                request.OperationId != operation || ambient.Current.CouncilRunId != run ||
                request.AutomaticInvocation || request.UserConfirmed || request.ConfirmationSummaryHash is not null ||
                request.Parameters.GetProperty("peerId").GetString() != Peer ||
                request.Parameters.GetProperty("capabilityKey").GetString() != Capability)
                throw new InvalidDataException("Expected one unconfirmed review request for the original Goal and Council run.");
            Payload = request.Parameters.GetProperty("payload").Clone();
            return Task.FromResult(new DxAiFunctionInvocationResult { OperationId = operation, Status = "HumanApprovalPending" });
        }
    }

    // Transport and Council output are fixtures. The receipt and XLSX come from the separate native receiver.
    private async Task<ReceiverFixture> ReadReceiverAsync(string directory, string variant)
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
        var source = JsonSerializer.Serialize(workbook);
        var encodedOverride = variant == "encoded-override";
        var context = variant.StartsWith("balance-", StringComparison.Ordinal)
            ? await File.ReadAllTextAsync(Path.Combine(directory, "balance-context.json")) : null;
        if (variant == "balance-revise")
        {
            var wrong = JsonNode.Parse(source)!;
            wrong["rows"]![1]![1] = 0;
            wrong["rows"]![2]![1] = 9;
            wrong["rows"]![3]![1]!["sum"] = "B2:B2";
            source = wrong.ToJsonString();
        }
        if (encodedOverride)
        {
            var proposal = new { sheetName = "Proposed", rows = workbook.GetProperty("rows") };
            var json = JsonSerializer.Serialize(proposal, new JsonSerializerOptions { WriteIndented = true, NewLine = "\n" });
            source = "```json\r\n" + json + "\r\n```";
        }
        return new(operation, receipt.GetProperty("SessionId").GetGuid(), workbook, receipt, bytes, source, encodedOverride,
            context, variant == "balance-revise");
    }

    private async Task<JsonElement> CaptureProposalAsync(IServiceProvider services, Guid run, ReceiverFixture paired,
        MultiModelCouncilRequest request, GoalExecutionCheckpoint checkpoint, CancellationToken token)
    {
        var learning = services.GetRequiredService<CouncilLearningCandidateService>();
        Require(learning.Enabled, "isolated learning service was disabled");
        if (paired.BalanceContext is not null && request.SaveToMemory && paired.Revised)
            CheckBalanceInputs(services.GetRequiredService<AcornWorkbookPolicy>(), paired);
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
            VisibleContent = paired.EncodedOverride ? WebUtility.HtmlEncode(paired.Source) : paired.Source,
            VisibleContentHtmlEncoded = paired.EncodedOverride, CompletedAtUtc = DateTime.UtcNow
        };
        var result = new MultiModelCouncilResult
        {
            RunId = run, CouncilTeamKey = "spreadsheet-team", ModelSelections = [route], Steps = [step],
            FinalAnswer = step.VisibleContent, StartedAtUtc = step.CompletedAtUtc
        };
        if (request.IncludeMemory)
        {
            var policies = services.GetRequiredService<NutsNeuralPolicyService>();
            request.ModelSelections = [route];
            var team = new OrganicCouncilTeamDefinition { Key = result.CouncilTeamKey };
            foreach (var role in new[] { "Author", "Reviewer" })
            {
                var selection = ((IReadOnlyList<string> Models, string Reason))Call(policies, "Select",
                    request, result, team, role, new[] { route.SelectionKey }, new[] { route.SelectionKey })!;
                Require(selection.Models.SequenceEqual([route.SelectionKey]), "fixture role selected a different route");
            }
        }
        await (Task)Call(learning, "RememberRunAsync", request, result, token)!;
        checkpoint.Receipts.Single().Answer = result.FinalAnswer;
        var ambient = services.GetRequiredService<IAmbientLocalGptContext>();
        var capture = new ReviewCapture(ambient, run, paired.Operation);
        await using var review = new ServiceCollection()
            .AddSingleton(services.GetRequiredService<AcornWorkbookPolicy>())
            .AddSingleton(learning).AddSingleton(ambient)
            .AddSingleton<IDxAiFunctionRegistry>(capture).BuildServiceProvider();
        var goals = ActivatorUtilities.CreateInstance<GoalExecutionService>(services, review.GetRequiredService<IServiceScopeFactory>());
        Task<bool> Handoff(MultiModelCouncilRequest input, MultiModelCouncilResult answer) =>
            (Task<bool>)Call(goals, "RequestWorkbookHandoffAsync", checkpoint, input, answer, token)!;
        if (paired.Revised)
        {
            var bad = JsonSerializer.Deserialize<GoalExecutionCheckpoint>(JsonSerializer.Serialize(checkpoint))!;
            bad.GoalId = Guid.NewGuid();
            var facts = JsonNode.Parse(bad.ExternalProjectContextJson)!;
            facts["WorkbookBalanceRows"]![0]![0] = "Different item";
            bad.ExternalProjectContextJson = facts.ToJsonString();
            Require(!await (Task<bool>)Call(goals, "RequestWorkbookHandoffAsync", bad,
                new MultiModelCouncilRequest { SaveToMemory = false }, result, token)!,
                "changed row identity requested approval");
            var rejected = await services.GetRequiredService<IGoalExecutionLedgerService>().LoadAsync(bad.GoalId, token);
            var refusal = rejected!.Receipts.Single().Evidence.Single();
            var reviewState = new GoalKeyaccountReview { Complete = true, NextObjective = "repeat" };
            Call(goals, "ApplyApprovalGatedDeliveryRule", rejected, reviewState);
            Require(!refusal.Succeeded && refusal.BalanceCheck is { ReviewSha256: null } &&
                !reviewState.Complete && reviewState.NeedsHumanReview && reviewState.NextObjective.Length == 0 &&
                capture.Payload.ValueKind == JsonValueKind.Undefined, "unresolved movement replayed after recovery");
            Console.WriteLine("Passed rejected balance check after recovery without a review request or delivery retry.");
        }
        if (paired.EncodedOverride)
        {
            var control = new MultiModelCouncilRequest { SaveToMemory = false };
            step.VisibleContentHtmlEncoded = false;
            Require(!await Handoff(control, result), "unmarked presentation encoding reached review");
            step.VisibleContentHtmlEncoded = true;
            var context = checkpoint.ExternalProjectContextJson;
            checkpoint.ExternalProjectContextJson = JsonSerializer.Serialize(new
            {
                SessionId = paired.Session, Page = 1, WorkbookDeliveryBoundary = "VerifiedTypedWorkbook",
                ExactWorksheetName = "not/allowed"
            });
            Require(!await Handoff(control, result), "invalid operator name reached review");
            checkpoint.ExternalProjectContextJson = context;
            Require(capture.Payload.ValueKind == JsonValueKind.Undefined, "rejected proposals reached the broker");
        }
        Require(await Handoff(request, result),
            "the ordinary Goal did not request review of the proposed workbook");
        if (paired.BalanceContext is not null)
        {
            var restored = await services.GetRequiredService<IGoalExecutionLedgerService>().LoadAsync(checkpoint.GoalId, token);
            Require(restored?.Receipts.Single().Answer == paired.Source && !await Handoff(request, result),
                "repeated balance handoff or missing original answer");
            var pending = new GoalKeyaccountReview { Complete = true, NextObjective = "repeat" };
            Call(goals, "ApplyApprovalGatedDeliveryRule", restored!, pending);
            Require(!pending.Complete && pending.NeedsHumanReview && pending.NextObjective.Length == 0,
                "uncertain approval was replayed after the check");
            CheckBalanceProof(goals, restored!, run, paired);
        }
        return capture.Payload;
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
        await using var inspectScope = services.CreateAsyncScope();
        var inspector = inspectScope.ServiceProvider.GetRequiredService<IGoalExecutionService>();
        var inspected = await inspector.GetWorkbookEvidenceAsync(checkpoint.GoalId, token);
        var controller = new GoalExecutionController(inspector, NullLogger<GoalExecutionController>.Instance);
        var response = await controller.WorkbookEvidenceAsync(checkpoint.GoalId, token);
        Require(response is IStatusCodeHttpResult status && status.StatusCode == (saveToMemory ? 200 : 404),
            "workbook evidence endpoint returned the wrong status");
        if (!saveToMemory)
        {
            Require(inspected is null && evidence.Length == 0, "opted-out native workbook retained learning evidence");
            Console.WriteLine("Passed native workbook Goal recovery with learning opted out.");
            return;
        }
        Require(evidence.Length == (paired.BalanceContext is null ? 4 : 5), "unexpected number of proposal observations");
        var consent = evidence.Single(item => item.EvidenceKind == "RunConsent");
        var effect = evidence.Single(item => item.EvidenceKind == "BusinessEffect");
        var worksheet = proof.Decision.Contract.ExpectedWorksheetSha256;
        var expected = new WorkbookDeliveryEvidence(checkpoint.GoalId, step.CouncilRunId, proof.Decision.Id,
            proof.Attempt.Id, 1, proof.Decision.PolicyRevision, input, worksheet!, proof.FileSha256, effect.Id,
            paired.BalanceContext is null ? null : !paired.Revised, paired.Revised ? 3 : 0);
        Require(inspected == expected && response is IValueHttpResult { Value: WorkbookDeliveryEvidence projected } &&
            projected == expected, "inspection did not reproduce the original delivery and checks");
        if (paired.BalanceContext is null)
        {
            var context = JsonNode.Parse(checkpoint.ExternalProjectContextJson)!;
            context["Page"] = 2;
            checkpoint.ExternalProjectContextJson = context.ToJsonString();
            var changedPage = ActivatorUtilities.CreateInstance<GoalExecutionService>(inspectScope.ServiceProvider,
                new InspectionLedger(checkpoint));
            Require(await changedPage.GetWorkbookEvidenceAsync(checkpoint.GoalId, token) is null,
                "a valid workbook on a different page matched the requested operation");
        }
        Require(proof.Decision.PolicyRevision == "acorn/workbook-configured-v2" && worksheet?.Length == 64 &&
            outcome.Source.Contains("verified the approved cells"), "independent worksheet check missing after recovery");
        var targetIdentity = $"{paired.Session:D}/{proof.PublicationId:D}/{proof.PageId:D}/{proof.ObjectId:D}/" +
            $"{proof.Decision.Contract.Verifier}/{input}/{proof.FileSha256}/{worksheet}";
        var messageId = paired.Operation;
        var expectedSource = JsonSerializer.SerializeToUtf8Bytes(new { dispatch.WorkItemId, dispatch.CorrelationId, messageId, targetIdentity });
        Require(effect.Evaluator == "publisher.workbook.readback-v2" && effect.CandidateId == consent.Id &&
            effect.SourceSha256 == Convert.ToHexString(SHA256.HashData(expectedSource)) && effect.Passed is null &&
            effect.RouteKey.Length == 0 && effect.ModelRevision.Length == 0,
            "receiver evidence was duplicated, misattributed or converted into a model grade");
        var source = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(paired.Source)));
        Require((source != input) == (paired.EncodedOverride || paired.Revised), "the source and approved workbook digests have the wrong relationship");
        if (paired.BalanceContext is not null)
        {
            var balance = evidence.Single(item => item.Evaluator == "acorn.workbook.balance-v1");
            var facts = JsonSerializer.Deserialize<JsonElement>(paired.BalanceContext).GetProperty("WorkbookBalanceRows");
            Require(balance.Passed == !paired.Revised && balance.SourceSha256 == source &&
                balance.RelatedSourceSha256 == Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(facts))),
                "the arithmetic repair changed the author's grade or lost movement provenance");
            Console.WriteLine("Passed original balance attribution, separate correction and ungraded native delivery.");
        }
        foreach (var evaluator in new[] { "acorn.workbook.proposal-envelope", "acorn.workbook.typed-cells" })
        {
            var proposal = evidence.Single(item => item.Evaluator == evaluator);
            Require(proposal.Passed == true && proposal.ModelRevision == "fixture-inventory-v1" && proposal.SourceSha256 == source &&
                proposal.PromptSha256 == consent.PromptSha256 && proposal.CandidateId != effect.CandidateId,
                "attributed proposal and receiver evidence lost their distinct scopes");
        }
        if (paired.EncodedOverride)
            Console.WriteLine("Passed separate decoded proposal and operator-renamed workbook digests across Goal recovery.");
        Console.WriteLine("Passed native XLSX, ACORN decision, ZERG attempt, two NUTS proposal observations and one ungraded receiver effect.");
    }
}
