using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CodebaseIntelligence.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AlterGitHubSyncCheckpointForAscendingCursor : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "UpdatedAtCheckpoint",
                table: "github_sync_checkpoints",
                newName: "UpdatedAtCursor");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "UpdatedAtCursor",
                table: "github_sync_checkpoints",
                type: "timestamp with time zone",
                nullable: true,
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone");

            // A value stored under the old newest-first meaning is not a valid ascending cursor; null re-syncs from the start, and upserts make that safe.
            migrationBuilder.Sql("UPDATE github_sync_checkpoints SET \"UpdatedAtCursor\" = NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE github_sync_checkpoints SET \"UpdatedAtCursor\" = TIMESTAMPTZ '0001-01-01 00:00:00+00' WHERE \"UpdatedAtCursor\" IS NULL;");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "UpdatedAtCursor",
                table: "github_sync_checkpoints",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)),
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldNullable: true);

            migrationBuilder.RenameColumn(
                name: "UpdatedAtCursor",
                table: "github_sync_checkpoints",
                newName: "UpdatedAtCheckpoint");
        }
    }
}
