using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Notes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Notes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    Text = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    Source = table.Column<string>(type: "character varying(15)", maxLength: 15, nullable: false),
                    VoiceFileId = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    VoiceSeconds = table.Column<int>(type: "integer", nullable: true),
                    VoiceState = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    VoiceAttempts = table.Column<int>(type: "integer", nullable: false),
                    VoiceError = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    TelegramChatId = table.Column<long>(type: "bigint", nullable: true),
                    ProspectId = table.Column<Guid>(type: "uuid", nullable: true),
                    Topic = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    IsArchived = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Notes_Prospects_ProspectId",
                        column: x => x.ProspectId,
                        principalTable: "Prospects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_Notes_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Notes_ProspectId",
                table: "Notes",
                column: "ProspectId");

            migrationBuilder.CreateIndex(
                name: "IX_Notes_UserId_IsArchived_CreatedAt",
                table: "Notes",
                columns: new[] { "UserId", "IsArchived", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Notes_UserId_ProspectId",
                table: "Notes",
                columns: new[] { "UserId", "ProspectId" });

            migrationBuilder.CreateIndex(
                name: "IX_Notes_VoiceState",
                table: "Notes",
                column: "VoiceState");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Notes");
        }
    }
}
