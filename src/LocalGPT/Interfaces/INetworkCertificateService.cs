using LocalGPT.BusinessObjects;
using System.Net;

namespace LocalGPT.Interfaces;

/// <summary>
/// Defines the contract for network certificate behavior, allowing callers to depend on the capability without coupling to a concrete implementation.
/// </summary>
public interface INetworkCertificateService
{
    /// <summary>Use the same address policy for certificate recipients and peer connections.</summary>
    /// <param name="ip">Normalized IPv4 or native IPv6 address to check.</param>
    /// <returns>True for private, shared carrier and unique local IPv6 addresses.</returns>
    bool IsPrivateAddress(IPAddress ip);

    /// <summary>List current private LAN and VPN addresses that can be used for a host certificate.</summary>
    /// <returns>Distinct IP literals in deterministic order, with IPv4 first.</returns>
    IReadOnlyList<string> GetLanAddresses();

    /// <summary>Prepare a host-only server identity without writing files or changing any settings.</summary>
    /// <param name="address">One operator-selected private address on this computer.</param>
    /// <param name="binding">Optional verified DNS identity on the selected interface.</param>
    /// <returns>Fresh local request. The generated PFX password stays on the host.</returns>
    NetworkCertificateCreateRequest PrepareLanRequest(string address, LanNameBinding? binding = null);

    /// <summary>Check that an exact DNS name currently identifies the selected private address.</summary>
    /// <param name="address">Private interface selected locally.</param>
    /// <param name="name">Fully qualified DNS or multicast DNS name.</param>
    /// <param name="cancellationToken">Stops name resolution.</param>
    /// <returns>The verified adapter and subnet to stage for review.</returns>
    Task<LanNameBinding> CheckLanNameAsync(string address, string name, CancellationToken cancellationToken = default);

    /// <summary>Resolve the approved DNS identity only within its original private interface scope.</summary>
    /// <param name="binding">Name, adapter and prefix approved by the operator.</param>
    /// <param name="cancellationToken">Stops name resolution during shutdown.</param>
    /// <returns>The current eligible local address or null while disconnected or ambiguous.</returns>
    Task<IPAddress?> ResolveLanNameAsync(LanNameBinding binding, CancellationToken cancellationToken);

    /// <summary>Read the public certificate for a previously created LAN host after verifying the issuing chain.</summary>
    /// <param name="listener">The active HTTPS listener's public startup information.</param>
    /// <returns>A verified public trust file, or null for a different certificate or a missing file.</returns>
    NetworkTrustFile? ReadLanTrust(CompanionListener listener);

    /// <summary>Resolve the running listener's public issuer for a direct, private HTTPS connection.</summary>
    /// <param name="listener">Startup identity, independent of draft settings.</param>
    /// <param name="local">Address on which the request arrived.</param>
    /// <param name="port">Actual local port of the accepted connection.</param>
    /// <param name="peer">Client address on the LAN or VPN.</param>
    /// <param name="serverName">Name from the actual TLS handshake, required when using DNS coverage after an IP change.</param>
    /// <returns>Verified public certificate or null when the interface, peer or issuer is ineligible.</returns>
    NetworkTrustFile? ReadLanDownload(CompanionListener listener, IPAddress? local, int port, IPAddress? peer, string? serverName = null);

    /// <summary>Compare this host's active private interfaces to the HTTPS certificate checked at startup.</summary>
    /// <param name="listener">The current process's listener, independent of pending configuration changes.</param>
    /// <returns>Applicable LAN or VPN origins, with the approved DNS identity first. No remote requests are made.</returns>
    IReadOnlyList<CompanionAddress> GetCompanionAddresses(CompanionListener listener);

    /// <summary>
    /// Creates default request as part of the network certificate service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <returns>The network certificate create request produced by the operation.</returns>
    NetworkCertificateCreateRequest CreateDefaultRequest();
    /// <summary>Checks that the selected certificate path is an existing PFX file on the LocalGPT host.</summary>
    /// <param name="path">User-selected local certificate path.</param>
    /// <returns>True when the path identifies an existing PFX file.</returns>
    bool IsExistingPfxFile(string? path);
    /// <summary>
    /// Performs create as part of the network certificate service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="request">Request containing the caller-supplied values that control this operation.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The network certificate create result produced by the operation.</returns>
    Task<NetworkCertificateCreateResult> CreateAsync(NetworkCertificateCreateRequest request, CancellationToken cancellationToken = default);
}
