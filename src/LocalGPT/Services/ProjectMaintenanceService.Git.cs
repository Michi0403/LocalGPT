using LocalGPT.BusinessObjects;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services;

/// <summary>Handles individual local Git reviews against the same registered checkout used for meeting jobs.</summary>
public sealed partial class ProjectMaintenanceService
{
    /// <inheritdoc />
    public async Task<object> RunGitAsync(ProjectGitRequest input, string git, bool confirmed, CancellationToken token)
    {
        try
        {
            RequireConfirmation(confirmed, "using Git in the selected project");
            if (input.ProjectId is not Guid projectId || input.RevisionId is not Guid revisionId ||
                input.Action != "stage" && input.File != null || input.Action != "fastForward" && input.Target != null ||
                input.Action != "commit" && (input.Tree != null || input.Subject != null)) throw new InvalidDataException();
            await databaseInitializer.InitializeAsync(token).ConfigureAwait(false);
            await using var db = await dbContextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var project = await db.LocalGptProjects.AsNoTracking().SingleAsync(p => p.Id == projectId && !p.IsArchived, token).ConfigureAwait(false);
            var revision = await db.LocalGptProjectRevisions.AsNoTracking()
                .SingleAsync(r => r.ProjectId == projectId && r.Id == revisionId, token).ConfigureAwait(false);
            var root = NormalizeAbsolutePath(string.IsNullOrWhiteSpace(revision.SourceRootPath) ? project.RootPath : revision.SourceRootPath, nameof(project.RootPath));
            RequireGitRoot(root, git);
            var branch = await MeetingGitAsync(root, git, "symbolic-ref --short HEAD", token).ConfigureAwait(false);
            var head = await MeetingGitAsync(root, git, "rev-parse --verify HEAD", token).ConfigureAwait(false);
            var checkout = new ComputerBuildBrief(project.Name, branch, head, false);
            if (!checkout.Valid || branch != revision.BranchName || input.Head != null && input.Head != head)
                throw new InvalidDataException("Review the current branch and HEAD.");
            var query = input.Action switch
            {
                "status" => "status --porcelain=v2 --branch --untracked-files=normal",
                "branches" => "for-each-ref --count=100 --format=%(refname:short) refs/heads",
                "tags" => "for-each-ref --count=100 --sort=-creatordate --format=%(refname:short) refs/tags",
                "log" => "log -20 --format=%H --no-show-signature",
                "diff" => "diff --no-ext-diff --no-textconv --shortstat HEAD --",
                "origin" when project.PlanRemoteGitSync => $"ls-remote --exit-code --refs origin refs/heads/{branch}",
                _ => null
            };
            if (query != null)
            {
                var report = await MeetingGitAsync(root, git, query, token).ConfigureAwait(false);
                if (report.Length >= Math.Max(1, runtimePolicy.GetInt("ProjectMaintenanceMaximumCapturedCharacters")))
                    throw new InvalidDataException("Git report exceeds the local output bound.");
                return new { Branch = branch, Head = head, Report = report };
            }
            if (input.Head != head || input.Action is not ("stage" or "staged" or "commit" or "push" or "fetch" or "fastForward") ||
                input.Action is "fetch" or "push" or "fastForward" && !project.PlanRemoteGitSync)
                throw new InvalidDataException();
            var workspace = (await GetWorkspaceRootsAsync(projectId, token).ConfigureAwait(false))
                .FirstOrDefault(w => w.IsEnabled && w.ProjectId == projectId && w.ScopeKind == "Project");
            if (workspace == null || workspace.LastPermissionCheckedAtUtc == null || !workspace.LastPermissionReadAccess ||
                !workspace.LastPermissionWriteAccess || string.Equals(workspace.LastPermissionStatus, "Danger", StringComparison.OrdinalIgnoreCase) ||
                !IsPathInside(workspace.RootPath, root)) throw new InvalidOperationException("Review project workspace access.");
            switch (input.Action)
            {
                case "fetch":
                    await MeetingGitAsync(root, git, $"fetch --no-tags --no-recurse-submodules origin refs/heads/{branch}", token).ConfigureAwait(false);
                    return new { Branch = branch, Head = head, Target = await MeetingGitAsync(root, git, "rev-parse --verify FETCH_HEAD", token).ConfigureAwait(false) };
                case "fastForward":
                    if (input.Target == null) throw new InvalidDataException();
                    await AdvanceCheckoutAsync(root, git, checkout, input.Target, token).ConfigureAwait(false);
                    var scan = await ScanProjectFilesAsync(projectId, new() { RevisionId = revisionId, UserConfirmed = confirmed }, token).ConfigureAwait(false);
                    return new { Branch = branch, Head = input.Target, scan.FilesStored, Warnings = scan.Warnings.Count };
                case "stage":
                    if (input.File is not { Length: > 0 and <= 512 } file || file.Any(c => c is '"' or '\\' || char.IsControl(c)) ||
                        file.Split('/').Any(s => s is "" or "." or ".." || s.Equals(".git", StringComparison.OrdinalIgnoreCase)) ||
                        !await db.LocalGptProjectTrackedFiles.AsNoTracking().AnyAsync(f => f.ProjectId == projectId &&
                            f.RevisionId == revisionId && f.ProjectRelativePath == file && f.Exists && f.IsUserApproved && !f.IsGenerated, token).ConfigureAwait(false))
                        throw new InvalidDataException("Select one reviewed project file.");
                    var path = Path.GetFullPath(file, root);
                    if (!IsPathInside(root, path) || !File.Exists(path) || new FileInfo(path).LinkTarget != null) throw new InvalidDataException();
                    await MeetingGitAsync(root, git, $"--literal-pathspecs add -- \"{file}\"", token).ConfigureAwait(false);
                    goto case "staged";
                case "staged":
                    var changes = await MeetingGitAsync(root, git, "diff --cached --no-ext-diff --no-textconv --name-status --", token).ConfigureAwait(false);
                    if (changes.Length >= Math.Max(1, runtimePolicy.GetInt("ProjectMaintenanceMaximumCapturedCharacters")))
                        throw new InvalidOperationException("Review the full staged list in Git.");
                    return new { Branch = branch, Head = head, Changes = changes,
                        Tree = await MeetingGitAsync(root, git, "write-tree", token).ConfigureAwait(false) };
                case "commit":
                    if (input.Subject is not { Length: > 0 and <= 120 } subject || string.IsNullOrWhiteSpace(subject) ||
                        subject.Any(c => c is '"' or '\\' || char.IsControl(c)) ||
                        input.Tree != await MeetingGitAsync(root, git, "write-tree", token).ConfigureAwait(false))
                        throw new InvalidDataException("Review the exact staged tree and subject.");
                    await MeetingGitAsync(root, git, "diff --cached --check --", token).ConfigureAwait(false);
                    await MeetingGitAsync(root, git, $"commit -m \"{subject}\"", token).ConfigureAwait(false);
                    return new { Branch = branch, Head = await MeetingGitAsync(root, git, "rev-parse --verify HEAD", token).ConfigureAwait(false) };
                case "push":
                    await CheckPeerCheckoutAsync(root, git, checkout, token).ConfigureAwait(false);
                    if (await MeetingGitAsync(root, git, "rev-parse --symbolic-full-name @{upstream}", token).ConfigureAwait(false)
                        != "refs/remotes/origin/" + branch) throw new InvalidOperationException("Verify upstream.");
                    await MeetingGitAsync(root, git, $"push --no-follow-tags origin {head}:refs/heads/{branch}", token).ConfigureAwait(false);
                    if (await MeetingGitAsync(root, git, $"ls-remote --exit-code --refs origin refs/heads/{branch}", token).ConfigureAwait(false)
                        != head + "\trefs/heads/" + branch) throw new InvalidDataException("Remote result unknown.");
                    return new { Branch = branch, Head = head, Verified = true };
                default: throw new InvalidDataException();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Local Git review stopped ({Type}).", ex.GetType().Name);
            throw;
        }
    }
}
