using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace exam_service.Migrations
{
    /// <inheritdoc />
    public partial class AddEvidenceKcTagMicroBankAndEditorialAuditLogs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OwnerUserId",
                table: "exams",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RemedialBlueprintJson",
                table: "exams",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VisibilityScope",
                table: "exams",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "PUBLIC");

            migrationBuilder.AddColumn<string>(
                name: "EvidenceJson",
                table: "exam_questions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "KcTag",
                table: "exam_questions",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "editorial_audit_logs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExamId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ActorRole = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Action = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetType = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    TargetId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    RevisionSha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DetailsJson = table.Column<string>(type: "jsonb", nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_editorial_audit_logs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_exams_OwnerUserId",
                table: "exams",
                column: "OwnerUserId");

            migrationBuilder.CreateIndex(
                name: "IX_exams_VisibilityScope",
                table: "exams",
                column: "VisibilityScope");

            migrationBuilder.CreateIndex(
                name: "IX_editorial_audit_logs_Action",
                table: "editorial_audit_logs",
                column: "Action");

            migrationBuilder.CreateIndex(
                name: "IX_editorial_audit_logs_CreatedAtUtc",
                table: "editorial_audit_logs",
                column: "CreatedAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_editorial_audit_logs_ExamId",
                table: "editorial_audit_logs",
                column: "ExamId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "editorial_audit_logs");

            migrationBuilder.DropIndex(
                name: "IX_exams_OwnerUserId",
                table: "exams");

            migrationBuilder.DropIndex(
                name: "IX_exams_VisibilityScope",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "OwnerUserId",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "RemedialBlueprintJson",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "VisibilityScope",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "EvidenceJson",
                table: "exam_questions");

            migrationBuilder.DropColumn(
                name: "KcTag",
                table: "exam_questions");
        }
    }
}
