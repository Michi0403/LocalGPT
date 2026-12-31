using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Answers only bounded project inventory questions for a locally enrolled Council computer.</summary>
/// <param name="hosts">Owner-selected Council computers.</param>
/// <param name="projects">Local project and revision directory.</param>
/// <param name="security">Reject enrollment left over from an earlier pairing.</param>
/// <param name="maintenance">Shared workspace and Git checks.</param>
/// <param name="tools">Resolves local Git without accepting executable names from a peer.</param>
/// <param name="arguments">Interprets the builder's saved target policy.</param>
/// <param name="logger">Reports inventory failures without paths or project data.</param>
public sealed class MaintenanceParticipantService(IOneWireCouncilHostEnrollmentService hosts, ILocalGptProjectService projects,
    IOneWireRuntimeSecurityService security, IProjectMaintenanceService maintenance, IToolchainEnvironmentService tools, ProjectBuildArgumentTemplate arguments,
    ILogger<MaintenanceParticipantService> logger)
{
    /// <summary>Require enrollment independently of ordinary computer pairing.</summary>
    /// <param name="peerId">Authenticated identity on the current link.</param>
    /// <param name="token">Cancels lookup.</param>
    /// <returns>Completion only for a locally enabled Council computer.</returns>
    internal async Task RequireEnrollmentAsync(string peerId, CancellationToken token)
    {
        try
        {
            var current = (await security.GetTrustedPeersAsync(token).ConfigureAwait(false)).Single(p => p.PeerId == peerId);
            if (!(await hosts.ListAsync(token).ConfigureAwait(false)).Any(h => h.Enabled && h.PeerId == peerId && h.EnrolledAtUtc >= current.TrustedUtc))
                throw new InvalidDataException("This peer is not enrolled for Council maintenance.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Council participant unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Inspect a local or enrolled participant. Peer requests never cause an origin lookup.</summary>
    /// <param name="survey">Exact registered project and branch.</param>
    /// <param name="revisionId">Initiator's selected revision. A peer must have a unique matching revision.</param>
    /// <param name="origin">Explicit local permission to compare the origin branch.</param>
    /// <param name="token">Cancels database and Git reads.</param>
    /// <returns>Bounded evidence and the proposed tip. Local IDs, models, URLs and logs stay on this computer.</returns>
    internal async Task<(MaintenanceEvidence Evidence, string Target)> InspectAsync(MaintenanceSurvey survey,
        Guid? revisionId, bool origin, CancellationToken token)
    {
        try
        {
            if (!survey.Valid || origin && !revisionId.HasValue) throw new InvalidDataException("Invalid maintenance selection.");
            var summary = (await projects.GetProjectsAsync(false, token).ConfigureAwait(false)).Single(p => p.Name == survey.Project);
            var project = await projects.GetProjectAsync(summary.Id, token).ConfigureAwait(false) ?? throw new InvalidDataException();
            var revision = project.Revisions.Single(r => r.BranchName == survey.Branch && (!revisionId.HasValue || r.Id == revisionId));
            var git = tools.PreviewPath("git").First ?? throw new InvalidOperationException("Validate Git.");
            var checkout = await maintenance.InspectMeetingRevisionAsync(summary.Id, revision.Id, git, origin, token).ConfigureAwait(false);
            var workspace = (await maintenance.GetWorkspaceRootsAsync(summary.Id, token).ConfigureAwait(false))
                .FirstOrDefault(w => w.IsEnabled && w.ProjectId == summary.Id && w.ScopeKind == "Project");
            var capacity = Math.Clamp(Math.Min(Environment.ProcessorCount * 2,
                (int)(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024L * 1024 * 1024))), 1, 256);
            var usable = workspace != null && workspace.LastPermissionCheckedAtUtc != null && workspace.LastPermissionReadAccess &&
                workspace.LastPermissionWriteAccess && !string.Equals(workspace.LastPermissionStatus, "Danger", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(workspace.BuildArguments) && (await maintenance.GetCompilerInstallationsAsync(token).ConfigureAwait(false))
                    .Any(c => c.Id == workspace.PreferredCompilerInstallationId && c.IsEnabled && c.LastValidationSucceeded);
            var policy = usable ? arguments.MeetingPolicy(workspace!) : null;
            if (survey.Mode == "release" && policy?.ReleaseBranch != survey.Branch) policy = null;
            var template = survey.Mode == "release" ? policy?.Release : workspace?.BuildArguments;
            var targets = policy?.Targets.Where(t => t == policy.Native || template?.Contains("{runtime}", StringComparison.Ordinal) == true).ToArray();
            return (new MaintenanceEvidence(checkout.Head, summary.PlanRemoteGitSync, targets ?? [], capacity,
                policy?.Release != null, policy?.Documentation != null) { Scan = checkout.Scan, CanReadHandbook = policy?.Share != null && template?.Contains("{handbook}", StringComparison.Ordinal) == true }, checkout.Target);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Project inventory incomplete ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
