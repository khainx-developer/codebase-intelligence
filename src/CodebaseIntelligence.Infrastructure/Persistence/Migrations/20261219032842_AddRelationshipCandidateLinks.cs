using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodebaseIntelligence.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRelationshipCandidateLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CandidateConfidence",
                table: "relationships",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CandidateStatus",
                table: "relationships",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationships_candidate",
                table: "relationships",
                sql: "\"Origin\" <> 'Candidate' OR (\"LinkEvidence\" IS NOT NULL AND \"CandidateConfidence\" IS NOT NULL AND \"CandidateConfidence\" <> 'High' AND \"CandidateStatus\" IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_relationships_candidate",
                table: "relationships");

            migrationBuilder.DropColumn(
                name: "CandidateConfidence",
                table: "relationships");

            migrationBuilder.DropColumn(
                name: "CandidateStatus",
                table: "relationships");
        }
    }
}
