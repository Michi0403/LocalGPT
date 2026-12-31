using System.Net;
using System.Reflection;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using LocalGPT.WireProtocol;
using Microsoft.Extensions.Options;

namespace LocalGPT.Services.OneWire;

/// <summary>Exchanges status and fixed requests for operator review with another mutually trusted LocalGPT.</summary>
/// <param name="security">Existing MFA trust and frame protection.</param>
/// <param name="codec">Shared 1-Wire message integrity and serialization rules.</param>
/// <param name="replay">Reject duplicate authenticated messages across transports.</param>
/// <param name="network">Private address policy used by the LAN certificate service.</param>
/// <param name="platform">Configured platform for the local toolchain.</param>
/// <param name="reviews">Holds requests for local decisions only.</param>
/// <param name="options">The operator's 1-Wire enable switch.</param>
/// <param name="logger">Reports failure kinds without addresses or pairing material.</param>
public sealed partial class OneWireComputerCheckService(OneWireRuntimeSecurityService security, IOneWireEnvelopeCodec codec,
    IOneWireReplayGuard replay, INetworkCertificateService network, IPlatformRuntimeService platform,
    ComputerReviewService reviews, IOptions<OneWireOptions> options, ILogger<OneWireComputerCheckService> logger)
{
    internal const int MaximumBytes = 16 * 1024;
    internal OneWireComputerStatus Local { get; } = new(
        typeof(OneWireComputerCheckService).Assembly.GetName().Version!.ToString(3),
        platform.ToolchainPlatform == ToolchainPlatformKind.MacOS ? "macOS" : platform.ToolchainPlatform.ToString(),
        RuntimeInformation.OSArchitecture.ToString(), RuntimeInformation.ProcessArchitecture.ToString(), Guid.NewGuid())
    {
        SourceCommit = typeof(OneWireComputerCheckService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion.Split('+').LastOrDefault() is { Length: 40 or 64 } sha && sha.All(char.IsAsciiHexDigit) ? sha : null
    };

    /// <summary>List local aliases without advertising addresses, tickets or keys.</summary>
    /// <param name="token">Cancels access to the owner's approved destination list.</param>
    /// <returns>Active computer names in deterministic order.</returns>
    internal async Task<string[]> DestinationNamesAsync(CancellationToken token)
    {
        try
        {
            if (!options.Value.Enabled) return [];
            return (await security.ReadDestinationsAsync(token).ConfigureAwait(false)).Select(d => d.Name).ToArray();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot list approved computers ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Use the exact named peer or the legacy explicit pair. Never substitute another builder.</summary>
    /// <param name="input">Approved Council selection, including any expected receipt.</param>
    /// <param name="token">Cancels resolution and each exchange.</param>
    /// <returns>Authenticated status or the receipt from the requested review.</returns>
    internal async Task<OneWireComputerStatus> CoordinateAsync(ComputerBuildParameters input, CancellationToken token)
    {
        try
        {
            var peer = input.PeerId;
            var origin = input.Origin;
            if (input.Destination != null)
            {
                if (!string.IsNullOrEmpty(peer) || !string.IsNullOrEmpty(origin)) throw new InvalidDataException("Ambiguous destination.");
                var match = (await security.ReadDestinationsAsync(token).ConfigureAwait(false))
                    .SingleOrDefault(d => string.Equals(d.Name, input.Destination, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("No active computer with this name.");
                (peer, origin) = (match.PeerId, match.Origin);
            }
            var status = await CheckAsync(peer, origin, token).ConfigureAwait(false);
            if (input.RequestRestartReview)
            {
                if (input.Build != null || input.ExpectedRequestId is not Guid expected ||
                    status.Build is not { State: "Passed" } receipt || receipt.RequestId != expected)
                    throw new InvalidDataException("The selected build has no matching successful receipt.");
                return await CheckAsync(peer, origin, token, ComputerReviewKind.Restart, status.Instance,
                    passedBuild: expected).ConfigureAwait(false);
            }
            return input.Build == null ? status : await CheckAsync(peer, origin, token,
                ComputerReviewKind.Build, status.Instance, input.Build).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Computer coordination unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Check the single private HTTPS origin entered by the operator. Redirects and proxies are disabled.</summary>
    /// <param name="peerId">The computer selected in Trusted peers.</param>
    /// <param name="origin">HTTPS origin with no credentials, path, query or fragment.</param>
    /// <param name="cancellationToken">Cancels resolution, connection, response and verification.</param>
    /// <param name="review">Optional fixed action requiring a separate local decision.</param>
    /// <param name="instance">Application instance already checked at this address before requesting review.</param>
    /// <param name="build">Branch, exact commit and test choice for a build review.</param>
    /// <param name="offerId">Fresh message ID retained to reconcile interrupted meeting submissions.</param>
    /// <param name="survey">Optional project inventory for enrolled computers only.</param>
    /// <param name="passedBuild">Successful receipt the receiver must still hold for a Council restart review.</param>
    /// <returns>The authenticated report from this peer for this request only.</returns>
    internal async Task<OneWireComputerStatus> CheckAsync(string peerId, string origin, CancellationToken cancellationToken,
        ComputerReviewKind? review = null, Guid? instance = null, ComputerBuildBrief? build = null, Guid? passedBuild = null,
        MaintenanceSurvey? survey = null, Guid? offerId = null)
    {
        try
        {
            if (!options.Value.Enabled || offerId.HasValue && (offerId == Guid.Empty || build?.Work == null) || survey != null && (review.HasValue || !survey.Valid) || review.HasValue != instance.HasValue || instance == Guid.Empty ||
                (review == ComputerReviewKind.Build ? build is not { Valid: true } : build != null) ||
                review is { } kind && !Enum.IsDefined(kind))
                throw new InvalidDataException("A fresh computer check is required.");
            var endpoint = ResolveEndpoint(origin);
            if (review.HasValue) endpoint = new Uri(endpoint, "/" + OneWireComputerStatus.ReviewRoute);
            var (local, _) = await RequireLinkAsync(peerId, cancellationToken).ConfigureAwait(false);
            var request = new OneWireEnvelope
            {
                MessageId = offerId ?? Guid.NewGuid(), SourcePeerId = local, TargetPeerId = peerId, MessageType = OneWireMessageType.CapabilityRequest,
                CapabilityKey = review.HasValue ? OneWireComputerStatus.ReviewCapability : OneWireComputerStatus.Capability,
                ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(30),
                Properties = review is { } action
                    ? new() { [action.ToString()] = JsonSerializer.SerializeToElement(instance) }
                    : survey != null ? new() { ["Survey"] = JsonSerializer.SerializeToElement(survey) }
                    : new() { ["Status"] = JsonSerializer.SerializeToElement(true) }
            };
            if (build != null) request.Properties!["Checkout"] = JsonSerializer.SerializeToElement(build);
            if (passedBuild != null) request.Properties!["PassedBuild"] = JsonSerializer.SerializeToElement(passedBuild);
            var frame = await SealAsync(request, cancellationToken).ConfigureAwait(false);
            var saved = (await security.ReadDestinationsAsync(cancellationToken).ConfigureAwait(false)).SingleOrDefault(d => d.PeerId == peerId);
            if (saved != null && saved.Origin != endpoint.GetLeftPart(UriPartial.Authority))
                throw new InvalidDataException("This peer has a different verified address.");
            using var client = PrivateClient(saved?.Certificate);
            using var body = new StringContent(frame, Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(endpoint, body, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
                throw new InvalidDataException("The selected host did not return a computer status.");
            var reply = codec.DeserializeAndValidate(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            if (reply.SourcePeerId != peerId || reply.TargetPeerId != local || reply.CorrelationId != request.CorrelationId ||
                reply.ReplyToMessageId != request.MessageId || reply.MessageId == request.MessageId)
                throw new InvalidDataException("The reply does not match the selected host and request.");
            await OpenAsync(reply, OneWireMessageType.CapabilityResponse, request.CapabilityKey, cancellationToken).ConfigureAwait(false);
            if (reply.Properties is not { Count: 1 } values || !values.TryGetValue("Status", out var value) ||
                value.Deserialize<OneWireComputerStatus>() is not { } status || !ValidStatus(status) ||
                (survey == null ? status.Maintenance != null : status.Maintenance is not { Valid: true }) ||
                instance.HasValue && instance.Value != status.Instance ||
                build != null && status.Build?.RequestId != request.MessageId)
                throw new InvalidDataException("The peer returned an invalid application status.");
            return status;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Computer status unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Answer a status check or record a fixed request for local review. Never dispatch a remote function.</summary>
    /// <param name="frame">Bounded signed and encrypted 1-Wire request.</param>
    /// <param name="cancellationToken">Stops processing if the caller disconnects.</param>
    /// <param name="participant">Request-scoped enrollment and checkout checks.</param>
    /// <param name="review">True exclusively on the separate local review request route.</param>
    /// <returns>A protected reply bound to the exact original sender and request.</returns>
    internal async Task<string> AnswerAsync(string frame, CancellationToken cancellationToken, bool review, MaintenanceParticipantService? participant)
    {
        try
        {
            if (!options.Value.Enabled) throw new InvalidDataException("1-Wire is disabled.");
            var request = codec.DeserializeAndValidate(frame);
            if (request.ReplyToMessageId != null) throw new InvalidDataException("Expected a computer request.");
            var capability = review ? OneWireComputerStatus.ReviewCapability : OneWireComputerStatus.Capability;
            var sender = await OpenAsync(request, OneWireMessageType.CapabilityRequest, capability, cancellationToken).ConfigureAwait(false);
            if (request.Properties is not { } values) throw new InvalidDataException("Expected a single request.");
            MaintenanceEvidence? evidence = null;
            if (review)
            {
                ComputerBuildBrief? build = null;
                Guid? passed = null;
                if (values.Count == 2 && values.ContainsKey("Restart") && values.Remove("PassedBuild", out var receipt))
                {
                    if (receipt.ValueKind != JsonValueKind.String || !receipt.TryGetGuid(out var id) || id == Guid.Empty)
                        throw new InvalidDataException("Expected a build receipt.");
                    passed = id;
                }
                if (values.Count == 2 && values.ContainsKey("Build") && values.Remove("Checkout", out var checkout) &&
                    checkout.ValueKind == JsonValueKind.Object)
                    build = checkout.Deserialize<ComputerBuildBrief>();
                if (values.Count != 1) throw new InvalidDataException("Only a single review can be requested.");
                var field = values.Single();
                if (field.Key is not ("Restart" or "Update" or "Build") || field.Value.ValueKind != JsonValueKind.String ||
                    !field.Value.TryGetGuid(out var instance) || instance != Local.Instance)
                    throw new InvalidDataException("This request is not for the current application.");
                if (build?.Work != null)
                    await (participant ?? throw new InvalidDataException()).RequireEnrollmentAsync(sender.PeerId, cancellationToken).ConfigureAwait(false);
                if (passed.HasValue) reviews.OfferAfterBuild(sender, request.MessageId, passed.Value);
                else reviews.Offer(sender, request.MessageId, Enum.Parse<ComputerReviewKind>(field.Key), build);
                await reviews.NotifyAsync().ConfigureAwait(false);
            }
            else if (values.Count == 1 && values.TryGetValue("Survey", out var question) && participant != null)
            {
                await participant.RequireEnrollmentAsync(sender.PeerId, cancellationToken).ConfigureAwait(false);
                var survey = question.Deserialize<MaintenanceSurvey>() ?? throw new InvalidDataException();
                evidence = (await participant.InspectAsync(survey, null, false, cancellationToken).ConfigureAwait(false)).Evidence;
            }
            else if (values.Count != 1 || !values.TryGetValue("Status", out var value) || value.ValueKind != JsonValueKind.True)
                throw new InvalidDataException("Expected a status request.");
            var status = Local with { Build = reviews.ResultFor(sender), Maintenance = evidence };
            return await SealAsync(new OneWireEnvelope
            {
                SourcePeerId = request.TargetPeerId, TargetPeerId = request.SourcePeerId,
                MessageType = OneWireMessageType.CapabilityResponse, CapabilityKey = capability,
                CorrelationId = request.CorrelationId, ReplyToMessageId = request.MessageId,
                ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(30),
                Properties = new() { ["Status"] = JsonSerializer.SerializeToElement(status) }
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Computer check rejected ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Require the dedicated key-bound computer ID and live MFA trust at each exchange.</summary>
    /// <param name="peerId">Identity on the other end of the link.</param>
    /// <param name="token">Cancels trust lookup.</param>
    /// <returns>The local computer identity and the matching current trust grant.</returns>
    private async Task<(string LocalId, OneWireTrustedPeerDescriptor Peer)> RequireLinkAsync(string peerId, CancellationToken token)
    {
        try
        {
            var descriptor = await security.GetPublicDescriptorAsync(token).ConfigureAwait(false);
            var local = OneWireComputerStatus.PeerPrefix + descriptor.Fingerprint;
            var now = DateTimeOffset.UtcNow;
            var peer = (await security.GetTrustedPeersAsync(token).ConfigureAwait(false)).SingleOrDefault(p => p.PeerId == peerId);
            if (descriptor.Fingerprint is not { Length: 64 } || local == peerId || peer is null ||
                peer.Fingerprint is not { Length: 64 } || !peer.Fingerprint.All(char.IsAsciiHexDigit) ||
                peer.PeerId != OneWireComputerStatus.PeerPrefix + peer.Fingerprint ||
                peer.TrustLevel < OneWireTrustLevel.MfaVerified ||
                !(peer.ValidUntilUtc > now && peer.MfaVerifiedUntilUtc > now))
                throw new InvalidDataException("Both computers need current, separate MFA-approved computer tickets.");
            return (local, peer);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot use the computer link ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Fail closed when trust disappears before sending.</summary>
    /// <param name="message">Outbound status envelope to protect in place.</param>
    /// <param name="token">Cancels protection.</param>
    /// <returns>Sealed 1-Wire JSON.</returns>
    private async Task<string> SealAsync(OneWireEnvelope message, CancellationToken token)
    {
        try
        {
            await security.ProtectOutgoingAsync(message, token).ConfigureAwait(false);
            if (message.SecurityMode != OneWireSecurityMode.EncryptedAndSigned || message.Properties != null ||
                string.IsNullOrEmpty(message.Signature) || string.IsNullOrEmpty(message.EncryptedPayload))
                throw new CryptographicException("Computer checks require an encrypted signed frame.");
            return codec.Serialize(message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Computer message protection failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Verify the peer, message scope, expiration and replay window before reading status.</summary>
    /// <param name="message">Incoming protected status envelope.</param>
    /// <param name="kind">Expected request or reply direction.</param>
    /// <param name="capability">The capability required by this route.</param>
    /// <param name="token">Cancels authentication.</param>
    /// <returns>The verified trust binding for this message.</returns>
    private async Task<OneWireTrustedPeerDescriptor> OpenAsync(OneWireEnvelope message, OneWireMessageType kind, string capability, CancellationToken token)
    {
        try
        {
            if (message.MessageType != kind || message.CapabilityKey != capability ||
                message.SecurityMode != OneWireSecurityMode.EncryptedAndSigned || message.ExecutionMode != OneWireExecutionMode.Once ||
                message.ExpiresUtc is not { } expires || expires <= message.CreatedUtc || expires - message.CreatedUtc > TimeSpan.FromMinutes(1))
                throw new InvalidDataException("Unexpected computer message.");
            var (local, sender) = await RequireLinkAsync(message.SourcePeerId, token).ConfigureAwait(false);
            if (message.TargetPeerId != local || message.CreatedUtc < sender.TrustedUtc)
                throw new InvalidDataException("This message cannot be used for a computer check.");
            await security.UnprotectIncomingAsync(message, token).ConfigureAwait(false);
            if (!replay.TryAccept(message.SourcePeerId, message.MessageId, message.CreatedUtc))
                throw new InvalidDataException("The computer check has expired or was already processed.");
            return sender;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Computer reply verification failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Validate the origin before creating a request to the fixed status route.</summary>
    /// <param name="origin">Operator-supplied computer address.</param>
    /// <returns>Absolute HTTPS status endpoint.</returns>
    internal Uri ResolveEndpoint(string origin)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(origin) || origin.Length > 512 || origin.Any(char.IsWhiteSpace) ||
                origin.IndexOfAny(['?', '#', '@', '\\', '%']) >= 0 ||
                !Uri.TryCreate(origin, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps ||
                address.Port <= 0 || address.IsLoopback || address.AbsolutePath != "/" ||
                origin.IndexOf('/', "https://".Length) is var slash && slash >= 0 && slash != origin.Length - 1 ||
                address.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6) ||
                IPAddress.TryParse(address.DnsSafeHost, out var ip) && !network.IsPrivateAddress(ip))
                throw new ArgumentException("Enter a private HTTPS address and port without a path.", nameof(origin));
            return new Uri(address, OneWireComputerStatus.Route);
        }
        catch (ArgumentException)
        {
            logger.LogWarning("A computer address was not a private HTTPS origin.");
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Computer address check failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Connect to a checked private address for a certificate preview or a single HTTPS request.</summary>
    /// <param name="endpoint">Requested origin, with proxies and redirects disabled.</param>
    /// <param name="token">Cancels resolution and socket connection.</param>
    /// <returns>A stream whose ownership passes to the handler.</returns>
    private async ValueTask<Stream> ConnectPrivateAsync(DnsEndPoint endpoint, CancellationToken token)
    {
        try
        {
            var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, token).ConfigureAwait(false);
            if (addresses.Length == 0 || !addresses.All(network.IsPrivateAddress))
                throw new HttpRequestException("The selected host must resolve to private network addresses only.");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(addresses, endpoint.Port, token).ConfigureAwait(false);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Private HTTPS connection unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Keep peer-supplied display fields limited to the supported runtime vocabulary.</summary>
    /// <param name="status">Authenticated status from the selected peer.</param>
    /// <returns>Whether the application version, platform, CPU labels and instance can be displayed.</returns>
    internal bool ValidStatus(OneWireComputerStatus status)
    {
        try
        {
            return status.Instance != Guid.Empty &&
                (status.Build?.HandbookSha256 is not { } digest || status.Build.State == "Passed" && digest.Length == 64 && digest.All(char.IsAsciiHexDigit)) &&
                (status.SourceCommit == null || status.SourceCommit is { Length: 40 or 64 } && status.SourceCommit.All(char.IsAsciiHexDigit)) &&
                (status.Build == null || status.Build.RequestId != Guid.Empty && status.Build.State is
                    "Pending" or "Running" or "Dismissed" or "Expired" or "Passed" or "Failed" or "Incomplete") &&
                Version.TryParse(status.Version, out var version) &&
                version.Build >= 0 && version.Revision < 0 && version.ToString(3) == status.Version &&
                status.Platform is "Windows" or "Linux" or "macOS" or "Other" &&
                Enum.GetNames<Architecture>().Contains(status.Architecture, StringComparer.Ordinal) &&
                Enum.GetNames<Architecture>().Contains(status.ProcessArchitecture, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Invalid computer status ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
