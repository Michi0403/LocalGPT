using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261206110000_AddNutsNeuralRecords")]
public sealed class AddNutsNeuralRecords : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("NutsNeuralRecords", columns: t => new
        {
            Sequence = t.Column<long>("INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
            Key = t.Column<string>("TEXT", nullable: false), Scope = t.Column<string>("TEXT", nullable: false),
            Kind = t.Column<string>("TEXT", nullable: false), Payload = t.Column<string>("TEXT", nullable: false)
        }, constraints: t => t.PrimaryKey("PK_NutsNeuralRecords", x => x.Sequence));
        migrationBuilder.CreateIndex("IX_NutsNeuralRecords_Key", "NutsNeuralRecords", "Key", unique: true);
        migrationBuilder.CreateIndex("IX_NutsNeuralRecords_Scope_Kind_Sequence", "NutsNeuralRecords", new[] { "Scope", "Kind", "Sequence" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("NutsNeuralRecords");
}
