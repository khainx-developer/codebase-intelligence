using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace CodebaseIntelligence.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ApiKeysAndSymbolSignatureSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_symbols_WorkspaceId_RepositoryId_QualifiedName",
                table: "symbols");

            migrationBuilder.AlterColumn<NpgsqlTsVector>(
                name: "SearchVector",
                table: "symbols",
                type: "tsvector",
                nullable: true,
                computedColumnSql: "setweight(to_tsvector('simple', regexp_replace(coalesce(\"Name\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"Name\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g')), 'A') || setweight(to_tsvector('simple', regexp_replace(coalesce(\"QualifiedName\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"QualifiedName\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g')), 'B') || setweight(to_tsvector('simple', regexp_replace(coalesce(\"Signature\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"Signature\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g')), 'C')",
                stored: true,
                oldClrType: typeof(NpgsqlTsVector),
                oldType: "tsvector",
                oldNullable: true,
                oldComputedColumnSql: "to_tsvector('simple', regexp_replace(coalesce(\"Name\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"Name\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(coalesce(\"QualifiedName\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"QualifiedName\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g'))",
                oldStored: true);

            migrationBuilder.CreateTable(
                name: "api_keys",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Prefix = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    KeyHash = table.Column<byte[]>(type: "bytea", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_api_keys", x => x.Id);
                    table.ForeignKey(
                        name: "FK_api_keys_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_symbols_WorkspaceId_QualifiedName",
                table: "symbols",
                columns: new[] { "WorkspaceId", "QualifiedName" });

            migrationBuilder.CreateIndex(
                name: "IX_api_keys_Prefix",
                table: "api_keys",
                column: "Prefix",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_api_keys_WorkspaceId",
                table: "api_keys",
                column: "WorkspaceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "api_keys");

            migrationBuilder.DropIndex(
                name: "IX_symbols_WorkspaceId_QualifiedName",
                table: "symbols");

            migrationBuilder.AlterColumn<NpgsqlTsVector>(
                name: "SearchVector",
                table: "symbols",
                type: "tsvector",
                nullable: true,
                computedColumnSql: "to_tsvector('simple', regexp_replace(coalesce(\"Name\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"Name\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(coalesce(\"QualifiedName\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"QualifiedName\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g'))",
                stored: true,
                oldClrType: typeof(NpgsqlTsVector),
                oldType: "tsvector",
                oldNullable: true,
                oldComputedColumnSql: "setweight(to_tsvector('simple', regexp_replace(coalesce(\"Name\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"Name\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g')), 'A') || setweight(to_tsvector('simple', regexp_replace(coalesce(\"QualifiedName\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"QualifiedName\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g')), 'B') || setweight(to_tsvector('simple', regexp_replace(coalesce(\"Signature\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"Signature\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g')), 'C')",
                oldStored: true);

            migrationBuilder.CreateIndex(
                name: "IX_symbols_WorkspaceId_RepositoryId_QualifiedName",
                table: "symbols",
                columns: new[] { "WorkspaceId", "RepositoryId", "QualifiedName" });
        }
    }
}
