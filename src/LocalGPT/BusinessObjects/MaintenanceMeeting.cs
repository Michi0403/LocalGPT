using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>One narrowly scoped question asked of each enrolled computer. No paths or commands are transmitted.</summary>
/// <param name="Project">Registered project name.</param>
/// <param name="Branch">Exact short branch name.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MaintenanceSurvey(string Project, string Branch)
{
    /// <summary>Mode whose configured targets should be advertised.</summary>
    public string Mode { get; init; } = "test";
    internal bool Valid => new MeetingCoordinates(Project, Branch).Valid && Mode is "test" or "release";
}

/// <summary>Local evidence available to the planning role. A null commit means the checkout is unavailable.</summary>
/// <param name="Commit">HEAD of the clean selected branch.</param>
/// <param name="CanSync">Local project permits proposing an origin fast-forward.</param>
/// <param name="Targets">Runtime identifiers supported by saved local build settings.</param>
/// <param name="Capacity">Bounded relative processor and memory budget.</param>
/// <param name="CanRelease">Workspace is explicitly prepared for release packaging.</param>
/// <param name="CanDocument">Workspace has an approved documentation build recipe.</param>
public sealed record MaintenanceEvidence(string? Commit, bool CanSync, string[] Targets, int Capacity, bool CanRelease, bool CanDocument)
{
    /// <summary>Whether this computer has an operator-configured shared handbook directory.</summary>
    public bool CanReadHandbook { get; init; }
    /// <summary>Quick local scan comparison. Full approved hashes are still checked before compilation.</summary>
    public string Scan { get; init; } = "Unknown";
    internal bool Valid => (Commit == null || Commit.Length is 40 or 64 && Commit.All(char.IsAsciiHexDigit)) &&
        Scan is "Unknown" or "Missing" or "Changed" or "MetadataMatched" && Capacity is >= 1 and <= 256 && Targets is { Length: <= 32 } && Targets.All(t => new MeetingTarget(t).Valid);
}

/// <summary>Frozen work item for an independently reviewed build on a participant.</summary>
/// <param name="MeetingId">Coordinator's meeting identifier.</param>
/// <param name="Target">One supported runtime or the documentation stage.</param>
/// <param name="Mode">Test or release workflow requested by the operator.</param>
/// <param name="FromCommit">Previously reported clean local HEAD, checked again before any change.</param>
/// <param name="FastForward">Explicit request to update and rescan the approved revision before verification.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MaintenanceWork(Guid MeetingId, string Target, string Mode, string FromCommit, bool FastForward)
{
    /// <summary>Digest from the document builder's signed receipt. A path is never provided by the sender.</summary>
    public string? HandbookSha256 { get; init; }
    /// <summary>Refresh missing or outdated project file metadata after local approval.</summary>
    public bool RefreshScan { get; init; }
    internal bool Valid => MeetingId != Guid.Empty && (Target == "documentation" || new MeetingTarget(Target).Valid) &&
        (HandbookSha256 == null || Target != "documentation" && HandbookSha256.Length == 64 && HandbookSha256.All(char.IsAsciiHexDigit)) &&
        Mode is "test" or "release" && FromCommit is { Length: 40 or 64 } && FromCommit.All(char.IsAsciiHexDigit);
}

/// <summary>Input for an approved meeting phase. Only the planning phase accepts project and target selections.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class MaintenanceMeetingInput
{
    /// <summary>Plan, dispatch the next set of independent jobs, or collect matching receipts.</summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>Existing meeting for dispatch or collection.</summary>
    public Guid? MeetingId { get; set; }
    /// <summary>Initiating application's selected project.</summary>
    public Guid? ProjectId { get; set; }
    /// <summary>Initiating application's selected branch revision.</summary>
    public Guid? RevisionId { get; set; }
    /// <summary>Requested test or release mode.</summary>
    public string? Mode { get; set; }
    /// <summary>Target runtime identifiers. Defaults to native runtimes for the participants.</summary>
    public string[]? Targets { get; set; }
    /// <summary>Read the selected branch tip from the locally configured origin when permitted.</summary>
    public bool CheckOrigin { get; set; }
    /// <summary>Include one shared documentation stage before per-target work.</summary>
    public bool Documentation { get; set; }
}

internal sealed record MaintenanceMember(string Name, string? Peer, string? Origin, Guid Instance, string Native,
    MaintenanceEvidence Evidence, DateTimeOffset? Grant);
internal sealed record MaintenanceAssignment(string Target, MaintenanceMember? Member, string State, Guid? RequestId = null, string? HandbookSha256 = null);
internal sealed record MaintenanceRecipe(string Native, string[] Targets, string? Release, string? Documentation, string? Share, string ReleaseBranch);
internal sealed record MaintenanceSession(Guid Id, Guid ProjectId, Guid RevisionId, MaintenanceSurvey Survey,
    string Commit, string Mode, bool Sync, DateTimeOffset Expires, MaintenanceMember[] Members,
    string[] Unavailable, MaintenanceAssignment[] Tasks)
{
    internal int Busy;
}

/// <summary>Literal project and branch selection for a Git operation.</summary>
internal readonly record struct MeetingCoordinates(string project, string branch)
{
    /// <summary>Accept only plain project names and literal branch names in both surveys and offers.</summary>
    internal bool Valid =>
        project is { Length: > 0 and <= 100 } && project.Trim() == project &&
        project.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.') &&
        branch is { Length: > 0 and <= 160 } && !branch.StartsWith('-') &&
        branch.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '-' or '_' or '.') &&
        branch.Split('/').All(part => part.Length > 0 && !part.StartsWith('.') && !part.EndsWith('.') &&
            !part.EndsWith(".lock", StringComparison.Ordinal) && !part.Contains("..", StringComparison.Ordinal));
}

/// <summary>Local policy key with a bounded runtime name and no command syntax.</summary>
internal readonly record struct MeetingTarget(string target)
{
    /// <summary>Only these runtime identifiers can be inserted into a reviewed compiler template.</summary>
    internal bool Valid => target is { Length: >= 3 and <= 48 } && target.Contains('-') &&
        target.Split('-').All(part => part.Length != 0 && part.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c)));
}
