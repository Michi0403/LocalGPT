using System.Net;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using LocalGPT.BusinessObjects;
using LocalGPT.WireProtocol;

namespace LocalGPT.Services.OneWire;

public sealed partial class OneWireComputerCheckService
{
    private readonly object pairingGate = new();
    private OneWirePairingTicket? offered;
    private TaskCompletionSource<OneWirePairingTicket>? incoming;

    /// <summary>Wait for exactly one signed public ticket while the local operator has pairing open.</summary>
    /// <param name="local">The short-lived computer identity displayed on this computer.</param>
    /// <param name="token">Cancels when the operator closes the offer or leaves the screen.</param>
    /// <returns>The other public identity for local comparison. This never approves a peer.</returns>
    internal async Task<OneWirePairingTicket> ReceiveComputerAsync(OneWirePairingTicket local, CancellationToken token)
    {
        var pending = new TaskCompletionSource<OneWirePairingTicket>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            token.ThrowIfCancellationRequested();
            var remaining = local.ExpiresUtc - DateTimeOffset.UtcNow;
            lock (pairingGate)
            {
                if (!options.Value.Enabled || incoming != null || remaining <= TimeSpan.Zero)
                    throw new InvalidDataException("Pairing is unavailable or already open.");
                offered = local;
                incoming = pending;
            }
            return await pending.Task.WaitAsync(remaining, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Computer pairing window closed ({Type}).", ex.GetType().Name);
            throw;
        }
        finally
        {
            lock (pairingGate)
            {
                if (incoming == pending)
                {
                    incoming = null;
                    offered = null;
                }
            }
        }
    }

    /// <summary>Exchange only public identity material through a single operator-opened window.</summary>
    /// <param name="frame">Size-limited signed computer ticket from the private HTTPS controller.</param>
    /// <returns>The local public ticket. No MFA or trust operation is available from the network.</returns>
    internal string ExchangePublicTicket(string frame)
    {
        try
        {
            OneWirePairingTicket local;
            lock (pairingGate)
            {
                if (!options.Value.Enabled || offered == null || incoming?.Task.IsCompleted != false ||
                    offered.ExpiresUtc <= DateTimeOffset.UtcNow)
                    throw new InvalidDataException("Pairing is closed.");
                local = offered;
            }
            var remote = ReadComputerTicket(frame, local);
            var reply = JsonSerializer.Serialize(local);
            lock (pairingGate)
            {
                if (offered != local || !options.Value.Enabled || local.ExpiresUtc <= DateTimeOffset.UtcNow ||
                    incoming?.TrySetResult(remote) != true)
                    throw new InvalidDataException("Pairing window changed.");
            }
            return reply;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug("Computer ticket exchange declined ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Validate the signed identity and restrict this exchange to another LocalGPT computer.</summary>
    /// <param name="frame">Public ticket from a bounded HTTPS message.</param>
    /// <param name="local">Identity currently in use by the operator.</param>
    /// <returns>The validated remote public ticket for comparison.</returns>
    private OneWirePairingTicket ReadComputerTicket(string frame, OneWirePairingTicket local)
    {
        try
        {
            var ticket = JsonSerializer.Deserialize<OneWirePairingTicket>(frame);
            var now = DateTimeOffset.UtcNow;
            if (ticket == null || ticket.Application != "LocalGPT" || ticket.ProtocolVersion != OneWireProtocol.Version ||
                ticket.Fingerprint is not { Length: 64 } || !ticket.Fingerprint.All(char.IsAsciiHexDigit) ||
                ticket.PeerId != OneWireComputerStatus.PeerPrefix + ticket.Fingerprint ||
                ticket.DisplayName != $"LocalGPT · {ticket.Fingerprint[..12]}" ||
                string.Equals(ticket.Fingerprint, local.Fingerprint, StringComparison.OrdinalIgnoreCase) ||
                ticket.CreatedUtc > now.AddMinutes(1) || ticket.ExpiresUtc <= ticket.CreatedUtc ||
                ticket.ExpiresUtc - ticket.CreatedUtc > TimeSpan.FromMinutes(16))
                throw new InvalidDataException("Expected another computer's current public ticket.");
            security.ValidateBrowserTicket(ticket);
            return ticket;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Invalid computer ticket ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Read the local server certificate fingerprint for comparison on the second screen.</summary>
    /// <param name="listener">Startup snapshot of the configured HTTPS server.</param>
    /// <returns>SHA-256 of the public certificate, never the private key.</returns>
    internal string LocalCertificate(CompanionListener listener)
    {
        try
        {
            if (!listener.Tls || listener.ServerDer == null) throw new InvalidDataException("Enable private HTTPS first.");
            return Convert.ToHexString(SHA256.HashData(listener.ServerDer));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Private HTTPS certificate unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Preview the TLS certificate only. No HTTP, ticket or credential is sent on this connection.</summary>
    /// <param name="origin">Private computer address selected on the local screen.</param>
    /// <param name="token">Cancels the connection and certificate preview.</param>
    /// <returns>Candidate leaf fingerprint that must be compared on the other computer.</returns>
    internal async Task<string> PreviewCertificateAsync(string origin, CancellationToken token)
    {
        try
        {
            if (!options.Value.Enabled) throw new InvalidDataException("1-Wire is disabled.");
            var uri = ResolveEndpoint(origin);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            await using var stream = await ConnectPrivateAsync(new DnsEndPoint(uri.DnsSafeHost, uri.Port), timeout.Token).ConfigureAwait(false);
            using var tls = new SslStream(stream, leaveInnerStreamOpen: true);
            string? candidate = null;
            var settings = new SslClientAuthenticationOptions
            {
                TargetHost = uri.IdnHost,
                CertificateChainPolicy = new X509ChainPolicy { DisableCertificateDownloads = true, RevocationMode = X509RevocationMode.NoCheck },
                RemoteCertificateValidationCallback = (_, certificate, chain, errors) =>
                {
                    candidate = CertificateFingerprint(certificate, chain, errors);
                    return errors == SslPolicyErrors.None && candidate != null;
                }
            };
            try { await tls.AuthenticateAsClientAsync(settings, timeout.Token).ConfigureAwait(false); }
            catch (AuthenticationException) when (candidate != null)
            {
                // A private issuer can fail system trust. The failed stream is never reused.
                logger.LogDebug("Local certificate comparison required.");
            }
            token.ThrowIfCancellationRequested();
            return candidate ?? throw new InvalidDataException("The server certificate is unsuitable.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Certificate preview unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Limit operator pins to current, name-matched certificates with no errors beyond a private issuer.</summary>
    /// <param name="certificate">Presented server certificate.</param>
    /// <param name="chain">TLS policy evaluation for the selected hostname.</param>
    /// <param name="errors">Platform certificate and name checks.</param>
    /// <returns>The exact leaf SHA-256 or null for a disallowed certificate.</returns>
    private string? CertificateFingerprint(X509Certificate? certificate, X509Chain? chain, SslPolicyErrors errors)
    {
        try
        {
            const X509ChainStatusFlags issuer = X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain;
            if (certificate is not X509Certificate2 leaf || chain == null ||
                (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0 ||
                leaf.NotBefore.ToUniversalTime() > DateTime.UtcNow || leaf.NotAfter.ToUniversalTime() <= DateTime.UtcNow ||
                chain.ChainStatus.Any(s => (s.Status & ~issuer) != 0) ||
                (errors != SslPolicyErrors.None && !chain.ChainStatus.Any(s => (s.Status & issuer) != 0))) return null;
            return leaf.GetCertHashString(HashAlgorithmName.SHA256);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Server certificate comparison failed ({Type}).", ex.GetType().Name);
            return null;
        }
    }

    /// <summary>Create one private client. A saved pin is mandatory even if system trust would accept a replacement.</summary>
    /// <param name="pin">Compared server leaf fingerprint or null for legacy system trust.</param>
    /// <returns>Caller-owned client with bounded responses, no redirects, proxy or cookies.</returns>
    private HttpClient PrivateClient(string? pin)
    {
        try
        {
            var handler = new SocketsHttpHandler
            {
                UseProxy = false, AllowAutoRedirect = false, UseCookies = false, MaxResponseHeadersLength = 16,
                ConnectCallback = (context, token) => ConnectPrivateAsync(context.DnsEndPoint, token)
            };
            if (pin != null)
            {
                handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy { DisableCertificateDownloads = true, RevocationMode = X509RevocationMode.NoCheck };
                handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, chain, errors) =>
                    pin.Length == 64 && CertificateFingerprint(certificate, chain, errors) == pin;
            }
            return new HttpClient(handler) { MaxResponseContentBufferSize = MaximumBytes, Timeout = TimeSpan.FromSeconds(12) };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Private computer client unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Send a public computer ticket to the fixed pairing endpoint after explicit certificate comparison.</summary>
    /// <param name="origin">Operator-selected private origin.</param>
    /// <param name="pin">Exact server fingerprint verified on the other screen.</param>
    /// <param name="local">Public ticket displayed to this operator.</param>
    /// <param name="token">Cancels the exchange.</param>
    /// <returns>Verified public ticket for a second, local identity and MFA decision.</returns>
    internal async Task<OneWirePairingTicket> SendComputerAsync(string origin, string pin, OneWirePairingTicket local, CancellationToken token)
    {
        try
        {
            if (!options.Value.Enabled || pin is not { Length: 64 } || local.ExpiresUtc <= DateTimeOffset.UtcNow)
                throw new InvalidDataException("Check the computer certificate again.");
            var uri = new Uri(ResolveEndpoint(origin), "/" + OneWireComputerStatus.PairRoute);
            using var client = PrivateClient(pin);
            using var body = new StringContent(JsonSerializer.Serialize(local), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(uri, body, token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentType?.MediaType != "application/json")
                throw new InvalidDataException("The other computer did not accept pairing.");
            return ReadComputerTicket(await response.Content.ReadAsStringAsync(token).ConfigureAwait(false), local);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Direct pairing failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
