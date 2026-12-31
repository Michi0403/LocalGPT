namespace LocalGPT.BusinessObjects;

/// <summary>A point-in-time answer from a running LocalGPT, independent of installer and project state.</summary>
/// <param name="Version">Three-part version of the active application assembly.</param>
/// <param name="Platform">Operating system family of the responding process.</param>
/// <param name="Architecture">Operating system architecture for native package selection.</param>
/// <param name="ProcessArchitecture">Architecture actually running the application, which may be emulated.</param>
/// <param name="Instance">Opaque identifier for this application lifetime. A change indicates a different instance.</param>
public sealed record OneWireComputerStatus(string Version, string Platform, string Architecture, string ProcessArchitecture, Guid Instance)
{
    /// <summary>Source revision embedded by the SDK, when available. It cannot attest to a clean working tree.</summary>
    public string? SourceCommit { get; init; }

    /// <summary>Latest bounded build result visible to this requesting trust grant only.</summary>
    public ComputerBuildReceipt? Build { get; init; }

    /// <summary>Present only after an enrolled maintenance survey has been authenticated.</summary>
    public MaintenanceEvidence? Maintenance { get; init; }

    internal const string PeerPrefix = "localgpt-host-";
    internal const string Capability = "onewire.computer.status";
    internal const string Route = "api/onewire/team/computer-status";
    internal const string PairRoute = "api/onewire/team/computer-pair";
    internal const string ReviewRoute = "api/onewire/team/computer-review";
    internal const string ReviewCapability = "onewire.computer.review";
}

/// <summary>Fixed requests for local review. Neither accepts commands, paths or package URLs.</summary>
internal enum ComputerReviewKind { Restart, Update, Build }

/// <summary>A pending request scoped to one trust grant and one running application.</summary>
/// <param name="Id">Authenticated message ID, also used to reject stale clicks.</param>
/// <param name="PeerId">Authenticated sending computer.</param>
/// <param name="Grant">Time the currently trusted link was approved.</param>
/// <param name="Kind">Local decision requested by the sender.</param>
/// <param name="Expires">Last instant at which this request can be reviewed.</param>
internal sealed record ComputerReview(Guid Id, string PeerId, DateTimeOffset Grant, ComputerReviewKind Kind, DateTimeOffset Expires)
{
    /// <summary>Only present for a requested build. The local operator owns compiler and test commands.</summary>
    internal ComputerBuildBrief? Build { get; init; }
}

/// <summary>Result of a peer build request. Contains no logs or workspace paths.</summary>
/// <param name="RequestId">ID of the originating signed request.</param>
/// <param name="State">Latest decision or verified build outcome for this request.</param>
public sealed record ComputerBuildReceipt(Guid RequestId, string State)
{
    /// <summary>Optional digest of the handbook produced for the approved meeting.</summary>
    public string? HandbookSha256 { get; init; }
}

/// <summary>Exact checkout requested for a local compiler review.</summary>
/// <param name="Project">Project name as registered on the receiving computer.</param>
/// <param name="Branch">Short Git branch name, compared verbatim.</param>
/// <param name="Commit">Full Git object identifier, never resolved as a revision expression.</param>
/// <param name="IncludeTests">Whether passing requires an explicit test command and a successful test result.</param>
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed record ComputerBuildBrief(string Project, string Branch, string Commit,
    [property: System.Text.Json.Serialization.JsonRequired] bool IncludeTests)
{
    /// <summary>Optional role and approved runtime assignment for a shared meeting.</summary>
    public MaintenanceWork? Work { get; init; }

    /// <summary>Only bounded display names and exact Git coordinates can cross the computer link.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal bool Valid => ValidNames(Project, Branch) && Commit is { Length: 40 or 64 } &&
        Commit.All(char.IsAsciiHexDigit) && Commit.Any(c => c != '0') && (Work == null ||
            Work.Valid && Work.FastForward == !string.Equals(Commit, Work.FromCommit, StringComparison.OrdinalIgnoreCase) &&
            !IncludeTests);

    /// <summary>Accept only plain project names and literal branch names in both surveys and offers.</summary>
    internal static bool ValidNames(string project, string branch) =>
        project is { Length: > 0 and <= 100 } && project.Trim() == project &&
        project.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.') &&
        branch is { Length: > 0 and <= 160 } && !branch.StartsWith('-') &&
        branch.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.') &&
        branch.Split('/').All(part => part.Length > 0 && !part.StartsWith('.') && !part.EndsWith('.') &&
            !part.EndsWith(".lock", StringComparison.Ordinal) && !part.Contains("..", StringComparison.Ordinal));
}

/// <summary>Inputs to the user-approved Council build exchange.</summary>
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed class ComputerBuildParameters
{
    /// <summary>Local operator-assigned destination, mutually exclusive with manual connection details.</summary>
    public string? Destination { get; set; }
    /// <summary>List approved local names without contacting a computer or returning network details.</summary>
    public bool ListDestinations { get; set; }
    /// <summary>Ask for a separate local restart review only after a matching passed build.</summary>
    public bool RequestRestartReview { get; set; }
    /// <summary>Key-bound identity selected by the operator.</summary>
    public string PeerId { get; set; } = string.Empty;
    /// <summary>Private HTTPS origin. The application owns the request path.</summary>
    public string Origin { get; set; } = string.Empty;
    /// <summary>Omit to read the current status without offering a job.</summary>
    public ComputerBuildBrief? Build { get; set; }
    /// <summary>On status reads, reject any result other than this request's receipt.</summary>
    public Guid? ExpectedRequestId { get; set; }
}

/// <summary>Local Council selection. No executable, arguments, or paths are accepted from the model.</summary>
[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed class ComputerBuildReviewParameters
{
    /// <summary>List pending builds or verify one selected request after a separate decision.</summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>Locally registered project for verification.</summary>
    public Guid? ProjectId { get; set; }
    /// <summary>Local revision belonging to the project.</summary>
    public Guid? RevisionId { get; set; }
    /// <summary>Exact request seen during review.</summary>
    public Guid? RequestId { get; set; }
    /// <summary>Authenticated sender shown with the pending request.</summary>
    public string? PeerId { get; set; }
    /// <summary>Exact checkout and test requirement shown to the approving operator.</summary>
    public ComputerBuildBrief? Build { get; set; }
}
