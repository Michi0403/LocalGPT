namespace LocalGPT.BusinessObjects;

/// <summary>Application-host settings. The loopback endpoint remains authoritative while RemoteEndpoint adds optional LAN/VPN access.</summary>
public sealed class LocalGptHostOptions
{
    /// <summary>
    /// Gets or sets the port value that forms part of the LocalGPT host state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The port value exposed by <see cref="LocalGptHostOptions"/>.</value>
    public int Port { get; set; } = 5000;
    /// <summary>
    /// Gets or sets the remote endpoint that identifies the network or application endpoint associated with this LocalGPT host state.
    /// </summary>
    /// <value>The remote endpoint value exposed by <see cref="LocalGptHostOptions"/>.</value>
    public RemoteWebEndpointOptions RemoteEndpoint { get; set; } = new();
    /// <summary>
    /// Gets or sets the mcp gateway value that forms part of the local GPT host state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The MCP gateway configuration exposed by the LocalGPT host.</value>
    public McpGatewayOptions McpGateway { get; set; } = new();
}

/// <summary>Optional second Kestrel endpoint for LAN/VPN/browser access. The historical loopback endpoint remains authoritative.</summary>
public sealed class RemoteWebEndpointOptions
{
    /// <summary>
    /// Defines the section name constant used by <see cref="RemoteWebEndpointOptions"/> so callers and internal logic share the same stable value.
    /// </summary>
    public const string SectionName = "LocalGPT:RemoteEndpoint";

    /// <summary>Explicit opt-in. A command-line/environment/configured remote port also opts in.</summary>
    /// <value>The enabled value exposed by <see cref="RemoteWebEndpointOptions"/>.</value>
    public bool Enabled { get; set; }

    /// <summary>IP address to bind. Use 0.0.0.0 for all IPv4 interfaces or :: for all IPv6 interfaces.</summary>
    /// <value>The address value exposed by <see cref="RemoteWebEndpointOptions"/>.</value>
    public string Address { get; set; } = "0.0.0.0";

    /// <summary>Optional local DNS identity scoped to the adapter and subnet selected in the TLS wizard.</summary>
    public LanNameBinding? LanName { get; set; }

    /// <summary>Secondary listener port. Zero keeps the endpoint disabled.</summary>
    /// <value>The port value exposed by <see cref="RemoteWebEndpointOptions"/>.</value>
    public int Port { get; set; }

    /// <summary>Optional PFX/PKCS#12 certificate path. When set, the secondary endpoint uses HTTPS.</summary>
    /// <value>The certificate path value exposed by <see cref="RemoteWebEndpointOptions"/>.</value>
    public string CertificatePath { get; set; } = string.Empty;

    /// <summary>Optional PFX password. Prefer an environment variable over persisting a reusable production secret.</summary>
    /// <value>The certificate password value exposed by <see cref="RemoteWebEndpointOptions"/>.</value>
    public string CertificatePassword { get; set; } = string.Empty;
}

/// <summary>Operator-approved scope for following DHCP leases without changing the paired HTTPS origin.</summary>
/// <param name="Name">Exact DNS subject alternative name, without a scheme, port or wildcard.</param>
/// <param name="Address">Original private address, which anchors the address family and subnet.</param>
/// <param name="InterfaceId">Local adapter selected during setup.</param>
/// <param name="PrefixLength">Original network prefix length. A different prefix requires review.</param>
public sealed record LanNameBinding(string Name, string Address, string InterfaceId, int PrefixLength);
