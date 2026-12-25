namespace LocalGPT.BusinessObjects;

/// <summary>Public certificate facts from host startup. No private key or PFX credentials are retained.</summary>
/// <param name="BindAddress">Effective interface selection of the optional web listener.</param>
/// <param name="Port">Effective port, or zero when disabled.</param>
/// <param name="Tls">Whether the listener was configured with HTTPS.</param>
/// <param name="ExpiresUtc">End of certificate validity, when available.</param>
/// <param name="SelfIssued">Whether issuer and subject are the same.</param>
/// <param name="IpNames">IP subject alternative names from the validated certificate.</param>
public sealed record CompanionListener(string BindAddress, int Port, bool Tls, DateTime? ExpiresUtc,
    bool SelfIssued, IReadOnlyList<System.Net.IPAddress> IpNames)
{
    /// <summary>Public server DER used to authenticate the associated trust file after restart.</summary>
    internal byte[]? ServerDer { get; init; }

    /// <summary>Exact DNS identities from the validated server certificate.</summary>
    internal IReadOnlyList<string> DnsNames { get; init; } = [];

    /// <summary>Optional approved DNS identity and interface scope.</summary>
    internal LanNameBinding? LanName { get; init; }

    /// <summary>True when the LAN worker manages this concrete TLS listener independently of loopback.</summary>
    internal bool Managed { get; init; }

    /// <summary>Confirmed Kestrel binding, cleared during reconfiguration or while disconnected.</summary>
    internal volatile System.Net.IPAddress? ActiveAddress;
}

/// <summary>A private address on this computer, checked against its HTTPS listener at display time.</summary>
/// <param name="Origin">HTTPS address including the port when required.</param>
/// <param name="Covered">An exact IP or DNS match, independent of the phone's certificate trust and network access.</param>
public sealed record CompanionAddress(string Origin, bool Covered);

/// <summary>Versioned mobile command. Identifiers are meaningful only within one approved session.</summary>
/// <param name="Id">Unique request identifier retained across an approval check.</param>
/// <param name="Models">Host-issued model identifiers, never endpoint URLs.</param>
/// <param name="Prompt">Plain-text message or instructions.</param>
/// <param name="Conversation">Optional previous chat created in this session.</param>
/// <param name="Team">Enabled Council key, or empty for a solo activity.</param>
/// <param name="Title">Calendar title.</param>
/// <param name="Start">First instant in the browser's selected time zone.</param>
/// <param name="Repeat">One of the calendar repeat options.</param>
/// <param name="Transcribe">Request local speech recognition for an attached WAV.</param>
/// <param name="RequiredResponse">Optional text the calendar must find in the returned answer before it accepts delivery.</param>
/// <param name="RequireFiles">Ask the Council to check for a returned artifact before marking work complete.</param>
/// <param name="Format">Optional explicit document type for the Council's delivery checks.</param>
/// <param name="AutoCouncil">Let the host choose an enabled team for this Council request.</param>
public sealed record CompanionRequest(Guid Id, string[] Models, string Prompt, Guid? Conversation = null,
    string Team = "", string Title = "", DateTimeOffset? Start = null, string Repeat = "Once", bool Transcribe = false,
    string RequiredResponse = "", bool RequireFiles = false, string Format = "", bool AutoCouncil = false);

/// <summary>Permissions explicitly selected on the host. A device never supplies this record.</summary>
/// <param name="Device">Friendly name shown to the approving operator.</param>
/// <param name="Media">Allow media uploads into the chat workspace.</param>
/// <param name="Calendar">Allow submission of meeting proposals for separate approval.</param>
/// <param name="Minutes">Access lifetime starting at deferred approval or at immediate connection.</param>
/// <param name="Councils">Allow one-off Council runs through the host scheduler.</param>
/// <param name="Tools">Offer Taco Gent's approved tool catalog and invocation path.</param>
/// <param name="Downloads">Allow verified outputs from this device's own jobs.</param>
public sealed record CompanionGrant(string Device, bool Media, bool Calendar, int Minutes,
    bool Councils = false, bool Tools = false, bool Downloads = false)
{
    /// <summary>One day by default for a newly approved browser.</summary>
    public const int DefaultMinutes = 1440;
    /// <summary>One week at most. A host restart or revocation always ends access earlier.</summary>
    public const int MaximumMinutes = 10080;
}

/// <summary>Session-bound request for a catalog entry. The host resolves the descriptor again before invocation.</summary>
/// <param name="Id">One submission identifier used to prevent duplicate execution.</param>
/// <param name="Key">Host-issued digest of the complete tool descriptor.</param>
/// <param name="Arguments">Arguments reviewed by the operator, subject to normal function policy.</param>
/// <param name="Model">Optional installed model used only by the separate, non-executing draft action.</param>
internal sealed record CompanionToolRequest(Guid Id, string Key, string Arguments, string Model = "");

/// <summary>Request for one file in a result belonging to this session.</summary>
/// <param name="Activity">Exact scheduler occurrence owned by the session.</param>
/// <param name="Index">Position in the host result, never a path from the client.</param>
/// <param name="Digest">Receipt shown in this device's result list, checked again at transfer.</param>
internal sealed record CompanionFileRequest(Guid Activity, int Index, string Digest);

/// <summary>Device-visible receipt. The host resolves the index within the authorized occurrence.</summary>
internal sealed record CompanionResultFile(int Index, string Name, bool Available, string? Digest);

/// <summary>A device session or unused invitation visible to the host operator.</summary>
/// <param name="Id">Public revocation identifier, distinct from all credentials.</param>
/// <param name="Grant">Approved scope.</param>
/// <param name="Expires">Last valid instant.</param>
/// <param name="Connected">Whether this invitation has been redeemed.</param>
public sealed record CompanionDevice(Guid Id, CompanionGrant Grant, DateTimeOffset Expires, bool Connected)
{
    /// <summary>Approved on this computer and waiting for proof from the same browser.</summary>
    public bool AwaitingBrowser { get; init; }
}

/// <summary>Public details of a signed browser request awaiting local review. The match code is not an authorization credential.</summary>
/// <param name="Id">Server-generated request identity.</param>
/// <param name="Origin">Exact browser origin from the request.</param>
/// <param name="Match">Short display of the verified browser public-key fingerprint.</param>
/// <param name="Expires">Review deadline on the host. Individual signed proofs expire independently.</param>
public sealed record CompanionPairing(Guid Id, string Origin, string Match, DateTimeOffset Expires)
{
    /// <summary>True when the original tab supports signed pickup after an interruption.</summary>
    public bool Resumable { get; init; }
}

/// <summary>One attachment inside the signed and encrypted 1-Wire payload.</summary>
/// <param name="ContentType">Browser media type, checked against the file signature.</param>
/// <param name="Bytes">Media data without a client-supplied path.</param>
public sealed record CompanionMedia(string ContentType, byte[] Bytes);
