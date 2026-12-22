using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace LocalGPT.Services;

/// <summary>Materializes repository-shaped chat upload evidence into LocalGPT's database-first project structure without copying or modifying the source project.</summary>
/// <param name="dbContextFactory">Database context factory used for project persistence.</param>
/// <param name="databaseInitializer">Database initializer used before project persistence.</param>
/// <param name="workspaces">Chat upload workspace service that owns the extracted source roots.</param>
/// <param name="platform">Platform runtime service used to normalize and compare imported workspace paths cross-platform.</param>
/// <param name="runtimePolicy">Database-backed runtime regex/text policy.</param>
/// <param name="logger">Logger used for source-ingestion diagnostics.</param>
public sealed class LearningProjectWorkspaceSyncService(
    IDbContextFactory<LocalGptMemoryDbContext> dbContextFactory,
    IDatabaseInitializationService databaseInitializer,
    IChatUploadWorkspaceService workspaces,
    IPlatformRuntimeService platform,
    ILocalGptRuntimePolicyDataService runtimePolicy,
    ILogger<LearningProjectWorkspaceSyncService> logger) : ILearningProjectWorkspaceSyncService
{
    /// <summary>
    /// Stores the shared read-only excluded directory names value used by <see cref="LearningProjectWorkspaceSyncService"/> across instances of the containing type.
    /// </summary>
    private readonly HashSet<string> ExcludedDirectoryNames = runtimePolicy
        .GetCollection("ExcludedDirectoryNames")
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the parameters value that forms part of the learning project workspace sync state consumed or produced by the surrounding workflow.
    /// </summary>
    /// <value>The parameters value exposed by <see cref="LearningProjectWorkspaceSyncService"/>.</value>
    private LearningProjectWorkspaceSyncRuntimeParameters Parameters => runtimePolicy.GetJson<LearningProjectWorkspaceSyncRuntimeParameters>("LearningProjectWorkspaceSyncRuntimeParametersJson");

    /// <summary>
    /// Stores the shared read-only version element pattern value used by <see cref="LearningProjectWorkspaceSyncService"/> across instances of the containing type.
    /// </summary>
    private readonly Regex VersionElementPattern = runtimePolicy.GetPattern("runtime.project.version-xml");

    /// <summary>
    /// Performs synchronize as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <inheritdoc />
    public async Task<IReadOnlyList<LearningProjectSyncResult>> SynchronizeAsync(string? workspaceName = null, CancellationToken cancellationToken = default, bool sourceApprovedByUser = false)
    {
        try
        {
            var resolvedWorkspaces = ResolveWorkspaces(workspaceName);
            if (resolvedWorkspaces.Count == 0)
            {
                logger.LogInformation("Learning project synchronization skipped because no chat upload workspace is available.");
                return [];
            }

            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            var results = new List<LearningProjectSyncResult>();
            foreach (var workspace in resolvedWorkspaces)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var extractedRoot = Path.Combine(workspace.RootPath, "extracted");
                if (!Directory.Exists(extractedRoot))
                {
                    logger.LogInformation("Learning project synchronization found no extracted source root in workspace {WorkspaceName}.", workspace.WorkspaceName);
                    continue;
                }

                var repositoryRoots = DiscoverRepositoryRoots(extractedRoot);
                if (repositoryRoots.Count == 0)
                {
                    logger.LogInformation("Learning project synchronization found no repository-shaped source tree in workspace {WorkspaceName}.", workspace.WorkspaceName);
                    continue;
                }

                foreach (var repositoryRoot in repositoryRoots)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var result = await SynchronizeRepositoryAsync(
                        workspace.WorkspaceName,
                        workspace.RootPath,
                        Path.Combine(workspace.RootPath, "original"),
                        "ChatUpload",
                        string.Empty,
                        repositoryRoot,
                        sourceApprovedByUser,
                        cancellationToken).ConfigureAwait(false);
                    if (result is not null)
                        results.Add(result);
                }
            }

            logger.LogInformation(
                "Learning project synchronization persisted {ProjectCount} source project revision(s) from {WorkspaceCount} chat upload workspace(s).",
                results.Count,
                resolvedWorkspaces.Count);
            return results;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Learning project synchronization was cancelled.");
            else
                logger.LogError(exception, "Learning project synchronization failed; repository file content was omitted from logs.");
            throw;
        }
    }

    /// <summary>Synchronizes a bounded remote repository cache into canonical LocalGPT project knowledge.</summary>
    /// <inheritdoc />
    public async Task<IReadOnlyList<LearningProjectSyncResult>> SynchronizeRemoteRepositoryAsync(RemoteKnowledgeImportResult remoteSource, CancellationToken cancellationToken = default)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(remoteSource);
            if (string.IsNullOrWhiteSpace(remoteSource.CacheRoot))
                return [];

            var sourceRoot = Path.Combine(remoteSource.CacheRoot, "source");
            if (!Directory.Exists(sourceRoot))
            {
                logger.LogInformation("Remote repository synchronization found no extracted source tree.");
                return [];
            }

            var repositoryRoots = DiscoverRepositoryRoots(sourceRoot);
            if (repositoryRoots.Count == 0)
            {
                logger.LogInformation("Remote repository synchronization found no repository-shaped source tree.");
                return [];
            }

            await databaseInitializer.InitializeAsync(cancellationToken).ConfigureAwait(false);
            var workspaceName = BuildRemoteWorkspaceName(remoteSource);
            var results = new List<LearningProjectSyncResult>(repositoryRoots.Count);
            foreach (var repositoryRoot in repositoryRoots)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await SynchronizeRepositoryAsync(
                    workspaceName,
                    remoteSource.CacheRoot,
                    remoteSource.CacheRoot,
                    "RemoteGitHub",
                    remoteSource.SourceUrl,
                    repositoryRoot,
                    false,
                    cancellationToken).ConfigureAwait(false);
                if (result is not null)
                    results.Add(result);
            }

            logger.LogInformation(
                "Remote repository synchronization persisted {ProjectCount} canonical project(s) from host {SourceHost}.",
                results.Count,
                ResolveSourceHost(remoteSource.SourceUrl));
            return results;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Remote repository synchronization was cancelled.");
            else
                logger.LogError(exception, "Remote repository synchronization failed; repository paths and content were omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Resolves workspace as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="workspaceName">Workspace name value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The chat upload workspace summary produced by the operation.</returns>
    private IReadOnlyList<ChatUploadWorkspaceSummary> ResolveWorkspaces(string? workspaceName)
    {
        try
        {
            var parameters = Parameters;
            var candidates = workspaces.ListWorkspaces(parameters.WorkspaceScanMaximum);
            if (candidates.Count == 0)
                return [];

            if (string.IsNullOrWhiteSpace(workspaceName))
                return [candidates[0]];

            var requestedName = workspaceName.Trim();
            var requested = candidates.FirstOrDefault(item => string.Equals(item.WorkspaceName, requestedName, StringComparison.OrdinalIgnoreCase));
            if (requested is null)
            {
                logger.LogWarning("Requested learning workspace {WorkspaceName} is no longer available; no other workspace will be substituted for source-backed learning.", requestedName);
                return [];
            }

            if (!parameters.IncludeNewerWorkspacesWhenExplicitWorkspaceIsStale)
                return [requested];

            return candidates
                .Where(item => string.Equals(item.WorkspaceName, requested.WorkspaceName, StringComparison.OrdinalIgnoreCase)
                    || item.CreatedAtUtc >= requested.CreatedAtUtc)
                .OrderBy(item => item.CreatedAtUtc)
                .ThenBy(item => item.WorkspaceName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving learning chat upload workspaces failed.");
            throw;
        }
    }

    /// <summary>
    /// Discovers repository roots as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="extractedRoot">Extracted root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private List<string> DiscoverRepositoryRoots(string extractedRoot)
    {
        try
        {
            var candidates = new HashSet<string>(platform.PathComparer);
            var markers = EnumerateRepositoryFiles(extractedRoot)
                .Where(IsRepositoryMarker)
                .Take(Parameters.RepositoryMarkerMaximum);
            foreach (var projectFile in markers)
            {
                var directory = Path.GetDirectoryName(projectFile);
                if (string.IsNullOrWhiteSpace(directory))
                    continue;

                var root = FindRepositoryRoot(directory, extractedRoot);
                if (!string.IsNullOrWhiteSpace(root))
                    candidates.Add(root);
            }

            // A user-supplied Git repository may intentionally contain no language/package marker at its root.
            // Treat .git/config as repository identity evidence without adding Git internals to tracked source content.
            foreach (var gitDirectory in Directory.EnumerateDirectories(extractedRoot, ".git", SearchOption.AllDirectories).Take(Parameters.GitDirectoryMaximum))
            {
                var gitConfig = Path.Combine(gitDirectory, "config");
                if (!File.Exists(gitConfig))
                    continue;

                var repositoryDirectory = Directory.GetParent(gitDirectory);
                if (repositoryDirectory is not null && platform.IsSameOrDescendantPath(extractedRoot, repositoryDirectory.FullName))
                    candidates.Add(repositoryDirectory.FullName);
            }

            return candidates
                .Where(path => Directory.Exists(path))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Discovering repository roots in the chat upload workspace failed.");
            throw;
        }
    }

    /// <summary>
    /// Finds repository root as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="startDirectory">Start directory value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="extractedRoot">Extracted root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string FindRepositoryRoot(string startDirectory, string extractedRoot)
    {
        try
        {
            var current = new DirectoryInfo(startDirectory);
            var extracted = platform.NormalizeAbsolutePath(extractedRoot);
            DirectoryInfo? best = null;
            while (current is not null && platform.IsSameOrDescendantPath(extracted, current.FullName))
            {
                if (File.Exists(Path.Combine(current.FullName, "global.json")) ||
                    current.EnumerateFiles("*.sln", SearchOption.TopDirectoryOnly).Any() ||
                    current.EnumerateFiles("*.slnx", SearchOption.TopDirectoryOnly).Any() ||
                    current.EnumerateFiles("*.csproj", SearchOption.TopDirectoryOnly).Any() ||
                    new[] { "pom.xml", "build.gradle", "build.gradle.kts", "package.json", "Cargo.toml", "go.mod", "pyproject.toml", "requirements.txt", "fabric.mod.json", "mods.toml", "neoforge.mods.toml", "paper-plugin.yml", "plugin.yml" }.Any(name => File.Exists(Path.Combine(current.FullName, name))) ||
                    (Directory.Exists(Path.Combine(current.FullName, "src")) && current.EnumerateFiles("*.md", SearchOption.TopDirectoryOnly).Any()))
                {
                    best = current;
                }

                if (platform.PathsEqual(current.FullName, extracted))
                    break;
                current = current.Parent;
            }

            return best?.FullName ?? startDirectory;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving a repository root failed; path content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Performs synchronize repository as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="workspaceName">Display name of the chat or remote cache workspace that supplied the repository.</param>
    /// <param name="workspaceRootPath">Owning chat workspace or remote-cache root associated with the learned source.</param>
    /// <param name="snapshotArchivePath">Path metadata that identifies the supplied upload/cache snapshot without modifying it.</param>
    /// <param name="sourceKind">Evidence transport such as ChatUpload or RemoteGitHub.</param>
    /// <param name="sourceReference">Canonical public repository URL when the source came from a user-requested remote refresh.</param>
    /// <param name="repositoryRoot">Repository root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="sourceApprovedByUser">Whether the user explicitly approved this source, so its tracked source files may be cloned into working copies.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The learning project sync result produced by the operation.</returns>
    private async Task<LearningProjectSyncResult?> SynchronizeRepositoryAsync(
        string workspaceName,
        string workspaceRootPath,
        string snapshotArchivePath,
        string sourceKind,
        string sourceReference,
        string repositoryRoot,
        bool sourceApprovedByUser,
        CancellationToken cancellationToken)
    {
        try
        {
            var source = InspectRepository(repositoryRoot);
            if (source.ProjectFiles.Count == 0)
                return null;

            var files = EnumerateRepositoryFiles(repositoryRoot).ToList();
            if (files.Count == 0)
                return null;

            var now = DateTime.UtcNow;
            var sourceSnapshotHash = await ComputeRepositorySnapshotHashAsync(repositoryRoot, files, cancellationToken).ConfigureAwait(false);
            var structureEntries = files.Select(path => BuildStructureEntry(repositoryRoot, path)).ToList();
            var databaseProjectName = CanonicalDatabaseProjectName(source.ProjectName);
            var structureJson = JsonSerializer.Serialize(new
            {
                ProjectName = databaseProjectName,
                source.Version,
                source.SdkVersion,
                TargetFrameworks = source.TargetFrameworks,
                ProjectType = source.ProjectType,
                Toolchains = source.Toolchains,
                WorkspaceName = workspaceName,
                WorkspaceRoot = workspaceRootPath,
                RepositoryRoot = repositoryRoot,
                SourceKind = sourceKind,
                SourceReference = sourceReference,
                SourceSnapshotHash = sourceSnapshotHash,
                FileCount = structureEntries.Count,
                Files = structureEntries
            });

            var db = await dbContextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using var configuredDbAsyncDisposal = db.ConfigureAwait(false);

            var projects = await db.LocalGptProjects.ToListAsync(cancellationToken).ConfigureAwait(false);
            var project = projects.FirstOrDefault(item => IsSameProjectIdentity(item.Name, source.ProjectName));
            if (project is null)
            {
                project = new LocalGptProject
                {
                    Id = Guid.NewGuid(),
                    CreatedAtUtc = now,
                    Name = databaseProjectName,
                    Purpose = $"Source-backed project learned from {workspaceName}.",
                    RecommendGit = true
                };
                db.LocalGptProjects.Add(project);
            }

            project.Name = databaseProjectName;
            project.RootPath = repositoryRoot;
            project.ProjectType = source.ProjectType;
            project.SolutionPath = source.SolutionPath;
            project.CurrentVersion = source.Version;
            project.Status = "Active";
            project.IsArchived = false;
            project.UpdatedAtUtc = now;

            var existingVersions = await db.LocalGptProjectVersions
                .Where(item => item.ProjectId == project.Id)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var item in existingVersions)
                item.IsCurrent = string.Equals(item.Version, source.Version, StringComparison.OrdinalIgnoreCase);
            var version = existingVersions.FirstOrDefault(item => string.Equals(item.Version, source.Version, StringComparison.OrdinalIgnoreCase));
            if (version is null)
            {
                version = new LocalGptProjectVersion
                {
                    Id = Guid.NewGuid(),
                    ProjectId = project.Id,
                    Version = source.Version,
                    Notes = "Source-backed version detected from repository metadata. Runtime/framework values are read from source and are not model guesses.",
                    CreatedAtUtc = now
                };
                db.LocalGptProjectVersions.Add(version);
            }
            version.PathSnapshot = repositoryRoot;
            version.IsCurrent = true;

            var existingRevisions = await db.LocalGptProjectRevisions
                .Where(item => item.ProjectId == project.Id)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var previousRevision = existingRevisions
                .Where(item => item.IsCurrent && !string.Equals(item.SourceSnapshotHash, sourceSnapshotHash, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => item.UpdatedAtUtc)
                .FirstOrDefault()
                ?? existingRevisions
                    .Where(item => !string.Equals(item.SourceSnapshotHash, sourceSnapshotHash, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(item => item.UpdatedAtUtc)
                    .FirstOrDefault();
            foreach (var item in existingRevisions)
                item.IsCurrent = false;
            var revisionName = $"source-{source.Version}-{sourceSnapshotHash[..12].ToLowerInvariant()}";
            var revision = existingRevisions.FirstOrDefault(item => string.Equals(item.SourceSnapshotHash, sourceSnapshotHash, StringComparison.OrdinalIgnoreCase));
            if (revision is null)
            {
                revision = new LocalGptProjectRevision
                {
                    Id = Guid.NewGuid(),
                    ProjectId = project.Id,
                    ParentRevisionId = previousRevision?.Id,
                    CreatedAtUtc = now,
                    BranchName = sourceKind == "RemoteGitHub" ? "remote-main" : "chat-upload",
                    RevisionName = revisionName,
                    CreatedBy = sourceKind == "RemoteGitHub" ? "User-requested remote repository refresh" : "Chat upload workspace",
                    SourceSnapshotHash = sourceSnapshotHash
                };
                db.LocalGptProjectRevisions.Add(revision);
            }
            revision.UpdatedAtUtc = now;
            revision.IsCurrent = true;
            revision.SourceRootPath = repositoryRoot;
            revision.SolutionPath = source.SolutionPath;
            revision.ProjectStructureJson = structureJson;
            revision.SnapshotArchivePath = snapshotArchivePath;

            var workspaceRootName = sourceKind == "RemoteGitHub" ? "Remote repository cache" : "Chat upload source";
            var workspaceRoot = await db.ProjectWorkspaceRoots
                .SingleOrDefaultAsync(item => item.ProjectId == project.Id && item.ScopeKind == "Project" && item.Name == workspaceRootName, cancellationToken)
                .ConfigureAwait(false);
            if (workspaceRoot is null)
            {
                workspaceRoot = new ProjectWorkspaceRoot
                {
                    Id = Guid.NewGuid(),
                    ProjectId = project.Id,
                    ScopeKind = "Project",
                    Name = workspaceRootName,
                    CreatedAtUtc = now
                };
                db.ProjectWorkspaceRoots.Add(workspaceRoot);
            }
            workspaceRoot.RootPath = repositoryRoot;
            workspaceRoot.EnvironmentRootPath = repositoryRoot;
            workspaceRoot.EnvironmentKind = "LocalHost";
            workspaceRoot.SolutionPattern = runtimePolicy.GetPattern("runtime.project.solution-file-extension").ToString();
            workspaceRoot.ProjectTypePattern = $@"(?i){Regex.Escape(source.ProjectType)}";
            workspaceRoot.DefaultSubdirectoriesJson = JsonSerializer.Serialize(Directory.EnumerateDirectories(repositoryRoot, "*", SearchOption.TopDirectoryOnly).Select(Path.GetFileName).Where(name => !string.IsNullOrWhiteSpace(name)).OrderBy(name => name, StringComparer.OrdinalIgnoreCase));
            workspaceRoot.ExpectedStructureRegex = BuildExpectedStructureRegex(source);
            workspaceRoot.AccessPolicyJson = "[\"read\"]";
            workspaceRoot.LastPermissionStatus = "SourceBackedReadOnly";
            workspaceRoot.LastPermissionReadAccess = true;
            workspaceRoot.LastPermissionWriteAccess = false;
            workspaceRoot.LastPermissionSummary = $"Prefilled from {workspaceName}; source is evidence and is not modified by learning synchronization.";
            workspaceRoot.LastPermissionCheckedAtUtc = now;
            workspaceRoot.Priority = 1;
            workspaceRoot.IsDefault = true;
            workspaceRoot.IsEnabled = true;
            workspaceRoot.UpdatedAtUtc = now;

            await SynchronizeSourceRequirementsAsync(db, project.Id, revision.Id, source, now, cancellationToken).ConfigureAwait(false);
            await SynchronizeSourceRepositoryArtifactAsync(db, project.Id, revision.Id, sourceReference, sourceKind, now, cancellationToken).ConfigureAwait(false);
            await SynchronizeTrackedFilesAsync(db, project.Id, revision.Id, repositoryRoot, source.SolutionPath, files, now, sourceApprovedByUser, cancellationToken).ConfigureAwait(false);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return new LearningProjectSyncResult(
                project.Id,
                revision.Id,
                project.Name,
                source.Version,
                source.SdkVersion,
                source.TargetFrameworks,
                workspaceName,
                repositoryRoot,
                structureEntries.Count,
                sourceSnapshotHash);
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Synchronizing one learned source repository was cancelled.");
            else
                logger.LogError(exception, "Synchronizing one learned source repository failed; repository content and paths were omitted from logs.");
            throw;
        }
    }

    /// <summary>Builds a stable display name for a remote repository workspace without exposing local paths.</summary>
    /// <param name="remoteSource">Remote source result used to identify the public repository.</param>
    /// <returns>A bounded workspace display name.</returns>
    private string BuildRemoteWorkspaceName(RemoteKnowledgeImportResult remoteSource)
    {
        try
        {
            if (Uri.TryCreate(remoteSource.SourceUrl, UriKind.Absolute, out var uri))
                return $"GitHub {uri.Host}{uri.AbsolutePath.TrimEnd('/')} @ {remoteSource.ResolvedRevision}";
            return $"Remote repository @ {remoteSource.ResolvedRevision}";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Building the remote repository workspace label failed.");
            throw;
        }
    }

    /// <summary>Resolves only the public host used for bounded remote-source diagnostics.</summary>
    /// <param name="sourceUrl">Public source URL.</param>
    /// <returns>The source host or an unresolved marker.</returns>
    private string ResolveSourceHost(string sourceUrl)
    {
        try
        {
            return Uri.TryCreate(sourceUrl, UriKind.Absolute, out var uri) ? uri.Host : "unresolved";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving the remote repository source host failed.");
            throw;
        }
    }

    /// <summary>Maps source identity to the stable database project name used by LocalGPT project maintenance.</summary>
    /// <param name="sourceProjectName">Canonical source identity detected from repository files.</param>
    /// <returns>The stable database project name.</returns>
    private string CanonicalDatabaseProjectName(string sourceProjectName)
    {
        try
        {
            if (string.Equals(sourceProjectName, "LocalGPT", StringComparison.OrdinalIgnoreCase))
                return "LocalGPT Core";
            if (string.Equals(sourceProjectName, "PublisherStudio", StringComparison.OrdinalIgnoreCase))
                return "PublisherStudio";
            return sourceProjectName;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving the canonical database project name failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs inspect repository as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="repositoryRoot">Repository root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The repository inspection produced by the operation.</returns>
    private RepositoryInspection InspectRepository(string repositoryRoot)
    {
        try
        {
            var allFiles = EnumerateRepositoryFiles(repositoryRoot).ToList();
            var dotnetProjectFiles = allFiles.Where(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)).ToList();
            var markerFiles = allFiles.Where(IsRepositoryMarker).OrderBy(path => path.Count(character => character is '/' or '\\')).ThenBy(path => path, StringComparer.OrdinalIgnoreCase).ToList();
            if (markerFiles.Count == 0)
            {
                var gitConfig = Path.Combine(repositoryRoot, ".git", "config");
                if (!File.Exists(gitConfig))
                    return new RepositoryInspection(Path.GetFileName(repositoryRoot), "0.0.0-source", string.Empty, [], string.Empty, [], "Unknown", []);
                return new RepositoryInspection(Path.GetFileName(repositoryRoot), "0.0.0-source", string.Empty, [], string.Empty, [gitConfig], "GitRepository", ["Git"]);
            }

            var preferred = dotnetProjectFiles.FirstOrDefault(path => string.Equals(Path.GetFileNameWithoutExtension(path), "LocalGPT", StringComparison.OrdinalIgnoreCase))
                ?? dotnetProjectFiles.FirstOrDefault(path => string.Equals(Path.GetFileNameWithoutExtension(path), "PublisherStudio.Web", StringComparison.OrdinalIgnoreCase))
                ?? dotnetProjectFiles.FirstOrDefault(path => string.Equals(Path.GetFileNameWithoutExtension(path), "PublisherStudio", StringComparison.OrdinalIgnoreCase))
                ?? dotnetProjectFiles.FirstOrDefault(path => string.Equals(Path.GetFileNameWithoutExtension(path), "BlazorPublisher", StringComparison.OrdinalIgnoreCase))
                ?? markerFiles.First();

            var projectType = DetermineProjectType(markerFiles);
            var toolchains = DetermineToolchains(markerFiles);
            var generic = ReadGenericProjectIdentity(preferred, repositoryRoot);
            var projectName = dotnetProjectFiles.Count > 0
                ? CanonicalProjectName(Path.GetFileNameWithoutExtension(preferred), repositoryRoot, dotnetProjectFiles)
                : generic.Name;
            var version = dotnetProjectFiles.Count > 0 ? ReadProjectVersion(preferred) : generic.Version;
            var sdkVersion = ReadSdkVersion(Path.Combine(repositoryRoot, "global.json"));
            var frameworks = ReadTargetFrameworks(dotnetProjectFiles);
            var solutionPath = allFiles
                .Where(path => path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault() ?? preferred;

            return new RepositoryInspection(projectName, version, sdkVersion, frameworks, solutionPath, markerFiles, projectType, toolchains);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Inspecting repository metadata failed; source content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Determines whether repository marker as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="path">Path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsRepositoryMarker(string path)
    {
        try
        {
            var name = Path.GetFileName(path);
            var extension = Path.GetExtension(path);
            var result = extension.Equals(".csproj", StringComparison.OrdinalIgnoreCase) || extension.Equals(".sln", StringComparison.OrdinalIgnoreCase) || extension.Equals(".slnx", StringComparison.OrdinalIgnoreCase)
                || name.Equals("global.json", StringComparison.OrdinalIgnoreCase) || name.Equals("pom.xml", StringComparison.OrdinalIgnoreCase)
                || name.Equals("build.gradle", StringComparison.OrdinalIgnoreCase) || name.Equals("build.gradle.kts", StringComparison.OrdinalIgnoreCase)
                || name.Equals("package.json", StringComparison.OrdinalIgnoreCase) || name.Equals("pnpm-lock.yaml", StringComparison.OrdinalIgnoreCase) || name.Equals("yarn.lock", StringComparison.OrdinalIgnoreCase)
                || name.Equals("Cargo.toml", StringComparison.OrdinalIgnoreCase) || name.Equals("go.mod", StringComparison.OrdinalIgnoreCase)
                || name.Equals("pyproject.toml", StringComparison.OrdinalIgnoreCase) || name.Equals("requirements.txt", StringComparison.OrdinalIgnoreCase)
                || name.Equals("fabric.mod.json", StringComparison.OrdinalIgnoreCase) || name.Equals("mods.toml", StringComparison.OrdinalIgnoreCase)
                || name.Equals("neoforge.mods.toml", StringComparison.OrdinalIgnoreCase) || name.Equals("paper-plugin.yml", StringComparison.OrdinalIgnoreCase) || name.Equals("plugin.yml", StringComparison.OrdinalIgnoreCase);
            logger.LogDebug("Repository marker classification completed.");
            return result;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Repository marker classification failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs determine project type as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="markerFiles">String dependency used by the learning project workspace sync workflow to provide the corresponding application capability.</param>
    /// <returns>The string produced by the operation.</returns>
    private string DetermineProjectType(IReadOnlyList<string> markerFiles)
    {
        try
        {
            bool Has(string name) => markerFiles.Any(path => string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase));
            string result;
            if (markerFiles.Any(path => path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))) result = "DotNetSolution";
            else if (markerFiles.Any(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))) result = "DotNetProject";
            else if (Has("fabric.mod.json") || Has("mods.toml") || Has("neoforge.mods.toml")) result = "MinecraftMod";
            else if (Has("paper-plugin.yml") || Has("plugin.yml")) result = "MinecraftPlugin";
            else if (Has("pom.xml")) result = "JavaMaven";
            else if (Has("build.gradle") || Has("build.gradle.kts")) result = "JavaGradle";
            else if (Has("package.json")) result = "Node";
            else if (Has("Cargo.toml")) result = "Rust";
            else if (Has("go.mod")) result = "Go";
            else if (Has("pyproject.toml") || Has("requirements.txt")) result = "Python";
            else result = "GenericRepository";
            logger.LogDebug("Repository project type classified as {ProjectType}.", result);
            return result;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Repository project-type classification failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs determine toolchains as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="markerFiles">String dependency used by the learning project workspace sync workflow to provide the corresponding application capability.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<string> DetermineToolchains(IReadOnlyList<string> markerFiles)
    {
        try
        {
            var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var names = markerFiles.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (markerFiles.Any(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))) values.Add(".NET/MSBuild");
            if (names.Contains("pom.xml")) values.Add("Java/Maven");
            if (names.Contains("build.gradle") || names.Contains("build.gradle.kts")) values.Add("Java/Gradle");
            if (names.Contains("package.json")) values.Add("Node/npm");
            if (names.Contains("pnpm-lock.yaml")) values.Add("Node/pnpm");
            if (names.Contains("yarn.lock")) values.Add("Node/yarn");
            if (names.Contains("Cargo.toml")) values.Add("Rust/Cargo");
            if (names.Contains("go.mod")) values.Add("Go");
            if (names.Contains("pyproject.toml") || names.Contains("requirements.txt")) values.Add("Python");
            if (names.Contains("fabric.mod.json")) values.Add("Minecraft/Fabric");
            if (names.Contains("mods.toml")) values.Add("Minecraft/Forge");
            if (names.Contains("neoforge.mods.toml")) values.Add("Minecraft/NeoForge");
            if (names.Contains("paper-plugin.yml") || names.Contains("plugin.yml")) values.Add("Minecraft/Paper/Bukkit");
            var result = values.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList();
            logger.LogDebug("Detected {ToolchainCount} repository toolchain(s).", result.Count);
            return result;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Repository toolchain classification failed.");
            throw;
        }
    }

    /// <summary>
    /// Reads generic project identity as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="preferred">Preferred value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="repositoryRoot">Repository root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string name string version produced by the operation.</returns>
    private (string Name, string Version) ReadGenericProjectIdentity(string preferred, string repositoryRoot)
    {
        try
        {
            var name = Path.GetFileName(repositoryRoot);
            var version = "0.0.0-source";
            try
            {
                var fileName = Path.GetFileName(preferred);
                var text = File.ReadAllText(preferred);
                if (fileName.Equals("package.json", StringComparison.OrdinalIgnoreCase) || fileName.Equals("fabric.mod.json", StringComparison.OrdinalIgnoreCase))
                {
                    using var json = JsonDocument.Parse(text);
                    if (json.RootElement.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String) name = n.GetString()?.Trim() ?? name;
                    if (json.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(name)) name = id.GetString()?.Trim() ?? name;
                    if (json.RootElement.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String) version = v.GetString()?.Trim() ?? version;
                }
                else if (fileName.Equals("pom.xml", StringComparison.OrdinalIgnoreCase))
                {
                    var doc = XDocument.Parse(text);
                    name = doc.Descendants().FirstOrDefault(element => element.Name.LocalName == "artifactId")?.Value?.Trim() ?? name;
                    version = doc.Descendants().FirstOrDefault(element => element.Name.LocalName == "version")?.Value?.Trim() ?? version;
                }
                else if (fileName.Equals("Cargo.toml", StringComparison.OrdinalIgnoreCase) || fileName.Equals("pyproject.toml", StringComparison.OrdinalIgnoreCase))
                {
                    var nameMatch = runtimePolicy.GetPattern("runtime.project.toml-package-name").Match(text);
                    var versionMatch = runtimePolicy.GetPattern("runtime.project.toml-package-version").Match(text);
                    if (nameMatch.Success) name = nameMatch.Groups[1].Value.Trim();
                    if (versionMatch.Success) version = versionMatch.Groups[1].Value.Trim();
                }
                else if (fileName.Equals("go.mod", StringComparison.OrdinalIgnoreCase))
                {
                    var module = runtimePolicy.GetPattern("runtime.project.go-module").Match(text);
                    if (module.Success) name = module.Groups[1].Value.Split('/').Last();
                }
            }
            catch { }
            if (string.IsNullOrWhiteSpace(name)) name = "ImportedProject";
            return (name, version);
        }
        catch (Exception operationFailure) when (operationFailure is not OperationCanceledException)
        {
            logger.LogError("LearningProjectWorkspaceSyncService.ReadGenericProjectIdentity failed ({FailureType}).", operationFailure.GetType().Name);
            throw;
        }
    }

    /// <summary>
    /// Determines the canonical project name as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="preferredProjectName">Preferred project name value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="repositoryRoot">Repository root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="projectFiles">String dependency used by the learning project workspace sync workflow to provide the corresponding application capability.</param>
    /// <returns>The string produced by the operation.</returns>
    private string CanonicalProjectName(string preferredProjectName, string repositoryRoot, IReadOnlyList<string> projectFiles)
    {
        try
        {
            if (projectFiles.Any(path => string.Equals(Path.GetFileName(path), "LocalGPT.csproj", StringComparison.OrdinalIgnoreCase)))
                return "LocalGPT";
            if (projectFiles.Any(path => Path.GetFileNameWithoutExtension(path).StartsWith("PublisherStudio", StringComparison.OrdinalIgnoreCase)) ||
                projectFiles.Any(path => string.Equals(Path.GetFileName(path), "BlazorPublisher.csproj", StringComparison.OrdinalIgnoreCase)) ||
                Path.GetFileName(repositoryRoot).Contains("PublisherStudio", StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(repositoryRoot).Contains("BlazorPublisher", StringComparison.OrdinalIgnoreCase))
                return "PublisherStudio";

            var name = preferredProjectName;
            if (string.IsNullOrWhiteSpace(name))
                name = Path.GetFileName(repositoryRoot);
            return runtimePolicy.GetPattern("runtime.project.trailing-version").Replace(name, string.Empty).Trim(' ', '-', '_');
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving source-backed project identity failed.");
            throw;
        }
    }

    /// <summary>
    /// Reads project version as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="projectFile">Project file value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ReadProjectVersion(string projectFile)
    {
        try
        {
            var text = File.ReadAllText(projectFile);
            var match = VersionElementPattern.Match(text);
            return match.Success && !string.IsNullOrWhiteSpace(match.Groups[1].Value)
                ? match.Groups[1].Value.Trim()
                : "0.0.0-source";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Reading project version metadata failed; file path omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Reads sdk version as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="globalJsonPath">Global json path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ReadSdkVersion(string globalJsonPath)
    {
        try
        {
            if (!File.Exists(globalJsonPath))
                return string.Empty;
            using var document = JsonDocument.Parse(File.ReadAllText(globalJsonPath));
            return document.RootElement.TryGetProperty("sdk", out var sdk) && sdk.TryGetProperty("version", out var version)
                ? version.GetString()?.Trim() ?? string.Empty
                : string.Empty;
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Reading global.json SDK metadata failed; the source-backed SDK requirement will remain unspecified.");
            return string.Empty;
        }
    }

    /// <summary>
    /// Reads target frameworks as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="projectFiles">String dependency used by the learning project workspace sync workflow to provide the corresponding application capability.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<string> ReadTargetFrameworks(IReadOnlyList<string> projectFiles)
    {
        try
        {
            var values = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var projectFile in projectFiles)
            {
                try
                {
                    var document = XDocument.Load(projectFile, LoadOptions.None);
                    foreach (var element in document.Descendants().Where(item => item.Name.LocalName is "TargetFramework" or "TargetFrameworks"))
                    {
                        foreach (var value in element.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                            values.Add(value);
                    }
                }
                catch (Exception exception)
                {
                    logger.LogWarning(exception, "Reading target-framework metadata from one project file failed; that file will not contribute a framework claim.");
                }
            }
            return values.OrderBy(value => value, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Collecting source-backed target framework metadata failed.");
            throw;
        }
    }

    /// <summary>
    /// Performs synchronize source requirements as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="db">Database value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="projectId">Identifier of the project to use for this operation.</param>
    /// <param name="revisionId">Identifier of the revision to use for this operation.</param>
    /// <param name="source">Source value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="now">Now value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task SynchronizeSourceRequirementsAsync(
        LocalGptMemoryDbContext db,
        Guid projectId,
        Guid revisionId,
        RepositoryInspection source,
        DateTime now,
        CancellationToken cancellationToken)
    {
        try
        {
            var existing = await db.LocalGptProjectRequirements
                .Where(item => item.ProjectId == projectId && item.SourceKind == "RepositoryMetadata")
                .ToListAsync(cancellationToken).ConfigureAwait(false);

            var required = new List<(string Name, string Description, string Capability)>();
            if (!string.IsNullOrWhiteSpace(source.SdkVersion))
                required.Add((".NET SDK", $"Repository global.json requires SDK {source.SdkVersion}.", $"dotnet-sdk:{source.SdkVersion}"));
            foreach (var framework in source.TargetFrameworks)
                required.Add(("Target framework", $"Repository project metadata declares target framework {framework}.", $"target-framework:{framework}"));
            foreach (var toolchain in source.Toolchains)
                required.Add(("Toolchain", $"Repository evidence declares or strongly indicates {toolchain}.", $"toolchain:{toolchain}"));

            var requiredCapabilities = required
                .Select(item => item.Capability)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var requirement in required)
            {
                var row = existing.FirstOrDefault(item => string.Equals(item.RequiredCapability, requirement.Capability, StringComparison.OrdinalIgnoreCase));
                if (row is null)
                {
                    row = new LocalGptProjectRequirement
                    {
                        Id = Guid.NewGuid(),
                        ProjectId = projectId,
                        CreatedAtUtc = now,
                        SourceKind = "RepositoryMetadata"
                    };
                    db.LocalGptProjectRequirements.Add(row);
                }
                row.RevisionId = revisionId;
                row.Name = requirement.Name;
                row.Description = requirement.Description;
                row.RequirementType = "Runtime";
                row.Status = "Required";
                row.Priority = "Required";
                row.RequiredCapability = requirement.Capability;
                row.IsUserApproved = true;
                row.UpdatedAtUtc = now;
            }

            foreach (var stale in existing.Where(item => !requiredCapabilities.Contains(item.RequiredCapability)))
            {
                stale.RevisionId = revisionId;
                stale.Status = "Superseded";
                stale.Priority = "Historical";
                stale.IsUserApproved = false;
                stale.UpdatedAtUtc = now;
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Synchronizing source-backed project requirements failed.");
            throw;
        }
    }

    /// <summary>Persists the canonical public repository source alongside a source-backed project revision when one is known.</summary>
    /// <param name="db">Database context used for project persistence.</param>
    /// <param name="projectId">Project that owns the source reference.</param>
    /// <param name="revisionId">Current source-backed revision associated with the repository reference.</param>
    /// <param name="sourceReference">Canonical public source URL, when supplied by a remote refresh.</param>
    /// <param name="sourceKind">Source transport that produced the repository evidence.</param>
    /// <param name="now">UTC timestamp used for deterministic audit metadata.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the repository source artifact has been synchronized.</returns>
    private async Task SynchronizeSourceRepositoryArtifactAsync(
        LocalGptMemoryDbContext db,
        Guid projectId,
        Guid revisionId,
        string sourceReference,
        string sourceKind,
        DateTime now,
        CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(sourceReference))
                return;

            var artifact = await db.LocalGptProjectArtifacts
                .SingleOrDefaultAsync(
                    item => item.ProjectId == projectId && item.ArtifactKind == "SourceRepository" && item.Name == "Canonical repository source",
                    cancellationToken)
                .ConfigureAwait(false);
            if (artifact is null)
            {
                artifact = new LocalGptProjectArtifact
                {
                    Id = Guid.NewGuid(),
                    ProjectId = projectId,
                    ArtifactKind = "SourceRepository",
                    Name = "Canonical repository source",
                    CreatedAtUtc = now
                };
                db.LocalGptProjectArtifacts.Add(artifact);
            }

            artifact.RevisionId = revisionId;
            artifact.Value = sourceReference.Trim();
            artifact.DataType = "uri";
            artifact.Description = $"Canonical public repository source last verified through {sourceKind} evidence.";
            artifact.Flags = "source-backed;read-only";
            artifact.CouncilReviewStatus = "Current";
            artifact.IsSensitive = false;
            artifact.IsUserApproved = true;
            artifact.UpdatedAtUtc = now;
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Synchronizing a canonical repository source artifact was cancelled.");
            else
                logger.LogError(exception, "Synchronizing a canonical repository source artifact failed; the repository URL was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Performs synchronize tracked files as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="db">Database value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="projectId">Identifier of the project to use for this operation.</param>
    /// <param name="revisionId">Identifier of the revision to use for this operation.</param>
    /// <param name="repositoryRoot">Repository root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="solutionPath">Solution path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="files">String dependency used by the learning project workspace sync workflow to provide the corresponding application capability.</param>
    /// <param name="now">Now value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="sourceApprovedByUser">Whether the user explicitly approved this source; its non-generated files are then approved for working-copy cloning.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>A task that completes when the operation has finished.</returns>
    private async Task SynchronizeTrackedFilesAsync(
        LocalGptMemoryDbContext db,
        Guid projectId,
        Guid revisionId,
        string repositoryRoot,
        string solutionPath,
        IReadOnlyList<string> files,
        DateTime now,
        bool sourceApprovedByUser,
        CancellationToken cancellationToken)
    {
        try
        {
            var existingRows = await db.LocalGptProjectTrackedFiles
                .Where(item => item.ProjectId == projectId && item.RevisionId == revisionId)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            var existing = existingRows.ToDictionary(item => item.ProjectRelativePath, StringComparer.OrdinalIgnoreCase);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var path in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = NormalizeRelativePath(Path.GetRelativePath(repositoryRoot, path));
                seen.Add(relative);
                var info = new FileInfo(path);
                var hash = await ComputeFileHashAsync(path, cancellationToken).ConfigureAwait(false);
                if (!existing.TryGetValue(relative, out var row))
                {
                    row = new LocalGptProjectTrackedFile
                    {
                        Id = Guid.NewGuid(),
                        ProjectId = projectId,
                        RevisionId = revisionId,
                        ProjectRelativePath = relative
                    };
                    db.LocalGptProjectTrackedFiles.Add(row);
                }

                row.StableFileKey = CreateStableFileKey(projectId, relative);
                row.AbsolutePath = path;
                row.WorkspaceRelativePath = relative;
                row.SolutionPath = solutionPath;
                row.ProjectFilePath = ResolveOwningProjectFile(repositoryRoot, path);
                row.FileName = Path.GetFileName(path);
                row.Extension = Path.GetExtension(path);
                row.ContentType = GuessContentType(path);
                row.EncodingName = IsLikelyTextFile(path) ? "utf-8" : "binary";
                row.FileRole = GuessFileRole(relative);
                if (!string.Equals(row.ContentHash, hash, StringComparison.OrdinalIgnoreCase) || !row.Exists)
                {
                    row.LearningStatus = "Pending";
                    row.LearningReadCharacters = 0;
                    row.LearningReadComplete = false;
                    row.LearningReviewedHash = string.Empty;
                    row.LearningEvidence = string.Empty;
                    row.LearningBlockReason = string.Empty;
                    row.LearningUpdatedAtUtc = now;
                    row.LearningCompletedAtUtc = null;
                }
                row.ContentHash = hash;
                row.SizeBytes = info.Length;
                row.LastWriteTimeUtc = info.LastWriteTimeUtc;
                row.LastSeenAtUtc = now;
                row.Exists = true;
                row.IsGenerated = relative.Contains("/generated/", StringComparison.OrdinalIgnoreCase) || relative.EndsWith(".g.cs", StringComparison.OrdinalIgnoreCase);
                // A confirmed import promotion approves its source the same way a confirmed manual scan does;
                // without it code generation clones zero files from a freshly imported project. Approval is
                // only ever granted here, never revoked, so a user's later decision is kept.
                if (sourceApprovedByUser && !row.IsGenerated)
                    row.IsUserApproved = true;
            }

            foreach (var row in existing.Values.Where(item => !seen.Contains(item.ProjectRelativePath)))
            {
                row.Exists = false;
                row.LastSeenAtUtc = now;
                row.LearningStatus = "Blocked";
                row.LearningBlockReason = "The tracked file is missing from the current source revision.";
                row.LearningCompletedAtUtc = null;
                row.LearningUpdatedAtUtc = now;
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Synchronizing tracked project-file structure failed; file content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Performs enumerate repository files as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="root">Root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="searchPattern">Search pattern value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The collection produced by the operation.</returns>
    private IReadOnlyList<string> EnumerateRepositoryFiles(string root, string searchPattern = "*")
    {
        try
        {
            var results = new List<string>();
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                var directory = pending.Pop();
                IReadOnlyList<string> childDirectories;
                IReadOnlyList<string> files;
                try
                {
                    childDirectories = Directory.EnumerateDirectories(directory)
                        .Where(path => !ExcludedDirectoryNames.Contains(Path.GetFileName(path)))
                        .ToArray();
                    files = Directory.EnumerateFiles(directory, searchPattern, SearchOption.TopDirectoryOnly).ToArray();
                }
                catch (UnauthorizedAccessException exception)
                {
                    logger.LogWarning(exception, "Skipping an inaccessible source repository directory while synchronizing project structure; path omitted from logs.");
                    continue;
                }

                results.AddRange(files);
                foreach (var child in childDirectories)
                    pending.Push(child);
            }

            return results;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Enumerating source repository files failed; source paths were omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Builds structure entry as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="root">Root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="path">Path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The object produced by the operation.</returns>
    private object BuildStructureEntry(string root, string path)
    {
        try
        {
            var info = new FileInfo(path);
            return new
            {
                Path = NormalizeRelativePath(Path.GetRelativePath(root, path)),
                SizeBytes = info.Length,
                LastWriteTimeUtc = info.LastWriteTimeUtc
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Building one source project structure entry failed; source paths were omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Builds expected structure regex as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="source">Source value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string BuildExpectedStructureRegex(RepositoryInspection source)
    {
        try
        {
            var expressions = new List<string> { @"(^|/)src(/|$)" };
            if (!string.IsNullOrWhiteSpace(source.SolutionPath))
                expressions.Add(@"(^|/)[^/]+\.slnx?$" );
            return $"(?is)({string.Join('|', expressions)})";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Building the source-backed project structure regex failed.");
            throw;
        }
    }

    /// <summary>
    /// Determines whether same project identity as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="databaseName">Database name value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="sourceName">Source name value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsSameProjectIdentity(string databaseName, string sourceName)
    {
        try
        {
            if (string.Equals(databaseName?.Trim(), sourceName, StringComparison.OrdinalIgnoreCase))
                return true;
            if (string.Equals(sourceName, "LocalGPT", StringComparison.OrdinalIgnoreCase))
                return databaseName?.StartsWith("LocalGPT ", StringComparison.OrdinalIgnoreCase) == true || string.Equals(databaseName, "LocalGPT Core", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(sourceName, "PublisherStudio", StringComparison.OrdinalIgnoreCase))
                return databaseName?.Contains("PublisherStudio", StringComparison.OrdinalIgnoreCase) == true || databaseName?.Contains("BlazorPublisher", StringComparison.OrdinalIgnoreCase) == true;
            return false;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Comparing source-backed project identities failed.");
            throw;
        }
    }

    /// <summary>
    /// Normalizes relative path as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="value">Value value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string NormalizeRelativePath(string value)
    {
        try
        {
            return value.Replace('\\', '/').TrimStart('/');
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Normalizing one project-relative path failed; path content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Creates stable file key as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="projectId">Identifier of the project to use for this operation.</param>
    /// <param name="relativePath">Relative path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string CreateStableFileKey(Guid projectId, string relativePath)
    {
        try
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{projectId:N}|{relativePath.ToLowerInvariant()}"));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Creating one stable project-file key failed; path content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Computes file hash as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="path">Path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private async Task<string> ComputeFileHashAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 64, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using var configuredStreamAsyncDisposal = stream.ConfigureAwait(false);
            var hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Computing one learned source-file hash was cancelled.");
            else
                logger.LogError(exception, "Computing one learned source-file hash failed; path content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Computes repository snapshot hash as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="root">Root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="files">String dependency used by the learning project workspace sync workflow to provide the corresponding application capability.</param>
    /// <param name="cancellationToken">Cancellation token that allows the caller to stop the asynchronous operation.</param>
    /// <returns>The string produced by the operation.</returns>
    private async Task<string> ComputeRepositorySnapshotHashAsync(string root, IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        try
        {
            using var incremental = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (var path in files.OrderBy(path => NormalizeRelativePath(Path.GetRelativePath(root, path)), StringComparer.OrdinalIgnoreCase))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = NormalizeRelativePath(Path.GetRelativePath(root, path));
                var pathBytes = Encoding.UTF8.GetBytes(relative + "\n");
                incremental.AppendData(pathBytes);
                var fileHash = await ComputeFileHashAsync(path, cancellationToken).ConfigureAwait(false);
                incremental.AppendData(Encoding.ASCII.GetBytes(fileHash));
            }
            return Convert.ToHexString(incremental.GetHashAndReset()).ToLowerInvariant();
        }
        catch (Exception exception)
        {
            if (exception is OperationCanceledException)
                logger.LogDebug(exception, "Computing the learned repository snapshot hash was cancelled.");
            else
                logger.LogError(exception, "Computing the learned repository snapshot hash failed; source paths were omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Resolves owning project file as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="repositoryRoot">Repository root value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="path">Path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string ResolveOwningProjectFile(string repositoryRoot, string path)
    {
        try
        {
            var current = new DirectoryInfo(Path.GetDirectoryName(path) ?? repositoryRoot);
            var root = platform.NormalizeAbsolutePath(repositoryRoot);
            while (current is not null && platform.IsSameOrDescendantPath(root, current.FullName))
            {
                var project = current.EnumerateFiles("*.csproj", SearchOption.TopDirectoryOnly).OrderBy(file => file.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (project is not null)
                    return project.FullName;
                current = current.Parent;
            }
            return string.Empty;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Resolving the owning project file failed; source paths were omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Performs guess content type as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="path">Path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string GuessContentType(string path)
    {
        try
        {
            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".json" => "application/json",
                ".xml" or ".csproj" or ".props" or ".targets" => "application/xml",
                ".html" or ".htm" => "text/html",
                ".css" => "text/css",
                ".js" or ".mjs" => "text/javascript",
                ".md" or ".txt" or ".cs" or ".razor" or ".ps1" or ".sh" or ".yml" or ".yaml" => "text/plain",
                _ => "application/octet-stream"
            };
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Determining tracked-file content type failed; path content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Determines whether likely text file as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="path">Path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>A value indicating whether the requested condition or operation succeeded.</returns>
    private bool IsLikelyTextFile(string path)
    {
        try
        {
            return GuessContentType(path) != "application/octet-stream";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Determining whether one tracked file is text failed; path content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Performs guess file role as part of the learning project workspace sync service workflow, applying the service's runtime policy, state management, and diagnostics as required.
    /// </summary>
    /// <param name="relativePath">Relative path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <returns>The string produced by the operation.</returns>
    private string GuessFileRole(string relativePath)
    {
        try
        {
            if (relativePath.StartsWith("docs/", StringComparison.OrdinalIgnoreCase) || relativePath.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return "Documentation";
            if (relativePath.Contains("/tests/", StringComparison.OrdinalIgnoreCase) || relativePath.StartsWith("tests/", StringComparison.OrdinalIgnoreCase)) return "Test";
            if (relativePath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) || relativePath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || relativePath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) || relativePath.EndsWith("global.json", StringComparison.OrdinalIgnoreCase)) return "ProjectMetadata";
            if (relativePath.StartsWith("build/", StringComparison.OrdinalIgnoreCase) || relativePath.StartsWith(".github/", StringComparison.OrdinalIgnoreCase)) return "BuildAutomation";
            return "Source";
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Determining one tracked-file role failed; path content was omitted from logs.");
            throw;
        }
    }

    /// <summary>
    /// Represents a repository inspection helper type nested within <see cref="LearningProjectWorkspaceSyncService"/>, grouping the state or behavior used only by that containing workflow.
    /// </summary>
    /// <param name="ProjectName">Project name value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="Version">Version value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="SdkVersion">Sdk version value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="TargetFrameworks">String dependency used by the learning project workspace sync workflow to provide the corresponding application capability.</param>
    /// <param name="SolutionPath">Solution path value supplied to the learning project workspace sync operation and used when producing its result.</param>
    /// <param name="ProjectFiles">String dependency used by the learning project workspace sync workflow to provide the corresponding application capability.</param>
    /// <param name="ProjectType">Detected repository/project type used to select the appropriate project and toolchain workflow.</param>
    /// <param name="Toolchains">Detected toolchain identifiers associated with the inspected repository.</param>
    private sealed record RepositoryInspection(
        string ProjectName,
        string Version,
        string SdkVersion,
        IReadOnlyList<string> TargetFrameworks,
        string SolutionPath,
        IReadOnlyList<string> ProjectFiles,
        string ProjectType,
        IReadOnlyList<string> Toolchains);
}
