using LocalGPT.BusinessObjects;

namespace LocalGPT.Services;

/// <summary>Builds deterministic release guidance for the revision editor and Council.</summary>
public sealed partial class ProjectMaintenanceService
{
    /// <inheritdoc />
    public ProjectReleasePlan GetReleasePlan(LocalGptProjectDetails details, Guid? revisionId)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(details);
            var project = details.Project;
            var revision = details.Revisions.SingleOrDefault(r => r.ProjectId == project.Id && r.Id == revisionId);
            if (revisionId.HasValue && revision is null)
                throw new ArgumentException("Select a revision of this project.", nameof(revisionId));

            var latest = details.BuildVerifications
                .Where(v => v.ProjectId == project.Id && v.RevisionId == revisionId)
                .OrderByDescending(v => v.StartedAtUtc).ThenByDescending(v => v.Id).FirstOrDefault();
            var reviewed = revision is { CompileVerified: true, CouncilVerified: true, ReadyForTesting: true }
                && latest is { BuildSucceeded: true, TestsExecuted: true, TestsSucceeded: true,
                    SourceChangedDuringVerification: false, CouncilReviewSucceeded: true, UserApprovedReadyForTest: true }
                && !string.IsNullOrWhiteSpace(revision.SourceSnapshotHash)
                && string.Equals(revision.SourceSnapshotHash, latest.SourceSnapshotHash, StringComparison.OrdinalIgnoreCase);
            var sync = project.PlanRemoteGitSync && !project.IsArchived;
            var github = project.PlanGitHubReleases && !project.IsArchived;
            var tasks = new List<ProjectReleaseTask>();
            if (project.RecommendGit || sync || github)
                tasks.Add(new("git", "Match the branch and commit on every host. Review all changes.", "git status --short --branch\ngit rev-parse HEAD"));
            if (sync)
                tasks.Add(new("sync", "Confirm the remote and upstream. Review divergence before proposing a pull or push.", "git remote\ngit rev-parse --abbrev-ref --symbolic-full-name '@{upstream}'\ngit rev-list --left-right --count 'HEAD...@{upstream}'"));
            if (!project.IsArchived)
                tasks.Add(new("hosts", "For a joint build use onewire.maintenance.meeting to plan, dispatch and collect approved work. Check the local process, then ask each opted-in peer for its status. Request a reviewed build with its registered project name, branch, full commit and test choice. Check the same request ID before restart. Use a configured GitHub runner only when local builders are unavailable and the project permits it.", "onewire.computer.status → onewire.computer.build → onewire.computer.build.review on the builder → onewire.computer.build with expectedRequestId"));
            tasks.Add(new("build", "Use a compatible, opted-in builder. Refresh project and regex knowledge. Verify the revision before packaging.", "project.files.scan → localgpt.regex.list → project.revision.build.verify"));
            tasks.Add(new("verify", "Compare one package at a time with the version, architecture and SHA256SUMS.txt.", "Get-FileHash -Algorithm SHA256 -LiteralPath 'PACKAGE'"));
            if (github)
            {
                tasks.Add(new("github", "Check the GitHub account, repository and exact tag. Compare asset names and digests.", "gh auth status --active --json hosts --jq '[.hosts[][] | {login,active,state}]'\ngh repo view --json nameWithOwner\ngh release view TAG --json tagName,isDraft,assets"));
                tasks.Add(new("handoff", "Request approval for missing assets only. Stop on conflicts. Preserve existing signatures.", "git rev-parse 'TAG^{commit}'"));
            }
            return new(project.Id, project.CurrentVersion, revisionId, revision?.BranchName, revision?.RevisionName, sync, github, reviewed, tasks);
        }
        catch (ArgumentException)
        {
            logger.LogWarning("Invalid project or revision for release planning.");
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError("Release planning failed ({FailureType}).", exception.GetType().Name);
            throw;
        }
    }
}
