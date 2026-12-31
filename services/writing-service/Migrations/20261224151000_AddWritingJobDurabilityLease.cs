using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace writing_service.Migrations
{
    /// <inheritdoc />
    public partial class AddWritingJobDurabilityLease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AttemptCount",
                table: "writing_grading_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "LeaseUntilUtc",
                table: "writing_grading_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MaxAttempts",
                table: "writing_grading_jobs",
                type: "integer",
                nullable: false,
                defaultValue: 3);

            migrationBuilder.AddColumn<DateTime>(
                name: "NextRetryAtUtc",
                table: "writing_grading_jobs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RequestId",
                table: "writing_grading_jobs",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "Version",
                table: "writing_grading_jobs",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "GradingJobId",
                table: "writing_submissions",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_writing_submissions_GradingJobId",
                table: "writing_submissions",
                column: "GradingJobId",
                unique: true,
                filter: "\"GradingJobId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_writing_grading_jobs_Status_LeaseUntilUtc_NextRetryAtUtc",
                table: "writing_grading_jobs",
                columns: new[] { "Status", "LeaseUntilUtc", "NextRetryAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_writing_grading_jobs_UserId_RequestId",
                table: "writing_grading_jobs",
                columns: new[] { "UserId", "RequestId" },
                unique: true,
                filter: "\"RequestId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_writing_submissions_GradingJobId",
                table: "writing_submissions");

            migrationBuilder.DropColumn(
                name: "GradingJobId",
                table: "writing_submissions");

            migrationBuilder.DropIndex(
                name: "IX_writing_grading_jobs_Status_LeaseUntilUtc_NextRetryAtUtc",
                table: "writing_grading_jobs");

            migrationBuilder.DropIndex(
                name: "IX_writing_grading_jobs_UserId_RequestId",
                table: "writing_grading_jobs");

            migrationBuilder.DropColumn(
                name: "AttemptCount",
                table: "writing_grading_jobs");

            migrationBuilder.DropColumn(
                name: "LeaseUntilUtc",
                table: "writing_grading_jobs");

            migrationBuilder.DropColumn(
                name: "MaxAttempts",
                table: "writing_grading_jobs");

            migrationBuilder.DropColumn(
                name: "NextRetryAtUtc",
                table: "writing_grading_jobs");

            migrationBuilder.DropColumn(
                name: "RequestId",
                table: "writing_grading_jobs");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "writing_grading_jobs");
        }
    }
}
