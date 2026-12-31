namespace LocalGPT.BusinessObjects;

/// <summary>A point-in-time answer from a running LocalGPT, independent of installer and project state.</summary>
/// <param name="Version">Three-part version of the active application assembly.</param>
/// <param name="Platform">Operating system family of the responding process.</param>
/// <param name="Architecture">Operating system architecture for native package selection.</param>
/// <param name="ProcessArchitecture">Architecture actually running the application, which may be emulated.</param>
/// <param name="Instance">Opaque identifier for this application lifetime. A change indicates a different instance.</param>
public sealed record OneWireComputerStatus(string Version, string Platform, string Architecture, string ProcessArchitecture, Guid Instance)
{
    internal const string PeerPrefix = "localgpt-host-";
    internal const string Capability = "onewire.computer.status";
    internal const string Route = "api/onewire/team/computer-status";
    internal const string ReviewRoute = "api/onewire/team/computer-review";
    internal const string ReviewCapability = "onewire.computer.review";
}

/// <summary>Two fixed requests for local review. Neither accepts commands, paths or package URLs.</summary>
internal enum ComputerReviewKind { Restart, Update }

/// <summary>A pending request scoped to one trust grant and one running application.</summary>
/// <param name="Id">Authenticated message ID, also used to reject stale clicks.</param>
/// <param name="PeerId">Authenticated sending computer.</param>
/// <param name="Grant">Time the currently trusted link was approved.</param>
/// <param name="Kind">Local decision requested by the sender.</param>
/// <param name="Expires">Last instant at which this request can be reviewed.</param>
internal sealed record ComputerReview(Guid Id, string PeerId, DateTimeOffset Grant, ComputerReviewKind Kind, DateTimeOffset Expires);
