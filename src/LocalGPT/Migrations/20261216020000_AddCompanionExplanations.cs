using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261216020000_AddCompanionExplanations")]
public sealed class AddCompanionExplanations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("CompanionExplanations", table => new
        {
            Component = table.Column<string>(nullable: false),
            Reaction = table.Column<string>(nullable: false),
            Title = table.Column<string>(nullable: false),
            Message = table.Column<string>(nullable: false),
            Guide = table.Column<string>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_CompanionExplanations", x => new { x.Component, x.Reaction }));
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("CompanionExplanations");
}
