namespace LocalGPT.BusinessObjects;

/// <summary>One read-only task that can be reviewed independently by a smaller model.</summary>
/// <param name="Key">Stable step selector used by the UI and project.maintenance.get.</param>
/// <param name="Instruction">Review objective, independent of untrusted project text.</param>
/// <param name="Example">Fixed example for a person to inspect. Uppercase arguments are placeholders.</param>
public sealed record ProjectReleaseTask(string Key, string Instruction, string Example);

/// <summary>Review guidance only. No project preference or evidence flag authorizes execution.</summary>
/// <param name="ProjectId">Project owning the planning preferences.</param>
/// <param name="Version">Recorded project version, separate from a Git tag.</param>
/// <param name="RevisionId">Selected database revision, if any.</param>
/// <param name="Branch">Stored branch label, never interpolated into a command.</param>
/// <param name="Revision">Stored revision label, not a verified Git object identifier.</param>
/// <param name="PlanRemoteGitSync">Whether remote synchronization guidance is enabled.</param>
/// <param name="PlanGitHubReleases">Whether GitHub release guidance is enabled.</param>
/// <param name="HasReviewedBuild">Latest saved verification matched the revision snapshot and passed tests and review.</param>
/// <param name="Steps">Ordered, non-executing review tasks permitted by the plan.</param>
public sealed record ProjectReleasePlan(Guid ProjectId, string Version, Guid? RevisionId, string? Branch,
    string? Revision, bool PlanRemoteGitSync, bool PlanGitHubReleases, bool HasReviewedBuild,
    IReadOnlyList<ProjectReleaseTask> Steps);
