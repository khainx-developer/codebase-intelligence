using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace CodebaseIntelligence.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialKnowledgeModel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "workspaces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_workspaces", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "repositories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Location = table.Column<string>(type: "text", nullable: false),
                    DefaultBranch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    LastIndexedCommit = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_repositories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_repositories_workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "files",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Path = table.Column<string>(type: "text", nullable: false),
                    Language = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ContentHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                    CommitSha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ValidFromVersion = table.Column<int>(type: "integer", nullable: false),
                    ValidToVersion = table.Column<int>(type: "integer", nullable: true),
                    SearchVector = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "to_tsvector('simple', regexp_replace(coalesce(\"Path\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"Path\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g'))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_files", x => x.Id);
                    table.ForeignKey(
                        name: "FK_files_repositories_RepositoryId",
                        column: x => x.RepositoryId,
                        principalTable: "repositories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ingestion_jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TargetCommitSha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    BaseCommitSha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    KnowledgeVersionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Error = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ingestion_jobs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ingestion_jobs_repositories_RepositoryId",
                        column: x => x.RepositoryId,
                        principalTable: "repositories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_versions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    CommitSha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_versions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_knowledge_versions_repositories_RepositoryId",
                        column: x => x.RepositoryId,
                        principalTable: "repositories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "relationships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "uuid", nullable: true),
                    SourceKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TargetKind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    TargetId = table.Column<Guid>(type: "uuid", nullable: true),
                    TargetExternalKey = table.Column<string>(type: "text", nullable: true),
                    Origin = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Confidence = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ExtractionMethod = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AnalyzerVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ValidFromVersion = table.Column<int>(type: "integer", nullable: false),
                    ValidToVersion = table.Column<int>(type: "integer", nullable: true),
                    Evidence_CommitSha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Evidence_EndLine = table.Column<int>(type: "integer", nullable: false),
                    Evidence_FileId = table.Column<Guid>(type: "uuid", nullable: true),
                    Evidence_StartLine = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_relationships", x => x.Id);
                    table.CheckConstraint("ck_relationships_target", "(\"TargetId\" IS NOT NULL AND \"TargetKind\" IS NOT NULL) <> (\"TargetExternalKey\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_relationships_repositories_RepositoryId",
                        column: x => x.RepositoryId,
                        principalTable: "repositories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "symbols",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WorkspaceId = table.Column<Guid>(type: "uuid", nullable: false),
                    RepositoryId = table.Column<Guid>(type: "uuid", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "text", nullable: false),
                    QualifiedName = table.Column<string>(type: "text", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Language = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Signature = table.Column<string>(type: "text", nullable: true),
                    Accessibility = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ExtractionMethod = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AnalyzerVersion = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ValidFromVersion = table.Column<int>(type: "integer", nullable: false),
                    ValidToVersion = table.Column<int>(type: "integer", nullable: true),
                    SearchVector = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "to_tsvector('simple', regexp_replace(coalesce(\"Name\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"Name\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(coalesce(\"QualifiedName\", ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce(\"QualifiedName\", ''), '([a-z0-9])([A-Z])', '\\1 \\2', 'g'), '[^A-Za-z0-9]+', ' ', 'g'))", stored: true),
                    Evidence_CommitSha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Evidence_EndLine = table.Column<int>(type: "integer", nullable: false),
                    Evidence_FileId = table.Column<Guid>(type: "uuid", nullable: true),
                    Evidence_StartLine = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_symbols", x => x.Id);
                    table.ForeignKey(
                        name: "FK_symbols_files_FileId",
                        column: x => x.FileId,
                        principalTable: "files",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_symbols_repositories_RepositoryId",
                        column: x => x.RepositoryId,
                        principalTable: "repositories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_files_RepositoryId_Path",
                table: "files",
                columns: new[] { "RepositoryId", "Path" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_files_SearchVector",
                table: "files",
                column: "SearchVector")
                .Annotation("Npgsql:IndexMethod", "GIN");

            migrationBuilder.CreateIndex(
                name: "IX_files_WorkspaceId_RepositoryId_ValidToVersion",
                table: "files",
                columns: new[] { "WorkspaceId", "RepositoryId", "ValidToVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_ingestion_jobs_RepositoryId",
                table: "ingestion_jobs",
                column: "RepositoryId");

            migrationBuilder.CreateIndex(
                name: "IX_ingestion_jobs_WorkspaceId_RepositoryId_Status",
                table: "ingestion_jobs",
                columns: new[] { "WorkspaceId", "RepositoryId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_versions_RepositoryId_Number",
                table: "knowledge_versions",
                columns: new[] { "RepositoryId", "Number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_versions_WorkspaceId_RepositoryId_Status",
                table: "knowledge_versions",
                columns: new[] { "WorkspaceId", "RepositoryId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_relationships_RepositoryId",
                table: "relationships",
                column: "RepositoryId");

            migrationBuilder.CreateIndex(
                name: "IX_relationships_WorkspaceId_RepositoryId",
                table: "relationships",
                columns: new[] { "WorkspaceId", "RepositoryId" });

            migrationBuilder.CreateIndex(
                name: "IX_relationships_WorkspaceId_SourceId_Type",
                table: "relationships",
                columns: new[] { "WorkspaceId", "SourceId", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_relationships_WorkspaceId_TargetExternalKey",
                table: "relationships",
                columns: new[] { "WorkspaceId", "TargetExternalKey" });

            migrationBuilder.CreateIndex(
                name: "IX_relationships_WorkspaceId_TargetId_Type",
                table: "relationships",
                columns: new[] { "WorkspaceId", "TargetId", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_repositories_WorkspaceId_Name",
                table: "repositories",
                columns: new[] { "WorkspaceId", "Name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_symbols_FileId",
                table: "symbols",
                column: "FileId");

            migrationBuilder.CreateIndex(
                name: "IX_symbols_ParentId",
                table: "symbols",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_symbols_RepositoryId",
                table: "symbols",
                column: "RepositoryId");

            migrationBuilder.CreateIndex(
                name: "IX_symbols_SearchVector",
                table: "symbols",
                column: "SearchVector")
                .Annotation("Npgsql:IndexMethod", "GIN");

            migrationBuilder.CreateIndex(
                name: "IX_symbols_WorkspaceId_Name",
                table: "symbols",
                columns: new[] { "WorkspaceId", "Name" });

            migrationBuilder.CreateIndex(
                name: "IX_symbols_WorkspaceId_RepositoryId_QualifiedName",
                table: "symbols",
                columns: new[] { "WorkspaceId", "RepositoryId", "QualifiedName" });

            migrationBuilder.CreateIndex(
                name: "IX_workspaces_Name",
                table: "workspaces",
                column: "Name",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ingestion_jobs");

            migrationBuilder.DropTable(
                name: "knowledge_versions");

            migrationBuilder.DropTable(
                name: "relationships");

            migrationBuilder.DropTable(
                name: "symbols");

            migrationBuilder.DropTable(
                name: "files");

            migrationBuilder.DropTable(
                name: "repositories");

            migrationBuilder.DropTable(
                name: "workspaces");
        }
    }
}
