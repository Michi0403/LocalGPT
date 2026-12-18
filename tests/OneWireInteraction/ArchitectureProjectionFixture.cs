using LocalGPT.BusinessObjects;
using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

internal static class ArchitectureProjectionFixture
{
    internal static async Task SeedAsync(IServiceProvider services, string profile)
    {
        var factory = services.GetRequiredService<IDbContextFactory<LocalGptMemoryDbContext>>();
        await using var db = await factory.CreateDbContextAsync();
        var relative = Path.GetRelativePath(profile, db.Database.GetDbConnection().DataSource);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar))
            throw new InvalidOperationException("The projection check requires disposable SQLite storage.");

        var project = new LocalGptProject { Name = "Orchard projection", Purpose = "Synthetic projector check" };
        var other = new LocalGptProject { Name = "Empty projection", Purpose = "Switching projects" };
        var parent = new LocalGptProjectRevision { ProjectId = project.Id, RevisionName = "Seed" };
        var current = new LocalGptProjectRevision
        {
            ProjectId = project.Id, RevisionName = "Bloom", ParentRevisionId = parent.Id, IsCurrent = true
        };
        var harvest = new LocalGptProjectRequirement
        {
            ProjectId = project.Id, RevisionId = current.Id, Name = "Harvest totals"
        };
        var original = new LocalGptProjectRequirement
        {
            ProjectId = project.Id, RevisionId = parent.Id, Name = "First draft"
        };
        db.LocalGptProjects.AddRange(project, other);
        db.LocalGptProjectRevisions.AddRange(parent, current);
        db.LocalGptProjectRequirements.AddRange(harvest, original);
        db.LocalGptProjectRequirementLinks.Add(new()
        {
            RequirementId = harvest.Id, TargetKind = "Service", TargetName = "OrchardCounter"
        });
        db.LocalGptProjectArtifacts.AddRange(
            new LocalGptProjectArtifact
            {
                ProjectId = project.Id, RevisionId = current.Id, RequirementId = harvest.Id,
                ArtifactKind = "Configuration", Name = "Daily total", Value = "Hidden value fixture"
            },
            new LocalGptProjectArtifact
            {
                ProjectId = project.Id, RevisionId = current.Id, RequirementId = harvest.Id,
                Name = "Sensitive sample", Value = "Never projected", IsSensitive = true
            },
            new LocalGptProjectArtifact
            {
                ProjectId = project.Id, RevisionId = parent.Id, RequirementId = harvest.Id,
                Name = "Wrong revision sample"
            });
        await db.SaveChangesAsync();
        Console.WriteLine("Passed disposable projection seed with revision, requirement, capability and artifact controls.");
    }
}
