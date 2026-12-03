using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace exam_service.Migrations
{
    /// <inheritdoc />
    public partial class AddExamImportProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApprovedRevisionSha256",
                table: "exams",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ArtifactSha256",
                table: "exams",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceRunId",
                table: "exams",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_exams_ArtifactSha256",
                table: "exams",
                column: "ArtifactSha256",
                unique: true,
                filter: "\"ArtifactSha256\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_exams_ArtifactSha256",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "ApprovedRevisionSha256",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "ArtifactSha256",
                table: "exams");

            migrationBuilder.DropColumn(
                name: "SourceRunId",
                table: "exams");
        }
    }
}
