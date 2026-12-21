using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace speaking_service.Migrations
{
    /// <inheritdoc />
    public partial class LinkSpeakingSubmissionToPronunciation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PronunciationAnalysisId",
                table: "speaking_submissions",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PronunciationAnalysisId",
                table: "speaking_submissions");
        }
    }
}
