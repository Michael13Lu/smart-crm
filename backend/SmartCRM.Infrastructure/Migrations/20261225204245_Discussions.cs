using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Discussions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Discussions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Place = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Priority = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Summary = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SummaryBy = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    SummaryAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastMessageAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UserReadAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Discussions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Discussions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DiscussionMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    DiscussionId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenId = table.Column<Guid>(type: "uuid", nullable: true),
                    ByUser = table.Column<bool>(type: "boolean", nullable: false),
                    AuthorName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Text = table.Column<string>(type: "character varying(5000)", maxLength: 5000, nullable: false),
                    Conclusion = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscussionMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DiscussionMessages_AccessTokens_TokenId",
                        column: x => x.TokenId,
                        principalTable: "AccessTokens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DiscussionMessages_Discussions_DiscussionId",
                        column: x => x.DiscussionId,
                        principalTable: "Discussions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "DiscussionReads",
                columns: table => new
                {
                    DiscussionId = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReadAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscussionReads", x => new { x.DiscussionId, x.TokenId });
                    table.ForeignKey(
                        name: "FK_DiscussionReads_AccessTokens_TokenId",
                        column: x => x.TokenId,
                        principalTable: "AccessTokens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DiscussionReads_Discussions_DiscussionId",
                        column: x => x.DiscussionId,
                        principalTable: "Discussions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DiscussionMessages_DiscussionId_CreatedAt",
                table: "DiscussionMessages",
                columns: new[] { "DiscussionId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscussionMessages_TokenId",
                table: "DiscussionMessages",
                column: "TokenId");

            migrationBuilder.CreateIndex(
                name: "IX_DiscussionReads_TokenId",
                table: "DiscussionReads",
                column: "TokenId");

            migrationBuilder.CreateIndex(
                name: "IX_Discussions_UserId_LastMessageAt",
                table: "Discussions",
                columns: new[] { "UserId", "LastMessageAt" });

            // The requests for the developer become discussions: the request is the first message, the answer the conclusion
            migrationBuilder.Sql("""
                INSERT INTO "Discussions" ("Id", "UserId", "Title", "Place", "Priority", "Status", "Summary", "SummaryBy", "SummaryAt", "Confirmed", "CreatedAt", "LastMessageAt")
                SELECT "Id", "UserId", "Title", "Place", "Priority",
                       CASE "Status" WHEN 'New' THEN 'Open' WHEN 'Accepted' THEN 'Decided' ELSE "Status" END,
                       "Answer", CASE WHEN "Answer" IS NOT NULL THEN 'Developer' END, CASE WHEN "Answer" IS NOT NULL THEN "AnsweredAt" END,
                       FALSE, "CreatedAt", COALESCE("AnsweredAt", "CreatedAt")
                FROM "DevRequests";

                INSERT INTO "DiscussionMessages" ("Id", "DiscussionId", "TokenId", "ByUser", "AuthorName", "Text", "CreatedAt")
                SELECT gen_random_uuid(), "Id", "TokenId", FALSE, "AuthorName", "What" || E'\n\nWhy: ' || "Why", "CreatedAt"
                FROM "DevRequests";

                INSERT INTO "DiscussionMessages" ("Id", "DiscussionId", "TokenId", "ByUser", "AuthorName", "Text", "Conclusion", "CreatedAt")
                SELECT gen_random_uuid(), "Id", NULL, FALSE, 'Developer', COALESCE("Answer", 'Status: decided.'),
                       CASE "Status" WHEN 'Accepted' THEN 'Decided' ELSE "Status" END, "AnsweredAt"
                FROM "DevRequests" WHERE "AnsweredAt" IS NOT NULL;
                """);

            migrationBuilder.DropTable(
                name: "DevRequests");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DiscussionMessages");

            migrationBuilder.DropTable(
                name: "DiscussionReads");

            migrationBuilder.DropTable(
                name: "Discussions");

            migrationBuilder.CreateTable(
                name: "DevRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TokenId = table.Column<Guid>(type: "uuid", nullable: true),
                    Answer = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AnsweredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    AuthorName = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Place = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    Priority = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Status = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Title = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    What = table.Column<string>(type: "character varying(3000)", maxLength: 3000, nullable: false),
                    Why = table.Column<string>(type: "character varying(1500)", maxLength: 1500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DevRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DevRequests_AccessTokens_TokenId",
                        column: x => x.TokenId,
                        principalTable: "AccessTokens",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DevRequests_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DevRequests_TokenId",
                table: "DevRequests",
                column: "TokenId");

            migrationBuilder.CreateIndex(
                name: "IX_DevRequests_UserId_CreatedAt",
                table: "DevRequests",
                columns: new[] { "UserId", "CreatedAt" });
        }
    }
}
