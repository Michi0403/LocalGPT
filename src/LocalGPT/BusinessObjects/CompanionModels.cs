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
}

/// <summary>A private address on this computer, checked against its HTTPS listener at display time.</summary>
/// <param name="Origin">HTTPS address including the port when required.</param>
/// <param name="Covered">An exact IP match, independent of the phone's certificate trust and network access.</param>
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
public sealed record CompanionRequest(Guid Id, string[] Models, string Prompt, Guid? Conversation = null,
    string Team = "", string Title = "", DateTimeOffset? Start = null, string Repeat = "Once", bool Transcribe = false,
    string RequiredResponse = "");

/// <summary>Permissions explicitly selected on the host. A device never supplies this record.</summary>
/// <param name="Device">Friendly name shown to the approving operator.</param>
/// <param name="Media">Allow media uploads into the chat workspace.</param>
/// <param name="Calendar">Allow submission of meeting proposals for separate approval.</param>
/// <param name="Minutes">Access lifetime starting at deferred approval or at immediate connection.</param>
public sealed record CompanionGrant(string Device, bool Media, bool Calendar, int Minutes);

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
