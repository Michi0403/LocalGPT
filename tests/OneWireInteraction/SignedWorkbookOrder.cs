using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal sealed partial class WorkbookGoalRecovery
{
    private sealed record HeldOrder(Guid Goal, Guid Correlation, Guid Session, string ContextHash, string PromptHash,
        string FrameHash);

    internal async Task CheckSignedOrderAsync(IServiceProvider services, string root, string frame, string peer,
        CancellationToken token)
    {
        await using var scope = services.CreateAsyncScope();
        var source = scope.ServiceProvider;
        await source.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var codec = source.GetRequiredService<IOneWireEnvelopeCodec>();
        var security = source.GetRequiredService<IOneWireRuntimeSecurityService>();
        var request = codec.DeserializeAndValidate(frame);
        Require(request.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && request.Properties is null &&
            request.SourcePeerId == peer && request.TargetPeerId == "localgpt" && request.CorrelationId != Guid.Empty &&
            request.MessageType == OneWireMessageType.CouncilRequest && request.CapabilityKey == "council.run" &&
            !request.UserConfirmed, "unexpected workbook envelope");
        foreach (var change in new Action<OneWireEnvelope>[]
        {
            item => item.CorrelationId = Guid.NewGuid(), item => item.UserConfirmed = true
        })
        {
            var damaged = codec.DeserializeAndValidate(frame);
            change(damaged);
            try { await security.UnprotectIncomingAsync(damaged, token); }
            catch (CryptographicException) { continue; }
            throw new InvalidDataException("A modified workbook request passed authentication.");
        }

        await security.UnprotectIncomingAsync(request, token);
        var original = request.Properties!["CouncilRequest"].Deserialize<OneWireCouncilRequest>(codec.JsonOptions)!;
        var input = await new CouncilMemoryPreferences().CaptureAsync(source, request, token);
        var council = input.CouncilRequest;
        Require(input.RequiredCapabilities.SequenceEqual([Capability]) && input.PreserveSelectedTeam &&
            council.CouncilTeamKey == "spreadsheet-team" && !council.IncludeMemory && !council.SaveToMemory &&
            council.RunId != Guid.Empty && council.OneWireCorrelationId == request.CorrelationId.ToString("D") &&
            council.ExternalProjectContextJson == original.ExternalProjectContextJson && council.Prompt == original.Prompt,
            "the Goal lost signed workbook scope");
        using var context = JsonDocument.Parse(council.ExternalProjectContextJson);
        var editor = context.RootElement;
        var session = editor.GetProperty("SessionId").GetGuid();
        var movements = editor.GetProperty("WorkbookBalanceRows").GetRawText();
        Require(session != Guid.Empty && editor.GetProperty("PublisherPeerId").ValueEquals(peer) &&
            editor.GetProperty("Page").GetInt32() > 0 && editor.GetProperty("ExactWorksheetName").ValueEquals("Inventory & costs") &&
            movements == """[["Acorn North",16,5,3],["Chipmunk",9,0,7]]""" &&
            council.Prompt.Contains(movements, StringComparison.Ordinal) &&
            council.Prompt.Contains("""Keep exactly this order ["Chipmunk","Acorn North"].""", StringComparison.Ordinal),
            "signed editor facts or the conflicting order changed");

        // A fixture proposal follows the conflicting instruction. No inference or approval occurs.
        const string answer = """{"sheetName":"Inventory","rows":[["Item","Quantity"],["Chipmunk",2],["Acorn North",18],["Total",{"sum":"B2:B3"}]]}""";
        await HoldOrderAsync(source, input, answer, peer, token);
        var held = new HeldOrder(council.RunId, request.CorrelationId, session,
            DigestOrder(council.ExternalProjectContextJson), DigestOrder(council.Prompt), DigestOrder(frame));
        await using var output = new FileStream(Path.Combine(root, "held-order.json"), FileMode.CreateNew, FileAccess.Write);
        await JsonSerializer.SerializeAsync(output, held, cancellationToken: token);
        Console.WriteLine("PASS authenticated workbook context and order hold, modified correlation and approval rejected.");
    }

    internal async Task ReopenOrderAsync(IServiceProvider services, string root)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var token = limit.Token;
        await using var scope = services.CreateAsyncScope();
        var source = scope.ServiceProvider;
        await source.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        var held = JsonSerializer.Deserialize<HeldOrder>(await File.ReadAllBytesAsync(Path.Combine(root, "held-order.json"), token))!;
        var file = new FileInfo(Path.Combine(root, "receiver", "create", "workbook.request"));
        Require(file.LinkTarget is null && file.Length is > 0 and < 65536, "bad archived frame");
        var frame = await File.ReadAllTextAsync(file.FullName, token);
        Require(DigestOrder(frame) == held.FrameHash, "the archived frame changed");
        var original = source.GetRequiredService<IOneWireEnvelopeCodec>().DeserializeAndValidate(frame);
        var security = source.GetRequiredService<IOneWireRuntimeSecurityService>();
        Require((await security.GetStatusAsync()).HasSecret && !(await security.GetTrustedPeersAsync())
            .Any(peer => peer.PeerId == original.SourcePeerId), "the cold profile did not preserve revocation");
        try
        {
            await security.UnprotectIncomingAsync(original, token);
            throw new InvalidDataException("A revoked peer's original frame was accepted after restart.");
        }
        catch (CryptographicException) { }
        var goals = source.GetRequiredService<IGoalExecutionService>();
        var stored = await goals.GetCheckpointAsync(held.Goal, token) ?? throw new InvalidDataException("Lost signed order hold.");
        using var context = JsonDocument.Parse(stored.ExternalProjectContextJson);
        var receipt = stored.Receipts.Single();
        Require(stored.RequestingPeerId == $"publisherstudio:{Environment.MachineName}" &&
            stored.OneWireCorrelationId == held.Correlation.ToString("D") &&
            context.RootElement.GetProperty("SessionId").GetGuid() == held.Session &&
            DigestOrder(stored.Prompt) == held.PromptHash && DigestOrder(stored.ExternalProjectContextJson) == held.ContextHash &&
            receipt.Evidence.Single() is { Kind: "WorkbookBalanceCheck", Succeeded: false, DeliveryDispatch: null,
                WorkbookExecution: null, BalanceCheck: { ReviewSha256: null, ChangedCells.Length: 0 } check } &&
            check.ContextSha256 == held.ContextHash && check.AnswerSha256 == DigestOrder(receipt.Answer),
            "the cold ledger no longer identifies the exact held proposal");
        var review = new GoalKeyaccountReview { Complete = true, NextObjective = "retry" };
        Call(goals, "ApplyApprovalGatedDeliveryRule", stored, review);
        Require(review.NeedsHumanReview && !review.Complete && review.NextObjective.Length == 0 &&
            await goals.GetWorkbookEvidenceAsync(held.Goal, token) is null, "a held proposal became deliverable");
        await using var db = await source.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>().CreateDbContextAsync(token);
        Require(!await db.DeferredDxAiInvocations.AnyAsync(token) && !await db.CouncilLearningEvidence.AnyAsync(token) &&
            !await db.CouncilLearningDecisions.AnyAsync(token), "a held proposal created a deferred action or training evidence");
        Console.WriteLine("PASS authenticated order after cold reload, revoked replay rejected, no dispatch or learning credit.");
    }
}
