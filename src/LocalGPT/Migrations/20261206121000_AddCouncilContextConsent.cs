using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261206121000_AddCouncilContextConsent")]
public sealed class AddCouncilContextConsent : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.AddColumn<string>(
        name: "CouncilContextConsentJson", table: "LocalGptProjectTopicKnowledgeLinks", type: "TEXT", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropColumn(
        name: "CouncilContextConsentJson", table: "LocalGptProjectTopicKnowledgeLinks");
}
