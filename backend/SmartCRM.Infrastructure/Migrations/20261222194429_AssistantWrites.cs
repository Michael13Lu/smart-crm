using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AssistantWrites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The old single right was "may add notes": it carries over as such. Businesses and tasks start off.
            migrationBuilder.RenameColumn(
                name: "CanWrite",
                table: "AccessTokens",
                newName: "CanWriteNotes");

            migrationBuilder.AddColumn<string>(
                name: "Offer",
                table: "Prospects",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Problem",
                table: "Prospects",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "CanWriteBusinesses",
                table: "AccessTokens",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "CanWriteTasks",
                table: "AccessTokens",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AssistantActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    TokenId = table.Column<Guid>(type: "uuid", nullable: true),
                    TokenName = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Tool = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ObjectType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ObjectId = table.Column<Guid>(type: "uuid", nullable: true),
                    ObjectName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Summary = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Result = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistantActions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssistantActions_AccessTokens_TokenId",
                        column: x => x.TokenId,
                        principalTable: "AccessTokens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AssistantActions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AssistantActions_TokenId_Tool_IdempotencyKey",
                table: "AssistantActions",
                columns: new[] { "TokenId", "Tool", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AssistantActions_UserId_CreatedAt",
                table: "AssistantActions",
                columns: new[] { "UserId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AssistantActions");

            migrationBuilder.DropColumn(
                name: "Offer",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "Problem",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "CanWriteBusinesses",
                table: "AccessTokens");

            migrationBuilder.DropColumn(
                name: "CanWriteTasks",
                table: "AccessTokens");

            migrationBuilder.RenameColumn(
                name: "CanWriteNotes",
                table: "AccessTokens",
                newName: "CanWrite");
        }
    }
}
