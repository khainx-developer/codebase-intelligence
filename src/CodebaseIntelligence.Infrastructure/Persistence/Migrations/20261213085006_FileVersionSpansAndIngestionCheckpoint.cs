using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodebaseIntelligence.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FileVersionSpansAndIngestionCheckpoint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ingestion_jobs_RepositoryId",
                table: "ingestion_jobs");

            migrationBuilder.DropIndex(
                name: "IX_files_RepositoryId_Path",
                table: "files");

            migrationBuilder.AddColumn<string>(
                name: "Checkpoint",
                table: "ingestion_jobs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "NextAttemptAt",
                table: "ingestion_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Phase",
                table: "ingestion_jobs",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                table: "ingestion_jobs",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.Sql("""UPDATE ingestion_jobs SET "UpdatedAt" = "CreatedAt";""");

            migrationBuilder.CreateIndex(
                name: "UX_ingestion_jobs_RepositoryId_active",
                table: "ingestion_jobs",
                column: "RepositoryId",
                unique: true,
                filter: "\"Status\" IN ('Queued','Running')");

            migrationBuilder.CreateIndex(
                name: "IX_files_RepositoryId_Path_history",
                table: "files",
                columns: new[] { "RepositoryId", "Path" });

            migrationBuilder.CreateIndex(
                name: "UX_files_RepositoryId_Path_current",
                table: "files",
                columns: new[] { "RepositoryId", "Path" },
                unique: true,
                filter: "\"ValidToVersion\" IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_ingestion_jobs_RepositoryId_active",
                table: "ingestion_jobs");

            migrationBuilder.DropIndex(
                name: "IX_files_RepositoryId_Path_history",
                table: "files");

            migrationBuilder.DropIndex(
                name: "UX_files_RepositoryId_Path_current",
                table: "files");

            migrationBuilder.DropColumn(
                name: "Checkpoint",
                table: "ingestion_jobs");

            migrationBuilder.DropColumn(
                name: "NextAttemptAt",
                table: "ingestion_jobs");

            migrationBuilder.DropColumn(
                name: "Phase",
                table: "ingestion_jobs");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                table: "ingestion_jobs");

            migrationBuilder.CreateIndex(
                name: "IX_ingestion_jobs_RepositoryId",
                table: "ingestion_jobs",
                column: "RepositoryId");

            migrationBuilder.CreateIndex(
                name: "IX_files_RepositoryId_Path",
                table: "files",
                columns: new[] { "RepositoryId", "Path" },
                unique: true);
        }
    }
}
