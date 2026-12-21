using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace speaking_service.Migrations
{
    /// <inheritdoc />
    public partial class AddRoleplayHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "roleplay_sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ExternalSessionId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScenarioSlug = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ScenarioTitle = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    TurnCount = table.Column<int>(type: "integer", nullable: false),
                    AvgContentScore = table.Column<double>(type: "double precision", nullable: true),
                    AvgGrammarScore = table.Column<double>(type: "double precision", nullable: true),
                    AvgLexicalScore = table.Column<double>(type: "double precision", nullable: true),
                    AvgFluencyScore = table.Column<double>(type: "double precision", nullable: true),
                    SummaryJson = table.Column<string>(type: "jsonb", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roleplay_sessions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "roleplay_turns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleplaySessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    TurnIndex = table.Column<int>(type: "integer", nullable: false),
                    Speaker = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Text = table.Column<string>(type: "text", nullable: false),
                    FeedbackJson = table.Column<string>(type: "jsonb", nullable: true),
                    ContentScore = table.Column<double>(type: "double precision", nullable: true),
                    GrammarScore = table.Column<double>(type: "double precision", nullable: true),
                    LexicalScore = table.Column<double>(type: "double precision", nullable: true),
                    FluencyScore = table.Column<double>(type: "double precision", nullable: true),
                    OffTopic = table.Column<bool>(type: "boolean", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_roleplay_turns", x => x.Id);
                    table.ForeignKey(
                        name: "FK_roleplay_turns_roleplay_sessions_RoleplaySessionId",
                        column: x => x.RoleplaySessionId,
                        principalTable: "roleplay_sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_roleplay_sessions_UserId_ExternalSessionId",
                table: "roleplay_sessions",
                columns: new[] { "UserId", "ExternalSessionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_roleplay_sessions_UserId_UpdatedAt",
                table: "roleplay_sessions",
                columns: new[] { "UserId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_roleplay_turns_RoleplaySessionId_TurnIndex",
                table: "roleplay_turns",
                columns: new[] { "RoleplaySessionId", "TurnIndex" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "roleplay_turns");

            migrationBuilder.DropTable(
                name: "roleplay_sessions");
        }
    }
}
