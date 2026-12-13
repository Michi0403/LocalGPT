using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal static partial class GraftWireSender
{
    // Only the protected status query crosses this fixture. No create invocation or local approval is reconstructed.
    private static async Task VerifyStoryStatusAsync(IServiceProvider services, string root, Exchange exchange,
        IOneWireRuntimeSecurityService security, IOneWireEnvelopeCodec codec, string peer, CancellationToken token)
    {
        const string capability = "publisher.document.create";
        var archive = new FileInfo(Path.Combine(root, "fixture.json"));
        Check(archive.LinkTarget == null && archive.Length is > 0 and < 16384, "Unexpected archive.");
        var bytes = await File.ReadAllBytesAsync(archive.FullName, token);
        Check(Convert.ToHexString(SHA256.HashData(bytes)) == "34BEF1ACC0C02C14455FF763616646224EB098E0ACB03AA3EE660F159939E39A",
            "The pinned Whisper test payload changed.");
        await using (var db = await services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>()
                         .CreateDbContextAsync(token))
        {
            var path = Path.Combine(root, "qa.db");
            Check(Path.GetFullPath(db.Database.GetDbConnection().DataSource) == path && new FileInfo(path).LinkTarget == null,
                "The test host needs its own database.");
        }
        await services.GetRequiredService<IDatabaseInitializationService>().InitializeAsync();
        using var expected = JsonDocument.Parse(bytes);
        var source = expected.RootElement.GetProperty("transcript");
        Check(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(expected.RootElement.GetProperty("content").GetString()!)))
            == source.GetProperty("transcriptSha256").GetString(), "Unexpected transcript digest.");
        var file = new FileInfo(Path.Combine(root, "ids.json"));
        Check(file.LinkTarget == null && file.Length is > 0 and < 512, "Unexpected fixture identifiers.");
        using var document = JsonDocument.Parse(await File.ReadAllBytesAsync(file.FullName, token));
        var ids = document.RootElement;
        var original = ids.GetProperty("MessageId").GetGuid();
        var session = ids.GetProperty("SessionId").GetGuid();
        var store = services.GetRequiredService<PublisherDocumentDeliveryStore>();
        var connections = services.GetRequiredService<IOneWireConnectionRegistry>();
        Check(original != Guid.Empty && session != Guid.Empty && !connections.IsConnected(peer), "Expected an isolated request.");
        var sends = 0;
        var registration = connections.RegisterOwned(peer, async (request, ct) =>
        {
            Check(++sends == 1 && request.MessageType == OneWireMessageType.WorkStatusRequest &&
                request.CapabilityKey == capability && request.SourcePeerId == "localgpt" && request.TargetPeerId == peer &&
                request.CorrelationId == original && request.MessageId != original && !request.UserConfirmed &&
                request.Properties is { Count: 2 } && request.Properties["OriginalRequestMessageId"].GetGuid() == original &&
                request.Properties["RequestedSessionId"].GetGuid() == session, "Expected only an exact status read.");
            await security.ProtectOutgoingAsync(request, ct);
            Check(request.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && request.Properties == null,
                "Unprotected status request.");
            await exchange.SendAsync("status.request", codec.Serialize(request));
        });
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var query = typeof(PublisherDocumentDeliveryStore).GetMethod("RequestStatusAsync", flags)!;
            Check(await (Task<bool>)query.Invoke(store, [connections, peer, original, original, session, false, token])! &&
                sends == 1, "Status request was not sent exactly once.");
            var reply = codec.DeserializeAndValidate(await exchange.ReceiveAsync("status.reply"));
            Check(reply.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && reply.Properties == null,
                "Expected an encrypted result.");
            await security.UnprotectIncomingAsync(reply, token);
            Check(reply.MessageType == OneWireMessageType.WorkResult && reply.SourcePeerId == peer &&
                reply.TargetPeerId == "localgpt" && reply.CapabilityKey == capability && reply.ReplyToMessageId == original &&
                reply.CorrelationId == original && reply.Properties is { Count: 1 }, "Unexpected status response.");
            var receipt = reply.Properties!["DocumentCreation"];
            Check(receipt.GetProperty("RequestMessageId").GetGuid() == original &&
                receipt.GetProperty("CorrelationId").GetGuid() == original &&
                receipt.GetProperty("RequestedSessionId").GetGuid() == session &&
                receipt.GetProperty("Kind").GetString() == "text" && receipt.GetProperty("Page").GetInt32() == 1,
                "Wrong document target.");
            foreach (var name in new[] { "SessionId", "PublicationId", "PageId", "ObjectId" })
                Check(receipt.GetProperty(name).GetGuid() == ids.GetProperty(name).GetGuid(), "Wrong Story identity.");
            var fields = receipt.GetProperty("Transcript").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString(),
                StringComparer.OrdinalIgnoreCase);
            Check(fields.Count == 10 && source.EnumerateObject().Count() == fields.Count &&
                source.EnumerateObject().All(p => fields[p.Name] == p.Value.GetString()), "Incorrect GRAFT identity.");
            // A valid status read must not create a prior approved LocalGPT dispatch.
            var record = typeof(PublisherDocumentDeliveryStore).GetMethod("TryRecordResult", flags)!;
            Check(!(bool)record.Invoke(store, [peer, reply, receipt])!, "A read synthesized an outgoing dispatch.");
        }
        finally { connections.Unregister(peer, registration); }
    }
}
