using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodebaseIntelligence.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddToolCallAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tool_call_audit",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ApiKeyId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToolName = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ArgumentsJson = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    DurationMs = table.Column<int>(type: "integer", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tool_call_audit", x => x.Id);
                    table.ForeignKey(
                        name: "FK_tool_call_audit_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tool_call_audit_ApiKeyId",
                table: "tool_call_audit",
                column: "ApiKeyId");

            migrationBuilder.CreateIndex(
                name: "IX_tool_call_audit_WorkspaceId_OccurredAt",
                table: "tool_call_audit",
                columns: new[] { "WorkspaceId", "OccurredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tool_call_audit");
        }
    }
}
