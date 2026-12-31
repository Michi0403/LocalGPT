using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

public sealed partial class ProjectMaintenanceService
{
    /// <summary>Verify a bounded PDF from the local share against the producing host's authenticated receipt.</summary>
    /// <param name="path">Local meeting-specific path.</param>
    /// <param name="expected">Approved SHA-256, or null on the producer.</param>
    /// <param name="token">Cancels file reads.</param>
    /// <returns>SHA-256 of exactly the checked bytes.</returns>
    private async Task<string> VerifyMeetingPdfAsync(string path, string? expected, CancellationToken token)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.LinkTarget != null || (info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                info.Length is < 8 or > 1073741824) throw new InvalidDataException("Missing or unsupported handbook.");
            await using var stream = File.OpenRead(path);
            var header = new byte[5];
            await stream.ReadExactlyAsync(header, token).ConfigureAwait(false);
            if (!header.AsSpan().SequenceEqual("%PDF-"u8)) throw new InvalidDataException("Invalid handbook format.");
            stream.Position = 0;
            var digest = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream, token).ConfigureAwait(false));
            if (expected != null && !string.Equals(expected, digest, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The selected PDF does not match the producing computer’s receipt.");
            return digest;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Cannot verify meeting handbook ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Reject checkout redirection and repository-local tool executables before running Git.</summary>
    /// <param name="root">Saved project or revision root.</param>
    /// <param name="git">Local Git executable.</param>
    private void RequireGitRoot(string root, string git)
    {
        try
        {
            if (!Directory.Exists(root) || (!Directory.Exists(Path.Combine(root, ".git")) && !File.Exists(Path.Combine(root, ".git"))) ||
                !Path.IsPathFullyQualified(git) || !string.Equals(Path.GetFileName(git), platform.GetNativeExecutableName("git"), StringComparison.OrdinalIgnoreCase) ||
                !platform.IsExecutableFile(git) || IsPathInside(root, git) ||
                new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR" }.Any(name => Environment.GetEnvironmentVariable(name) != null))
                throw new InvalidOperationException("Select the Git repository root and verify the external Git executable in Toolchains.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Invalid local Git root or executable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<(string Head, string Target, string Scan)> InspectMeetingRevisionAsync(Guid projectId, Guid revisionId, string git,
        bool checkOrigin, CancellationToken token)
    {
        try
        {
            await databaseInitializer.InitializeAsync(token).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var project = await db.LocalGptProjects.AsNoTracking().SingleAsync(p => p.Id == projectId && !p.IsArchived, token).ConfigureAwait(false);
            var revision = await db.LocalGptProjectRevisions.AsNoTracking()
                .SingleAsync(r => r.ProjectId == projectId && r.Id == revisionId, token).ConfigureAwait(false);
            var root = NormalizeAbsolutePath(string.IsNullOrWhiteSpace(revision.SourceRootPath) ? project.RootPath : revision.SourceRootPath, nameof(project.RootPath));
            if (!new MeetingCoordinates(project.Name, revision.BranchName).Valid || checkOrigin && !project.PlanRemoteGitSync)
                throw new InvalidOperationException("The selected project does not allow this check.");
            RequireGitRoot(root, git);
            var head = await MeetingGitAsync(root, git, "rev-parse --verify HEAD", token).ConfigureAwait(false);
            var expected = new ComputerBuildBrief(project.Name, revision.BranchName, head, false);
            await CheckPeerCheckoutAsync(root, git, expected, token).ConfigureAwait(false);
            var tracked = await db.LocalGptProjectTrackedFiles.AsNoTracking()
                .Where(f => f.ProjectId == projectId && f.RevisionId == revisionId && f.Exists && f.IsUserApproved && !f.IsGenerated)
                .Select(f => new { f.AbsolutePath, f.SizeBytes, f.LastWriteTimeUtc }).ToListAsync(token).ConfigureAwait(false);
            var scan = tracked.Count == 0 ? "Missing" : "MetadataMatched";
            foreach (var file in tracked)
            {
                token.ThrowIfCancellationRequested();
                var info = new FileInfo(file.AbsolutePath);
                if (!IsPathInside(root, info.FullName) || !info.Exists || info.Length != file.SizeBytes ||
                    info.LastWriteTimeUtc != file.LastWriteTimeUtc)
                {
                    scan = "Changed";
                    break;
                }
            }
            if (!checkOrigin) return (head, head, scan);
            var target = await MeetingGitAsync(root, git, $"ls-remote --exit-code --refs origin refs/heads/{expected.Branch}", token).ConfigureAwait(false);
            var parts = target.Split('\t');
            if (parts.Length != 2 || parts[1] != "refs/heads/" + expected.Branch || !(expected with { Commit = parts[0] }).Valid)
                throw new InvalidOperationException("The configured origin did not report one exact branch tip.");
            return (head, parts[0], scan);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Meeting checkout is unavailable ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Run a fixed Git operation without prompting for credentials or forwarding output to another participant.</summary>
    /// <param name="root">Checked local checkout.</param>
    /// <param name="git">Local Git executable.</param>
    /// <param name="operation">Fixed operation with validated branch or exact hash.</param>
    /// <param name="token">Cancels the child process.</param>
    /// <returns>Trimmed local output for exact matching.</returns>
    private async Task<string> MeetingGitAsync(string root, string git, string operation, CancellationToken token)
    {
        try
        {
            var result = await RunProcessAsync(git, "--no-optional-locks -c core.fsmonitor=false -c protocol.ext.allow=never " + operation,
                root, """{"GIT_TERMINAL_PROMPT":"0","GCM_INTERACTIVE":"never"}""", 120, token).ConfigureAwait(false);
            if (result.ExitCode != 0) throw new InvalidOperationException("The local Git check failed.");
            return result.Output.Trim();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Maintenance Git step failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Advance only from the reviewed clean HEAD to the exact fetched tip. Never switch, reset or stash.</summary>
    /// <param name="root">Approved local Git root.</param>
    /// <param name="git">Local Git executable.</param>
    /// <param name="before">Reviewed branch and original HEAD.</param>
    /// <param name="target">Exact proposed origin tip.</param>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>Completion after the resulting checkout has been verified.</returns>
    private async Task AdvanceCheckoutAsync(string root, string git, ComputerBuildBrief before, string target, CancellationToken token)
    {
        try
        {
            var brief = before with { Commit = target };
            if (!before.Valid || !brief.Valid || target == before.Commit) throw new InvalidDataException("A reviewed update is required.");
            await CheckPeerCheckoutAsync(root, git, before, token).ConfigureAwait(false);
            var upstream = await MeetingGitAsync(root, git, "rev-parse --symbolic-full-name @{upstream}", token).ConfigureAwait(false);
            if (upstream != "refs/remotes/origin/" + brief.Branch) throw new InvalidOperationException("Review the configured branch upstream.");
            await MeetingGitAsync(root, git, $"fetch --no-tags --no-recurse-submodules origin refs/heads/{brief.Branch}", token).ConfigureAwait(false);
            var tip = await MeetingGitAsync(root, git, "rev-parse --verify FETCH_HEAD", token).ConfigureAwait(false);
            if (tip != brief.Commit) throw new InvalidOperationException("The branch moved after planning. Start a new meeting.");
            await MeetingGitAsync(root, git, $"merge-base --is-ancestor {before.Commit} {brief.Commit}", token).ConfigureAwait(false);
            await CheckPeerCheckoutAsync(root, git, before, token).ConfigureAwait(false);
            await MeetingGitAsync(root, git, $"merge --ff-only --no-edit --no-overwrite-ignore {brief.Commit}", token).ConfigureAwait(false);
            await CheckPeerCheckoutAsync(root, git, brief, token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Reviewed checkout update stopped ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Check the local registered repository without running arguments from a peer or changing branches.</summary>
    /// <param name="root">Selected, assessed local build directory.</param>
    /// <param name="git">Local Git executable inspected in Toolchains.</param>
    /// <param name="expected">Checkout and test requirements reviewed by the operator.</param>
    /// <param name="token">Cancels Git inspection before continuing the build.</param>
    /// <returns>Completion only for a clean, matching Git root.</returns>
    private async Task CheckPeerCheckoutAsync(string root, string git, ComputerBuildBrief expected, CancellationToken token)
    {
        try
        {
            RequireGitRoot(root, git);
            var result = await RunProcessAsync(git,
                "--no-optional-locks -c core.fsmonitor=false status --porcelain=v2 --branch --no-ahead-behind --untracked-files=normal --ignore-submodules=none",
                root, null, 30, token).ConfigureAwait(false);
            var limit = Math.Max(1, runtimePolicy.GetInt("ProjectMaintenanceMaximumCapturedCharacters"));
            if (result.ExitCode != 0 || result.Output.Length >= limit || !MatchesPeerCheckout(result.Output, expected))
                throw new InvalidOperationException("The selected Git checkout must be clean and match the requested branch and full commit.");
        }
        catch (InvalidOperationException)
        {
            logger.LogWarning("Peer verification stopped because the local checkout could not be confirmed.");
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Git inspection for a build request failed ({Type}).", ex.GetType().Name);
            throw;
        }
    }

    /// <summary>Match complete Git porcelain headers and reject file changes, detached heads and incomplete reports.</summary>
    /// <param name="output">Bounded local Git status output, never included in the response.</param>
    /// <param name="expected">Exact reviewed coordinates.</param>
    /// <returns>True only for a single matching branch and object ID with no file records.</returns>
    internal bool MatchesPeerCheckout(string output, ComputerBuildBrief expected)
    {
        try
        {
            var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            return expected.Valid &&
                lines.Count(line => line.StartsWith("# branch.oid ", StringComparison.Ordinal)) == 1 &&
                lines.Count(line => line.StartsWith("# branch.head ", StringComparison.Ordinal)) == 1 &&
                lines.Contains("# branch.oid " + expected.Commit.ToLowerInvariant(), StringComparer.Ordinal) &&
                lines.Contains("# branch.head " + expected.Branch, StringComparer.Ordinal) &&
                lines.All(line => line.StartsWith("# branch.", StringComparison.Ordinal));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError("Cannot compare local Git metadata ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
