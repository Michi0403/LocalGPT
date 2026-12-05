using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

/// <summary>Persists the local terminal origin for approved WebAssembly requests.</summary>
[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261205011000_PreserveDeferredWebAssemblyOperator")]
public sealed class PreserveDeferredWebAssemblyOperator : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(name: "LocalWebAssemblyOperator", table: "DeferredDxAiInvocations", type: "INTEGER", nullable: false, defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "LocalWebAssemblyOperator", table: "DeferredDxAiInvocations");
    }
}
