using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

/// <summary>Persists the detached signature and local trust for reviewed .NET plugin packages.</summary>
[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261205010000_AddRuntimePluginPackageTrust")]
public sealed class AddRuntimePluginPackageTrust : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "PackageSignature", table: "RuntimePluginDefinitions", type: "TEXT", maxLength: 1024, nullable: false, defaultValue: "");
        migrationBuilder.AddColumn<string>(name: "PackageTrust", table: "RuntimePluginDefinitions", type: "TEXT", maxLength: 1024, nullable: false, defaultValue: "");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "PackageTrust", table: "RuntimePluginDefinitions");
        migrationBuilder.DropColumn(name: "PackageSignature", table: "RuntimePluginDefinitions");
    }
}
