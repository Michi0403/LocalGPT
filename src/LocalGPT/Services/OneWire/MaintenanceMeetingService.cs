using LocalGPT.BusinessObjects;
using LocalGPT.Interfaces;

namespace LocalGPT.Services.OneWire;

/// <summary>Coordinates a Git inventory, target allocation and exact build receipts for a project Council.</summary>
/// <param name="projects">Local project and branch selections.</param>
/// <param name="hosts">Owner-enrolled Council computers.</param>
/// <param name="security">Current registered addresses and trust grants.</param>
/// <param name="participant">Local inventory and enrollment checks.</param>
/// <param name="checks">Signed computer exchanges.</param>
/// <param name="reviews">Process-local meeting state.</param>
/// <param name="planner">Target allocation policy.</param>
/// <param name="builds">Shared build runner.</param>
/// <param name="logger">Reports outcome categories without project or host details.</param>
public sealed class MaintenanceMeetingService(ILocalGptProjectService projects, IOneWireCouncilHostEnrollmentService hosts,
    OneWireRuntimeSecurityService security, MaintenanceParticipantService participant, OneWireComputerCheckService checks,
    ComputerReviewService reviews, MaintenancePlanner planner, ComputerBuildService builds, ILogger<MaintenanceMeetingService> logger)
{
    /// <summary>Execute exactly one operator-approved phase. Never redispatch an unresolved job.</summary>
    /// <param name="input">Bound Council action.</param>
    /// <param name="project">Ambient project constraint, if selected.</param>
    /// <param name="revision">Ambient revision constraint, if selected.</param>
    /// <param name="confirmed">Human decision from the calling function.</param>
    /// <param name="token">Cancels all remaining steps.</param>
    /// <returns>Bounded evidence excluding connection details and executable settings.</returns>
    internal async Task<object> ExecuteAsync(MaintenanceMeetingInput input, Guid? project, Guid? revision, bool confirmed, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (!confirmed || input.Action is not ("plan" or "dispatch" or "collect"))
                throw new InvalidDataException("Review the proposed meeting action.");
            MaintenanceSession session;
            if (input.Action == "plan")
            {
                if (input.MeetingId.HasValue || project.HasValue && input.ProjectId.HasValue && input.ProjectId != project ||
                    revision.HasValue && input.RevisionId.HasValue && input.RevisionId != revision)
                    throw new InvalidDataException("Select the active project and revision.");
                session = await PlanAsync(input, input.ProjectId ?? project ?? throw new InvalidDataException(),
                    input.RevisionId ?? revision ?? throw new InvalidDataException(), token).ConfigureAwait(false);
                reviews.Meeting(session.Id, session);
            }
            else
            {
                if (input.MeetingId == null || input.ProjectId.HasValue || input.RevisionId.HasValue || input.Mode != null ||
                    input.Targets != null || input.CheckOrigin || input.Documentation)
                    throw new InvalidDataException("Choose only the meeting ID for this action.");
                session = reviews.Meeting(input.MeetingId.Value);
                if (project.HasValue && project != session.ProjectId || revision.HasValue && revision != session.RevisionId)
                    throw new InvalidDataException("Select the original project and revision.");
            }
            if (Interlocked.CompareExchange(ref session.Busy, 1, 0) != 0)
                throw new InvalidOperationException("The selected meeting is already busy.");
            try
            {
                if (input.Action == "dispatch") await DispatchAsync(session, confirmed, token).ConfigureAwait(false);
                if (input.Action == "collect") await CollectAsync(session, token).ConfigureAwait(false);
                return new
                {
                    MeetingId = session.Id, session.Survey.Project, session.Survey.Branch, session.Commit, session.Mode, session.Expires,
                    Inventory = session.Members.Select(m => new
                    {
                        m.Name, Local = m.Peer == null, m.Native, m.Evidence,
                        Source = m.Evidence.Commit == session.Commit ? "Current" :
                            session.Sync && m.Evidence.CanSync ? "Requires fast-forward review" : "Different checkout"
                    }).ToArray(),
                    session.Unavailable,
                    Tasks = session.Tasks.Select(t => new
                    {
                        Role = t.Target == "documentation" ? "Handbook" : "Builder",
                        t.Target, Computer = t.Member?.Name, Native = t.Member?.Native == t.Target, t.State,
                        t.RequestId, t.HandbookSha256
                    }).ToArray(),
                    Complete = session.Tasks.All(t => t.State == "Passed")
                };
            }
            finally { Volatile.Write(ref session.Busy, 0); }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Maintenance meeting phase failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Ask all currently enrolled named computers about a single project and pin the selected commit.</summary>
    /// <param name="input">Requested coverage, mode and synchronization policy.</param>
    /// <param name="projectId">Local project identity.</param>
    /// <param name="revisionId">Local branch revision identity.</param>
    /// <param name="token">Cancels inventory before dispatch.</param>
    /// <returns>An immutable plan with mutable receipt slots.</returns>
    private async Task<MaintenanceSession> PlanAsync(MaintenanceMeetingInput input, Guid projectId, Guid revisionId, CancellationToken token)
    {
        try
        {
            var project = await projects.GetProjectAsync(projectId, token).ConfigureAwait(false) ?? throw new InvalidDataException();
            var revision = project.Revisions.Single(r => r.Id == revisionId);
            var survey = new MaintenanceSurvey(project.Project.Name, revision.BranchName) { Mode = input.Mode ?? "test" };
            if (!survey.Valid || input.Targets is { Length: 0 or > 32 } || input.Targets != null &&
                (!input.Targets.All(t => new MeetingTarget(t).Valid) || input.Targets.Distinct().Count() != input.Targets.Length))
                throw new InvalidDataException("Check the branch, mode and runtime targets.");
            var local = await participant.InspectAsync(survey, revisionId, input.CheckOrigin, token).ConfigureAwait(false);
            var members = new List<MaintenanceMember>
            {
                new("This computer", null, null, checks.Local.Instance, NativeRuntime(checks.Local), local.Evidence, null)
            };
            var unavailable = new List<string>();
            var destinations = await security.ReadDestinationsAsync(token).ConfigureAwait(false);
            var approved = await security.GetTrustedPeersAsync(token).ConfigureAwait(false);
            foreach (var host in await hosts.ListAsync(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                if (!host.Enabled || !host.PeerId.StartsWith(OneWireComputerStatus.PeerPrefix, StringComparison.Ordinal)) continue;
                var link = destinations.SingleOrDefault(d => d.PeerId == host.PeerId);
                var grant = approved.SingleOrDefault(p => p.PeerId == host.PeerId);
                if (link == null || grant == null || host.EnrolledAtUtc < grant.TrustedUtc)
                {
                    unavailable.Add("Check enrollment and pairing");
                    continue;
                }
                try
                {
                    var status = await checks.CheckAsync(link.PeerId, link.Origin, token, survey: survey).ConfigureAwait(false);
                    members.Add(new(link.Name, link.PeerId, link.Origin, status.Instance, NativeRuntime(status),
                        status.Maintenance!, grant.TrustedUtc));
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    unavailable.Add(link.Name);
                    logger.LogWarning("One enrolled computer could not join ({Type}).", ex.GetType().Name);
                }
            }
            token.ThrowIfCancellationRequested();
            var release = survey.Mode == "release";
            var requested = input.Targets ?? (release
                ? ["win-x86", "win-x64", "win-arm64", "linux-x64", "linux-arm64", "osx-x64", "osx-arm64"]
                : members.Select(m => m.Native).Concat(members.SelectMany(m => m.Evidence.Targets))
                    .Where(t => new MeetingTarget(t).Valid).Distinct().ToArray());
            var jobs = planner.Allocate(members.ToArray(), requested, local.Target, release, input.CheckOrigin, input.Documentation);
            return new(Guid.NewGuid(), projectId, revisionId, survey, local.Target, survey.Mode, input.CheckOrigin,
                DateTimeOffset.UtcNow.AddHours(2), members.ToArray(), unavailable.ToArray(), jobs);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Unable to inventory a maintenance project ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Convert the verified OS and native architecture into a runtime identifier.</summary>
    /// <param name="status">Local or authenticated participant status.</param>
    /// <returns>Native platform label used to rank compatible builders.</returns>
    private string NativeRuntime(OneWireComputerStatus status)
    {
        try
        {
            var os = status.Platform switch { "Windows" => "win", "macOS" => "osx", "Linux" => "linux", _ => "other" };
            return os + "-" + status.Architecture.ToLowerInvariant();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot determine native target ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Recheck the original named destination and grant before offering work or accepting results.</summary>
    /// <param name="member">Frozen participant selected by this plan.</param>
    /// <param name="token">Cancels trust lookup.</param>
    /// <returns>Completion only if the original link is still enrolled.</returns>
    private async Task RequireLinkAsync(MaintenanceMember member, CancellationToken token)
    {
        try
        {
            await participant.RequireEnrollmentAsync(member.Peer!, token).ConfigureAwait(false);
            if (!(await security.GetTrustedPeersAsync(token).ConfigureAwait(false)).Any(p => p.PeerId == member.Peer && p.TrustedUtc == member.Grant) ||
                !(await security.ReadDestinationsAsync(token).ConfigureAwait(false)).Any(d =>
                    d.PeerId == member.Peer && d.Name == member.Name && d.Origin == member.Origin))
                throw new InvalidDataException("Replan after a change of trust or address.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Previous participant no longer available ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Offer one job per idle host. A handbook stage must return its digest before any consuming build.</summary>
    /// <param name="session">Selected plan under its phase lock.</param>
    /// <param name="confirmed">Current dispatch approval.</param>
    /// <param name="token">Cancels unstarted work without retrying uncertain submissions.</param>
    private async Task DispatchAsync(MaintenanceSession session, bool confirmed, CancellationToken token)
    {
        try
        {
            var jobs = session.Tasks;
            var document = jobs.SingleOrDefault(t => t.Target == "documentation");
            var idle = jobs.Where(t => t.Member != null && t.State == "Ready" &&
                    (document == null || t == document || document is { State: "Passed", HandbookSha256: not null }) &&
                    !jobs.Any(previous => previous.Member == t.Member && previous.State is not ("Ready" or "Passed")))
                .DistinctBy(t => t.Member!.Peer).OrderBy(t => t.Member!.Peer == null).ToArray();
            foreach (var job in idle)
            {
                token.ThrowIfCancellationRequested();
                var member = job.Member!;
                var index = Array.IndexOf(jobs, job);
                var first = !jobs.Any(t => t.Member == member && t.State == "Passed");
                var from = first ? member.Evidence.Commit! : session.Commit;
                var work = new MaintenanceWork(session.Id, job.Target, session.Mode, from, from != session.Commit)
                {
                    HandbookSha256 = document?.HandbookSha256,
                    RefreshScan = first && member.Evidence.Scan is "Missing" or "Changed"
                };
                var brief = new ComputerBuildBrief(session.Survey.Project, session.Survey.Branch, session.Commit, false) { Work = work };
                if (!brief.Valid || work.FastForward && (!session.Sync || !member.Evidence.CanSync)) throw new InvalidDataException();
                var id = Guid.NewGuid();
                jobs[index] = job with { State = "Unknown", RequestId = id };
                try
                {
                    ComputerBuildReceipt receipt;
                    if (member.Peer == null)
                    {
                        receipt = await builds.RunMeetingLocalAsync(id, session.ProjectId, session.RevisionId, brief, confirmed, token).ConfigureAwait(false);
                    }
                    else
                    {
                        await RequireLinkAsync(member, token).ConfigureAwait(false);
                        var answer = await checks.CheckAsync(member.Peer, member.Origin!, token, ComputerReviewKind.Build,
                            member.Instance, brief, offerId: id).ConfigureAwait(false);
                        receipt = answer.Build!;
                    }
                    jobs[index] = job with { State = receipt.State, RequestId = id, HandbookSha256 = receipt.HandbookSha256 };
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    if (member.Peer == null) jobs[index] = jobs[index] with { State = "Incomplete" };
                    logger.LogWarning("A meeting job could not be verified ({Type}).", ex.GetType().Name);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Meeting dispatch stopped ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Accept only matching evidence for the original instance and signed offer ID.</summary>
    /// <param name="session">Selected meeting with its dispatch receipts.</param>
    /// <param name="token">Cancels outstanding status reads.</param>
    private async Task CollectAsync(MaintenanceSession session, CancellationToken token)
    {
        try
        {
            for (var index = 0; index < session.Tasks.Length; index++)
            {
                token.ThrowIfCancellationRequested();
                var task = session.Tasks[index];
                if (task.Member is not { Peer: not null } member || task.State is not ("Pending" or "Running" or "Unknown")) continue;
                try
                {
                    await RequireLinkAsync(member, token).ConfigureAwait(false);
                    var answer = await checks.CheckAsync(member.Peer, member.Origin!, token).ConfigureAwait(false);
                    if (answer.Instance != member.Instance || answer.Build is not { } receipt || receipt.RequestId != task.RequestId ||
                        task.Target == "documentation" && receipt.State == "Passed" && receipt.HandbookSha256 == null)
                        throw new InvalidDataException("Missing meeting receipt.");
                    session.Tasks[index] = task with { State = receipt.State, HandbookSha256 = receipt.HandbookSha256 };
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    session.Tasks[index] = task with { State = "Unknown" };
                    logger.LogWarning("Meeting receipt unavailable ({Type}).", ex.GetType().Name);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Meeting collection interrupted ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
