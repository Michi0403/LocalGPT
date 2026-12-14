using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

/// <summary>Keeps model-specific thinking measurements local to each hardware preset.</summary>
[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261214010000_AddHardwareThinkingSettings")]
public sealed class AddHardwareThinkingSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>("ThinkingSettingsJson", "HardwarePerformancePresets", type: "TEXT", nullable: true);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn("ThinkingSettingsJson", "HardwarePerformancePresets");
}
