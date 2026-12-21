using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace dictionary_service.Migrations
{
    /// <inheritdoc />
    public partial class AddDictionaryImportJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "dictionary_import_jobs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FileName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    Status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    TotalRead = table.Column<long>(type: "bigint", nullable: false),
                    ImportedCount = table.Column<long>(type: "bigint", nullable: false),
                    SkippedCount = table.Column<long>(type: "bigint", nullable: false),
                    ErrorMessage = table.Column<string>(type: "text", nullable: true),
                    CreatedByUserId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_dictionary_import_jobs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_import_jobs_StartedAt",
                table: "dictionary_import_jobs",
                column: "StartedAt");

            migrationBuilder.CreateIndex(
                name: "IX_dictionary_import_jobs_Status",
                table: "dictionary_import_jobs",
                column: "Status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dictionary_import_jobs");
        }
    }
}
