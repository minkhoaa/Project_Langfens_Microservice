using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace speaking_service.Migrations
{
    public partial class AddPronunciationSummaryProvenance : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReportSchemaVersion",
                table: "pronunciation_diagnostic_summaries",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "VersionsJson",
                table: "pronunciation_diagnostic_summaries",
                type: "jsonb",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn("ReportSchemaVersion", "pronunciation_diagnostic_summaries");
            migrationBuilder.DropColumn("VersionsJson", "pronunciation_diagnostic_summaries");
        }
    }
}
