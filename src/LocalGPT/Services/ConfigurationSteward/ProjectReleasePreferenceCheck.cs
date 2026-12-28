using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using LocalGPT.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace LocalGPT.Services.ConfigurationSteward;

/// <summary>On explicit request, offers planning choices for only the active Council project.</summary>
/// <param name="factory">Reads persisted preferences without tracking the row.</param>
/// <param name="context">Supplies the trusted execution binding independently of model parameters.</param>
/// <param name="logger">Reports failure categories without project content.</param>
public sealed class ProjectReleasePreferenceCheck(IDbContextFactory<LocalGptMemoryDbContext> factory,
    IAmbientLocalGptContext context, ILogger<ProjectReleasePreferenceCheck> logger) : IConfigurationHealthCheck
{
    /// <summary>Explicit diagnosis category. Local-only work is healthy and needs no unsolicited repair.</summary>
    internal const string Scope = "project-release";

    /// <inheritdoc />
    public string Category => Scope;

    /// <inheritdoc />
    public string CheckKey => Scope;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ConfigurationFinding>> InspectAsync(ConfigurationStewardPolicy policy, CancellationToken cancellationToken = default)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (context.Current.ExecutionIdentity?.ProjectId is not Guid id || id == Guid.Empty) return [];
            var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using var disposal = db.ConfigureAwait(false);
            var project = await db.LocalGptProjects.AsNoTracking().SingleOrDefaultAsync(
                p => p.Id == id && !p.IsArchived, cancellationToken).ConfigureAwait(false);
            if (project is null) return [];

            var expected = $"{project.UpdatedAtUtc.Ticks}:{project.PlanRemoteGitSync}:{project.PlanGitHubReleases}";
            var finding = new ConfigurationFinding
            {
                Key = $"{Scope}:{id:D}", CheckKey = Scope, Category = Category,
                Title = $"Review release planning for project {id:D}",
                Summary = $"Remote Git sync planning = {project.PlanRemoteGitSync}. GitHub release planning = {project.PlanGitHubReleases}.",
                VerificationNote = "This changes suggestions only. No Git, network, signing or upload operation is authorized.",
                Evidence = [new() { Source = "LocalGptProjects", ObservedValue = id.ToString("D"), Reference = "Local only by default", Note = $"Stored at {project.UpdatedAtUtc:u}." }],
                RecommendedOptionKey = "keep",
                Options = [new() { Key = "keep", Label = "Keep current preferences", Description = "Leave this project unchanged." }]
            };
            foreach (var (sync, publish, key, label) in new[]
            {
                (false, false, "local", "Local only"),
                (true, false, "sync", "Plan remote Git sync only"),
                (false, true, "releases", "Plan GitHub releases only"),
                (true, true, "both", "Plan both Git sync and GitHub releases")
            })
            {
                if (project.PlanRemoteGitSync == sync && project.PlanGitHubReleases == publish) continue;
                finding.Options.Add(new ConfigurationRepairOption
                {
                    Key = key, Label = label, Description = "Change the plan for this project and its revisions.",
                    Changes = [new() { TargetKind = ConfigurationRepairChange.ProjectReleaseKind, TargetKey = id.ToString("D"),
                        ExpectedCurrentValue = expected, NewValue = key }]
                });
            }
            return [finding];
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            logger.LogError("Project release preference diagnosis failed ({FailureType}).", exception.GetType().Name);
            throw;
        }
    }
}
