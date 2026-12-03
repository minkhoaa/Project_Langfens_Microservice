using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using speaking_service.Infrastructure.Persistence;

#nullable disable

namespace speaking_service.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(SpeakingDbContext))]
    [Migration("20260608000000_AddImageUrlToSpeakingExam")]
    public partial class AddImageUrlToSpeakingExam : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // This migration was previously undiscoverable; preserve columns created manually on older databases.
            migrationBuilder.Sql("""
                ALTER TABLE speaking_exams
                ADD COLUMN IF NOT EXISTS "ImageUrl" text NOT NULL DEFAULT '';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImageUrl",
                table: "speaking_exams");
        }
    }
}
