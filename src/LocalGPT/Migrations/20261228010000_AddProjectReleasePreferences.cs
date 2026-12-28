using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

/// <summary>Starts every existing project in local-only mode without changing Git recommendations.</summary>
[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261228010000_AddProjectReleasePreferences")]
public sealed class AddProjectReleasePreferences : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>("PlanRemoteGitSync", "LocalGptProjects", type: "INTEGER", nullable: false, defaultValue: false);
        migrationBuilder.AddColumn<bool>("PlanGitHubReleases", "LocalGptProjects", type: "INTEGER", nullable: false, defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("PlanGitHubReleases", "LocalGptProjects");
        migrationBuilder.DropColumn("PlanRemoteGitSync", "LocalGptProjects");
    }
}
