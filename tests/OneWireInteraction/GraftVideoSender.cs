using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.Services.OneWire;
using LocalGPT.WireProtocol;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

internal static partial class GraftWireSender
{
    private sealed record Clip(string Mode, string Function, Guid Correlation, Guid Deployment,
        string Checkpoint, string Adapter, string Sha256);

    // Reconstruct job completion for two archived, revoked test deployments. Never load a model.
    private static readonly Clip[] Clips =
    [
        new("text-to-video", "localai.video.generate", Guid.Parse("f64ef445-a7ea-4fc6-aca3-e28431742a20"),
            Guid.Parse("bd3140e7-adbd-406b-aa87-27349ecfccb5"),
            "0E248D97B904F679E455BB53A8F9C792F3B9B2458E1340109777C6E1453D0A99",
            "3B5CCC7C627E7505553867AAC0A4CD46CA72C0BB1DB5054561EA05AADF17E94E",
            "7D94F0A12A61F97E8A41FBC450F1B431668D755194029CE70A8BB4FF76D8BF93"),
        new("image-to-video", "localai.video.from-image.workspace", Guid.Parse("ca707382-41cb-46f1-8c48-d273af0c45fa"),
            Guid.Parse("ea302174-d6ed-4216-ac07-896fdce4c91f"),
            "99D54A245F2057607C9797C8BD38BBD6FFDB5C1A5FFADA1A4F147E1FC3758419",
            "3D9CC5E26352928FE86904BF36F9330DB203DE56303FC9CA5624BC2BD9B6FF34",
            "A881352041DCA01B52002868A15BDA908145F0D81833F5262B485533A050A225")
    ];

    internal static async Task VerifyAsync(IServiceProvider services, string root, bool replay, Func<string, string> totp,
        bool storyStatus = false, bool workbookOrder = false, bool interruptOrder = false)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = timeout.Token;
        var exchange = new Exchange(Path.Combine(root, "receiver", replay ? "replay" : "create"), token);
        var security = services.GetRequiredService<IOneWireRuntimeSecurityService>();
        var status = await security.GetStatusAsync();
        var artifacts = services.GetRequiredService<ILocalAiArtifactService>();
        Check(status.HasSecret == replay && Inside(status.SecretPath) && Inside(artifacts.ArtifactRoot),
            "An isolated LocalGPT identity and managed artifact directory are required.");
        var peer = $"publisherstudio:{Environment.MachineName}";
        if (!replay)
        {
            await security.EnsureCreatedAsync();
            var ticket = await security.CreatePairingTicketAsync(TimeSpan.FromMinutes(5));
            await exchange.SendAsync("sender.ticket", JsonSerializer.Serialize(ticket));
            var remote = JsonSerializer.Deserialize<OneWirePairingTicket>(await exchange.ReceiveAsync("receiver.ticket"))!;
            var uri = new Uri(await security.GetOtpAuthUriAsync());
            Check(remote.PeerId == peer && await security.EstablishTrustAsync(new OneWireTrustEstablishmentRequest
            {
                Ticket = remote, MfaCode = totp(QueryHelpers.ParseQuery(uri.Query)["secret"].ToString()), ValidForMinutes = 5
            }), "Fixture pairing failed.");
        }
        Check((await security.GetTrustedPeersAsync()).Single().PeerId == peer, "Wrong fixture peer.");
        var codec = services.GetRequiredService<IOneWireEnvelopeCodec>();
        if (workbookOrder)
        {
            try
            {
                var frame = await exchange.ReceiveAsync("workbook.request");
                var review = await exchange.ReceiveAsync("review.request");
                await new WorkbookGoalRecovery().CheckSignedOrderAsync(services, root, frame, review, peer, interruptOrder, token);
            }
            finally { Check(await security.RevokeTrustAsync(peer), "Workbook fixture trust cleanup failed."); }
            return;
        }
        if (storyStatus)
        {
            await VerifyStoryStatusAsync(services, root, exchange, security, codec, peer, token);
            if (replay) Check(await security.RevokeTrustAsync(peer), "Fixture trust cleanup failed.");
            Console.WriteLine($"PASS GRAFT Story sender replay={replay}, one signed status read and exact Whisper provenance.");
            return;
        }
        var service = services.GetRequiredService<PublisherMediaDeliveryService>();
        const string capability = "localgpt.media.delivery.read";
        var catalog = services.GetRequiredService<IOneWireCapabilityCatalog>();
        var descriptor = (await catalog.GetLocalCapabilitiesForPeerAsync(peer, token)).Single(d => d.Key == capability);
        Check(descriptor is { IsReadOnly: true, IsEnabled: true, IsOnline: true, IsExposedToPeer: true,
            AllowPeerInvocation: true, RequiresHumanConfirmation: false, RequiresFrontendUserConfirmation: false },
            "Fixture media read must be available as an automatic read.");

        var read = Method("ReadAsync");
        var requestType = read.GetParameters()[1].ParameterType;
        var messages = new HashSet<Guid>();
        var sequence = 0;
        foreach (var clip in Clips)
        {
            var path = Path.Combine(root, clip.Mode + ".mp4");
            var file = new FileInfo(path);
            Check(file.LinkTarget is null && file.Length is > 256 and < 65536 &&
                Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path, token))) == clip.Sha256,
                "The archived test MP4 changed.");
            if (!replay)
            {
                var artifact = await artifacts.PublishAsync(path, file.Name, token);
                var goal = Guid.NewGuid();
                var run = Guid.NewGuid();
                Method("Register").Invoke(service, [clip.Correlation, peer, goal, """{"publisherMediaKind":"video"}"""]);
                Method("TrackRun").Invoke(service, [clip.Correlation.ToString("N"), goal, run]);
                var job = new LocalAiRuntimeJobResult
                {
                    Succeeded = true, ArtifactId = artifact.ArtifactId, ArtifactFileName = artifact.FileName,
                    ArtifactSha256 = clip.Sha256, Metadata = new()
                    {
                        ["graft_deployment_id"] = clip.Deployment.ToString("N"), ["graft_checkpoint_sha256"] = clip.Checkpoint,
                        ["graft_video_mode"] = clip.Mode, ["graft_adapter_sha256"] = "incomplete"
                    }
                };
                var result = new DxAiFunctionInvocationResult { Succeeded = true, FunctionName = clip.Function, Value = job };
                Method("Record").Invoke(service, [run, result]);
                await ExpectAsync(clip, peer, "", 0, "Waiting");
                job.Metadata["graft_adapter_sha256"] = clip.Adapter;
                Method("Record").Invoke(service, [run, result]);
            }
            await ExpectAsync(clip, "unrelated-fixture", "", 0, "Unavailable");
            await ExpectAsync(clip, peer, "wrong", 256, "Unavailable");

            long offset = 0;
            while (offset < file.Length)
            {
                var request = codec.DeserializeAndValidate(await exchange.ReceiveAsync($"request-{sequence}"));
                Check(request.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && request.Properties is null,
                    "Expected an encrypted request.");
                await security.UnprotectIncomingAsync(request, token);
                Check(request.SourcePeerId == peer && request.TargetPeerId == "localgpt" && messages.Add(request.MessageId) &&
                    request.MessageType == OneWireMessageType.Invoke && request.CapabilityKey == capability && !request.UserConfirmed,
                    "Unexpected fixture request.");
                var parameters = request.Properties!["Parameters"].Deserialize(requestType, codec.JsonOptions)!;
                var args = JsonSerializer.SerializeToElement(parameters);
                Check(args.GetProperty("CouncilCorrelationId").GetGuid() == clip.Correlation &&
                    args.GetProperty("Offset").GetInt64() == offset && args.GetProperty("Count").GetInt32() == 256,
                    "Unexpected media request parameters.");
                var media = await ReadAsync(peer, parameters);
                var graft = media.GetProperty("Graft");
                Check(media.GetProperty("Status").GetString() == "Ready" && media.GetProperty("Sha256").GetString() == clip.Sha256 &&
                    graft.GetProperty("DeploymentId").GetGuid() == clip.Deployment &&
                    graft.GetProperty("CheckpointSha256").GetString() == clip.Checkpoint &&
                    graft.GetProperty("AdapterSha256").GetString() == clip.Adapter, "Unexpected protected receipt.");
                var length = media.GetProperty("Data").GetBytesFromBase64().Length;
                Check(length == Math.Min(256, file.Length - offset), "Wrong chunk length.");
                var reply = new OneWireEnvelope
                {
                    SourcePeerId = "localgpt", TargetPeerId = peer, ReplyToMessageId = request.MessageId,
                    CorrelationId = request.CorrelationId, CapabilityKey = capability, MessageType = OneWireMessageType.WorkResult,
                    Properties = new() { ["Media"] = media }
                };
                await security.ProtectOutgoingAsync(reply, token);
                Check(reply.SecurityMode == OneWireSecurityMode.EncryptedAndSigned && reply.Properties is null,
                    "Unprotected reply.");
                await exchange.SendAsync($"reply-{sequence++}", codec.Serialize(reply));
                offset += length;
            }
        }
        if (replay) Check(await security.RevokeTrustAsync(peer), "Fixture trust cleanup failed.");
        Console.WriteLine($"PASS GRAFT video sender replay={replay}, two pinned artifacts, {sequence} signed reads, peer and offset controls.");

        bool Inside(string path) => Path.GetFullPath(path).StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal);

        static MethodInfo Method(string name) =>
            typeof(PublisherMediaDeliveryService).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!;

        async Task<JsonElement> ReadAsync(string owner, object request)
        {
            var task = (Task)read.Invoke(service, [owner, request, token])!;
            await task;
            return JsonSerializer.SerializeToElement(task.GetType().GetProperty("Result")!.GetValue(task));
        }

        async Task ExpectAsync(Clip clip, string owner, string id, long offset, string expected)
        {
            var request = Activator.CreateInstance(requestType, [clip.Correlation, id, offset, 256])!;
            var result = await ReadAsync(owner, request);
            Check(result.GetProperty("Status").GetString() == expected, "Media ownership or completeness check failed.");
        }
    }

    // The test transport exchanges only short-lived public tickets and sealed frames.
    private sealed class Exchange(string directory, CancellationToken token)
    {
        public async Task SendAsync(string name, string value)
        {
            var path = Path.Combine(directory, name);
            await using (var file = new FileStream(path + ".tmp", FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await file.WriteAsync(System.Text.Encoding.UTF8.GetBytes(value), token);
            File.Move(path + ".tmp", path);
        }

        public async Task<string> ReceiveAsync(string name)
        {
            var path = Path.Combine(directory, name);
            while (!File.Exists(path)) await Task.Delay(25, token);
            var file = new FileInfo(path);
            Check(file.LinkTarget is null && file.Length is > 0 and < 65536, "Unexpected test frame.");
            return await File.ReadAllTextAsync(path, token);
        }
    }

    private static void Check(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }
}
