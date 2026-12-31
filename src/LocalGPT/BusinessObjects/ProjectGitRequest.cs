using System.Text.Json.Serialization;

namespace LocalGPT.BusinessObjects;

/// <summary>One local project Git action. No shell command, repository path or remote URL can be supplied.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ProjectGitRequest
{
    /// <summary>One of the operations listed by the project.git descriptor.</summary>
    public string Action { get; set; } = string.Empty;
    /// <summary>Local registered project.</summary>
    public Guid? ProjectId { get; set; }
    /// <summary>Local revision identifying the Git root and expected branch.</summary>
    public Guid? RevisionId { get; set; }
    /// <summary>Previously inspected full local HEAD for mutations.</summary>
    public string? Head { get; set; }
    /// <summary>Exact origin commit selected for fast-forward.</summary>
    public string? Target { get; set; }
    /// <summary>Reviewed, tracked project file for staging.</summary>
    public string? File { get; set; }
    /// <summary>Reviewed staged tree hash for the commit action.</summary>
    public string? Tree { get; set; }
    /// <summary>Short local commit subject.</summary>
    public string? Subject { get; set; }
}
