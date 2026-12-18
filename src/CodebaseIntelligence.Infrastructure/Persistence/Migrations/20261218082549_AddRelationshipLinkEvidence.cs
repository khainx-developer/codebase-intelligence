using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodebaseIntelligence.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRelationshipLinkEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "LinkEvidence",
                table: "relationships",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_relationships_link_evidence",
                table: "relationships",
                sql: "\"Origin\" <> 'SourceLink' OR \"LinkEvidence\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_relationships_link_evidence",
                table: "relationships");

            migrationBuilder.DropColumn(
                name: "LinkEvidence",
                table: "relationships");
        }
    }
}
