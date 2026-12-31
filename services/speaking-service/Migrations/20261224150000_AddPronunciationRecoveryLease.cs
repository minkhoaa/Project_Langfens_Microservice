using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace speaking_service.Migrations
{
    /// <inheritdoc />
    public partial class AddPronunciationRecoveryLease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LeaseExpiresAt",
                table: "pronunciation_analyses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RecoveryCount",
                table: "pronunciation_analyses",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_pronunciation_analyses_Status_LeaseExpiresAt",
                table: "pronunciation_analyses",
                columns: new[] { "Status", "LeaseExpiresAt" });

            // Backfill any pre-migration in-flight "processing" rows so stale-lease recovery can reclaim them safely.
            migrationBuilder.Sql(
                """
                UPDATE pronunciation_analyses
                SET "LeaseExpiresAt" = LEAST("CreatedAt" + INTERVAL '3 minutes', "Deadline")
                WHERE "Status" = 'processing' AND "LeaseExpiresAt" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_pronunciation_analyses_Status_LeaseExpiresAt",
                table: "pronunciation_analyses");

            migrationBuilder.DropColumn(
                name: "LeaseExpiresAt",
                table: "pronunciation_analyses");

            migrationBuilder.DropColumn(
                name: "RecoveryCount",
                table: "pronunciation_analyses");
        }
    }
}
