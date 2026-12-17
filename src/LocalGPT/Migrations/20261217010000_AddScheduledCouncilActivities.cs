using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261217010000_AddScheduledCouncilActivities")]
public sealed class AddScheduledCouncilActivities : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("ScheduledCouncilActivities", table => new
        {
            Id = table.Column<Guid>(nullable: false),
            SeriesId = table.Column<Guid>(nullable: false),
            Position = table.Column<int>(nullable: false),
            Title = table.Column<string>(nullable: false),
            PlanJson = table.Column<string>(nullable: false),
            DueUtc = table.Column<DateTime>(nullable: false),
            StartedUtc = table.Column<DateTime>(nullable: true),
            EndedUtc = table.Column<DateTime>(nullable: true),
            ReadUtc = table.Column<DateTime>(nullable: true),
            Phase = table.Column<int>(nullable: false),
            ResultJson = table.Column<string>(nullable: false),
            Version = table.Column<Guid>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_ScheduledCouncilActivities", x => x.Id));
        migrationBuilder.CreateIndex("IX_ScheduledCouncilActivities_Phase_DueUtc", "ScheduledCouncilActivities", new[] { "Phase", "DueUtc" });
        migrationBuilder.CreateIndex("IX_ScheduledCouncilActivities_SeriesId_Position", "ScheduledCouncilActivities", new[] { "SeriesId", "Position" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("ScheduledCouncilActivities");
}
