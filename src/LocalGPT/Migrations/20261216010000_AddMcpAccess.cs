using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261216010000_AddMcpAccess")]
public sealed class AddMcpAccess : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("McpAccessJson", "CouncilTeamConfigurations", type: "TEXT",
            nullable: false, defaultValue: "{}");
        migrationBuilder.AddColumn<string>("McpScopeJson", "DeferredDxAiInvocations", type: "TEXT", nullable: true);
        migrationBuilder.CreateTable("ChatMcpAccessRules", table => new
        {
            ConversationId = table.Column<Guid>(nullable: false),
            TeamKey = table.Column<string>(nullable: false),
            SelectionJson = table.Column<string>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_ChatMcpAccessRules", x => new { x.ConversationId, x.TeamKey }));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("ChatMcpAccessRules");
        migrationBuilder.DropColumn("McpScopeJson", "DeferredDxAiInvocations");
        migrationBuilder.DropColumn("McpAccessJson", "CouncilTeamConfigurations");
    }
}
