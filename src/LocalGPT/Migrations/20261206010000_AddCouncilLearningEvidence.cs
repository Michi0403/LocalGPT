using LocalGPT.BusinessObjects.EFCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace LocalGPT.Migrations;

/// <summary>Persists ordinary Council learning receipts and version-bound human triage.</summary>
[DbContext(typeof(LocalGptMemoryDbContext))]
[Migration("20261206010000_AddCouncilLearningEvidence")]
public sealed class AddCouncilLearningEvidence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CouncilLearningEvidence",
            columns: table => new
            {
                Id = table.Column<string>(type: "TEXT", nullable: false),
                CandidateId = table.Column<string>(type: "TEXT", nullable: false),
                RunId = table.Column<Guid>(type: "TEXT", nullable: false),
                ChatRunId = table.Column<Guid>(type: "TEXT", nullable: true),
                ProjectId = table.Column<Guid>(type: "TEXT", nullable: true),
                ProjectRevisionId = table.Column<Guid>(type: "TEXT", nullable: true),
                TeamKey = table.Column<string>(type: "TEXT", nullable: false),
                Role = table.Column<string>(type: "TEXT", nullable: false),
                RouteKey = table.Column<string>(type: "TEXT", nullable: false),
                ModelRevision = table.Column<string>(type: "TEXT", nullable: false),
                Round = table.Column<int>(type: "INTEGER", nullable: false),
                Phase = table.Column<string>(type: "TEXT", nullable: false),
                EvidenceKind = table.Column<string>(type: "TEXT", nullable: false),
                Evaluator = table.Column<string>(type: "TEXT", nullable: false),
                EvaluatorRevision = table.Column<string>(type: "TEXT", nullable: false),
                SourceSha256 = table.Column<string>(type: "TEXT", nullable: false),
                ExecutionConditionsSha256 = table.Column<string>(type: "TEXT", nullable: true),
                PromptSha256 = table.Column<string>(type: "TEXT", nullable: false),
                RelatedRouteKey = table.Column<string>(type: "TEXT", nullable: false),
                RelatedSourceSha256 = table.Column<string>(type: "TEXT", nullable: false),
                Passed = table.Column<bool>(type: "INTEGER", nullable: true),
                ObservedUtc = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_CouncilLearningEvidence", row => row.Id));
        migrationBuilder.CreateIndex("IX_CouncilLearningEvidence_CandidateId", "CouncilLearningEvidence", "CandidateId");
        migrationBuilder.CreateIndex("IX_CouncilLearningEvidence_RunId", "CouncilLearningEvidence", "RunId");
        migrationBuilder.CreateTable(
            name: "CouncilLearningDecisions",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false).Annotation("Sqlite:Autoincrement", true),
                CandidateId = table.Column<string>(type: "TEXT", nullable: false),
                EvidenceVersion = table.Column<string>(type: "TEXT", nullable: false),
                State = table.Column<string>(type: "TEXT", nullable: false),
                DecidedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                RemindUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_CouncilLearningDecisions", row => row.Id));
        migrationBuilder.CreateIndex("IX_CouncilLearningDecisions_CandidateId", "CouncilLearningDecisions", "CandidateId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("CouncilLearningDecisions");
        migrationBuilder.DropTable("CouncilLearningEvidence");
    }
}
