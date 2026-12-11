using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

/// <summary>Persists the interactive workbench origin for exact operator approvals.</summary>
[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261211010000_PreserveDeferredWorkbenchOrigin")]
public sealed class PreserveDeferredWorkbenchOrigin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "LocalWorkbenchOperator", table: "DeferredDxAiInvocations", type: "INTEGER", nullable: false, defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "LocalWorkbenchOperator", table: "DeferredDxAiInvocations");
    }
}
