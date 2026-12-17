using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261217010001_AddScheduledReportSources")]
public sealed class AddScheduledReportSources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("ScheduledReportSources", table => new
        {
            Scope = table.Column<string>(nullable: false),
            Folder = table.Column<string>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_ScheduledReportSources", x => x.Scope));
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("ScheduledReportSources");
}
