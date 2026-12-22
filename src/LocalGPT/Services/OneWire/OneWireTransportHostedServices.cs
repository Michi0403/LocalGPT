using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace LocalGPT.Services.OneWire;

/// <summary>
/// Coordinates one wire TCP behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
/// <param name="options">Options containing the caller-supplied values that control this operation.</param>
/// <param name="codec">One wire envelope codec dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="security">One wire runtime security service dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="dispatcher">One wire message dispatcher dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="connections">One wire connection registry dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="peers">One wire peer registry dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="transportSecurityPolicy">One wire transport security policy dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="dispatchContextFactory">One wire dispatch context factory dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="listenAddressResolver">One wire listen address resolver dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="taskRunner">Supervised task runner dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
/// <param name="traffic">Journals every packet received or sent on each TCP link.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class OneWireTcpHostedService(
    IOptions<OneWireOptions> options,
    IOneWireEnvelopeCodec codec,
    IOneWireRuntimeSecurityService security,
    IOneWireMessageDispatcher dispatcher,
    IOneWireConnectionRegistry connections,
    IOneWirePeerRegistry peers,
    IOneWireTransportSecurityPolicy transportSecurityPolicy,
    IOneWireDispatchContextFactory dispatchContextFactory,
    IOneWireListenAddressResolver listenAddressResolver,
    ISupervisedTaskRunner taskRunner,
    IOneWireTrafficJournal traffic,
    ILogger<OneWireTcpHostedService> logger) : BackgroundService
{
    /// <summary>
    /// Performs execute as part of the one wire TCP service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="stoppingToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled)
            return;
        TcpListener? listener = null;
        try
        {
            var listenAddress = listenAddressResolver.Resolve(options.Value);
            // Windows can reserve 51140 inside a dynamic Hyper-V/WSL excluded range (SocketError.AccessDenied, 10013)
            // until the next reboot or until the range moves. Keep retrying instead of silently leaving 1-Wire dead.
            while (true)
            {
                try
                {
                    listener = new TcpListener(listenAddress, Program.OneWirePort);
                    listener.Start();
                    break;
                }
                catch (SocketException bindException) when (!stoppingToken.IsCancellationRequested && options.Value.ListenRetrySeconds > 0)
                {
                    listener?.Stop();
                    listener = null;
                    var cause = bindException.SocketErrorCode == SocketError.AccessDenied
                        ? "Windows reserved this port (check 'netsh int ipv4 show excludedportrange protocol=tcp'; WSL/Hyper-V ranges move after reboot) or change OneWire:ServicePort"
                        : bindException.SocketErrorCode == SocketError.AddressAlreadyInUse
                            ? "another process (or a second LocalGPT instance) already listens on this port"
                            : bindException.SocketErrorCode.ToString();
                    logger.LogError(bindException, "The 1-Wire TCP listener could not bind to {Address}:{Port}: {Cause}. Retrying in {Seconds}s (OneWire:ListenRetrySeconds).",
                        listenAddress, Program.OneWirePort, cause, options.Value.ListenRetrySeconds);
                    await Task.Delay(TimeSpan.FromSeconds(options.Value.ListenRetrySeconds), stoppingToken).ConfigureAwait(false);
                }
            }
            logger.LogInformation("LocalGPT 1-Wire service listening on {Address}:{Port}. LAN transport is {LanState}.",
                listenAddress, Program.OneWirePort, options.Value.EnableLanTransport ? "enabled" : "disabled");
            while (!stoppingToken.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(stoppingToken).ConfigureAwait(false);
                taskRunner.Run(
                    nameof(OneWireTcpHostedService),
                    "HandleClient",
                    token => HandleClientAsync(client, token),
                    stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
        catch (SocketException ex)
        {
            logger.LogError(ex, "The optional 1-Wire TCP listener could not bind to port {Port}. LocalGPT web/installer bootstrap remains active.", Program.OneWirePort);
        }
        finally { listener?.Stop(); }
    }

    /// <summary>
    /// Handles client as part of the one wire TCP service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="client">Tcp client dependency used by the one wire TCP workflow to provide the corresponding application capability.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken)
    {
        string peerId = string.Empty;
        var registrationId = Guid.Empty;
        var transportConnectionId = Guid.NewGuid();
        var remoteEndPoint = client.Client.RemoteEndPoint as IPEndPoint;
        var remoteAddress = remoteEndPoint?.Address;
        var remoteEndpointText = remoteEndPoint?.ToString() ?? string.Empty;
        var isLoopback = transportSecurityPolicy.IsLoopback(remoteAddress);
        var writeGate = new SemaphoreSlim(1, 1);
        try
        {
            using (client)
            using (var stream = client.GetStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8, false, 8192, leaveOpen: true))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 8192, leaveOpen: true) { AutoFlush = true })
            {
                async Task Sender(OneWireEnvelope message, CancellationToken token)
                {
                    // The plaintext is captured before protection encrypts it; the frame is journaled as written.
                    var plaintext = traffic.CapturePlaintext(message);
                    var frame = string.Empty;
                    try
                    {
                        var verifiedDocument = message.CapabilityKey == PublisherDocumentDeliveryStore.Capability &&
                            (message.MessageType == OneWireMessageType.WorkStatusRequest && (message.Properties?.ContainsKey("TypedWorkbook") == true || message.Properties?.ContainsKey("ExistingDocument") == true) ||
                                message.MessageType == OneWireMessageType.Invoke &&
                                message.Properties?.TryGetValue("Parameters", out var parameters) == true &&
                                parameters.ValueKind == JsonValueKind.Object &&
                                (parameters.TryGetProperty("workbook", out _) || parameters.TryGetProperty("transcript", out _)));
                        await security.ProtectOutgoingAsync(message, token).ConfigureAwait(false);
                        if ((!isLoopback || verifiedDocument) && transportSecurityPolicy.RequiresProtectedTransport(message.MessageType) &&
                            !transportSecurityPolicy.IsProtected(message))
                        {
                            throw new System.Security.Cryptography.CryptographicException(
                                "This 1-Wire operation requires MFA-verified message protection before application data can be sent.");
                        }
                        frame = codec.Serialize(message);
                        await writeGate.WaitAsync(token).ConfigureAwait(false);
                        try { await writer.WriteLineAsync(frame.AsMemory(), token).ConfigureAwait(false); }
                        finally { writeGate.Release(); }
                    }
                    catch (Exception sendException) when (sendException is not OperationCanceledException)
                    {
                        traffic.Record(new OneWireTrafficRecord
                        {
                            Direction = OneWireTrafficDirections.Sent, Transport = OneWireTrafficTransports.Tcp, PeerId = peerId,
                            RemoteEndpoint = remoteEndpointText, RawFrame = frame, Envelope = message, PlaintextJson = plaintext,
                            Error = sendException.Message
                        });
                        throw;
                    }
                    traffic.Record(new OneWireTrafficRecord
                    {
                        Direction = OneWireTrafficDirections.Sent, Transport = OneWireTrafficTransports.Tcp, PeerId = peerId,
                        RemoteEndpoint = remoteEndpointText, RawFrame = frame, Envelope = message, PlaintextJson = plaintext
                    });
                }

                while (!cancellationToken.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                    if (line is null)
                        break;
                    OneWireEnvelope? envelope = null;
                    try
                    {
                        if (Encoding.UTF8.GetByteCount(line) > Math.Clamp(options.Value.MaximumMessageBytes, 4096, OneWireProtocol.MaximumMessageBytes))
                            throw new InvalidDataException("The 1-Wire message is too large.");
                        envelope = codec.DeserializeAndValidate(line);
                        await security.UnprotectIncomingAsync(envelope, cancellationToken).ConfigureAwait(false);

                        if (string.IsNullOrWhiteSpace(peerId))
                        {
                            if (envelope.MessageType != OneWireMessageType.Hello || string.IsNullOrWhiteSpace(envelope.SourcePeerId))
                                throw new InvalidDataException("A TCP 1-Wire connection must establish its peer identity with Hello before sending other messages.");
                            if (string.Equals(envelope.SourcePeerId, "localgpt", StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("An external 1-Wire connection cannot claim the LocalGPT internal peer identity.");
                            peerId = envelope.SourcePeerId;
                            registrationId = connections.RegisterOwned(peerId, Sender);
                        }
                        else if (!string.Equals(envelope.SourcePeerId, peerId, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidDataException("The 1-Wire SourcePeerId changed after the transport identity was established.");
                        }
                    }
                    catch (Exception receiveException) when (receiveException is not OperationCanceledException)
                    {
                        traffic.Record(new OneWireTrafficRecord
                        {
                            Direction = OneWireTrafficDirections.Received, Transport = OneWireTrafficTransports.Tcp, PeerId = peerId,
                            RemoteEndpoint = remoteEndpointText, RawFrame = line, Envelope = envelope, Error = receiveException.Message
                        });
                        throw;
                    }
                    traffic.Record(new OneWireTrafficRecord
                    {
                        Direction = OneWireTrafficDirections.Received, Transport = OneWireTrafficTransports.Tcp, PeerId = peerId,
                        RemoteEndpoint = remoteEndpointText, RawFrame = line, Envelope = envelope
                    });

                    var accepted = envelope ?? throw new InvalidDataException("The 1-Wire frame produced no envelope.");
                    var context = dispatchContextFactory.CreateExternal(peerId, transportConnectionId, isLoopback, "tcp");
                    var response = await dispatcher.DispatchAsync(accepted, context, cancellationToken).ConfigureAwait(false);
                    if (response is not null)
                        await Sender(response, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or SocketException or System.Security.Cryptography.CryptographicException)
        {
            logger.LogWarning(ex, "A 1-Wire peer connection ended after a protocol, security, or transport error.");
        }
        finally
        {
            writeGate.Dispose();
            if (!string.IsNullOrWhiteSpace(peerId) && registrationId != Guid.Empty && connections.Unregister(peerId, registrationId))
                peers.SetConnected(peerId, false);
        }
    }


}

/// <summary>
/// Coordinates one wire discovery behavior for the application, centralizing the workflow, policy, and diagnostics needed by its callers.
/// </summary>
/// <param name="options">Options containing the caller-supplied values that control this operation.</param>
/// <param name="security">One wire runtime security service dependency used by the one wire discovery workflow to provide the corresponding application capability.</param>
/// <param name="codec">One wire envelope codec dependency used by the one wire discovery workflow to provide the corresponding application capability.</param>
/// <param name="traffic">Journals every discovery beacon that is sent.</param>
/// <param name="logger">Logger used to record diagnostics produced while the operation runs.</param>
public sealed class OneWireDiscoveryHostedService(
    IOptions<OneWireOptions> options,
    IOneWireRuntimeSecurityService security,
    IOneWireEnvelopeCodec codec,
    IOneWireTrafficJournal traffic,
    ILogger<OneWireDiscoveryHostedService> logger) : BackgroundService
{
    /// <summary>
    /// Performs execute as part of the one wire discovery service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="stoppingToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            if (!options.Value.Enabled || !options.Value.EnableDiscovery)
                return;
            using var udp = new UdpClient { EnableBroadcast = true };
            var interval = TimeSpan.FromSeconds(Math.Clamp(options.Value.BroadcastIntervalSeconds, 2, 60));
            using var timer = new PeriodicTimer(interval);
            do
            {
                try
                {
                    var address = options.Value.EnableLanTransport
                        ? (IPAddress.TryParse(options.Value.BroadcastAddress, out var parsed) ? parsed : IPAddress.Broadcast)
                        : IPAddress.Loopback;
                    var publicSecurity = await security.GetPublicDescriptorAsync(stoppingToken).ConfigureAwait(false);
                    var advertisement = new OneWirePeerAdvertisement
                    {
                        PeerId = "localgpt",
                        DisplayName = "LocalGPT",
                        Application = "LocalGPT",
                        ApplicationVersion = "2.3.6-organic-wire",
                        HostName = Environment.MachineName,
                        Address = options.Value.EnableLanTransport ? "0.0.0.0" : "127.0.0.1",
                        ServicePort = Program.OneWirePort,
                        DiscoveryPort = Program.OneWireDiscoveryPort,
                        WebBaseUrl = Program.BaseUrl,
                        IsConnected = true,
                        TransportKind = OneWireTransportKind.Tcp,
                        SupportedTransports = ["tcp", "http-json"],
                        Security = publicSecurity
                    };
                    // UDP is only the small discovery beacon. The full DXFunction/skill/hardware directory is
                    // requested over the established TCP link after both frontends approve the connection.
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(advertisement, codec.JsonOptions);
                    if (bytes.Length > OneWireProtocol.MaximumDiscoveryBytes)
                        throw new InvalidDataException($"The compact 1-Wire discovery advertisement is unexpectedly large ({bytes.Length} bytes).");
                    var beacon = Encoding.UTF8.GetString(bytes);
                    var target = new IPEndPoint(address, Program.OneWireDiscoveryPort);
                    await udp.SendAsync(bytes, bytes.Length, target).ConfigureAwait(false);
                    traffic.Record(new OneWireTrafficRecord
                    {
                        Direction = OneWireTrafficDirections.Sent, Transport = OneWireTrafficTransports.UdpDiscovery,
                        PeerId = "broadcast", RemoteEndpoint = target.ToString(), RawFrame = beacon, PlaintextJson = beacon,
                        MessageType = "DiscoveryBeacon"
                    });
                    if (options.Value.EnableLanTransport && !IPAddress.IsLoopback(address))
                    {
                        // Preserve same-machine discovery even when LAN transport is explicitly enabled.
                        var loopbackTarget = new IPEndPoint(IPAddress.Loopback, Program.OneWireDiscoveryPort);
                        await udp.SendAsync(bytes, bytes.Length, loopbackTarget).ConfigureAwait(false);
                        traffic.Record(new OneWireTrafficRecord
                        {
                            Direction = OneWireTrafficDirections.Sent, Transport = OneWireTrafficTransports.UdpDiscovery,
                            PeerId = "broadcast", RemoteEndpoint = loopbackTarget.ToString(), RawFrame = beacon, PlaintextJson = beacon,
                            MessageType = "DiscoveryBeacon"
                        });
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) when (ex is SocketException or InvalidOperationException or InvalidDataException)
                {
                    logger.LogWarning(ex, "Optional LocalGPT 1-Wire discovery broadcast failed; web/installer bootstrap is unaffected.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("OneWireDiscoveryHostedService.ExecuteAsync failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }
}
