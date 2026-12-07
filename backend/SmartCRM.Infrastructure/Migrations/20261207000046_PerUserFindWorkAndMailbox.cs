using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PerUserFindWorkAndMailbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_LeadSearchSettings",
                table: "LeadSearchSettings");

            migrationBuilder.DropIndex(
                name: "IX_JobLeads_Source_ExternalId",
                table: "JobLeads");

            migrationBuilder.DropIndex(
                name: "IX_JobLeads_Status_FoundAt",
                table: "JobLeads");

            migrationBuilder.DropColumn(
                name: "Id",
                table: "LeadSearchSettings");

            migrationBuilder.AddColumn<string>(
                name: "OwnerId",
                table: "Projects",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "LeadSearchSettings",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "JobLeads",
                type: "text",
                nullable: false,
                defaultValue: "");

            // Everything found and ordered so far belongs to the owner of the CRM: the oldest active admin
            // (or, with no admin, the oldest active user). Listings and settings nobody can own are dropped
            // (they are remade by the next search); orders are never dropped — the migration stops instead.
            const string owner = """
                (SELECT u."Id" FROM "Users" u
                 LEFT JOIN "AspNetUserRoles" ur ON ur."UserId" = u."Id"
                 LEFT JOIN "AspNetRoles" r ON r."Id" = ur."RoleId" AND r."Name" = 'Admin'
                 WHERE u."IsActive"
                 ORDER BY (r."Id" IS NOT NULL) DESC, u."CreatedAt"
                 LIMIT 1)
                """;
            migrationBuilder.Sql($"""UPDATE "Projects" SET "OwnerId" = COALESCE({owner}, '') WHERE "OwnerId" = '';""");
            migrationBuilder.Sql($"""UPDATE "JobLeads" SET "UserId" = COALESCE({owner}, '') WHERE "UserId" = '';""");
            migrationBuilder.Sql($"""UPDATE "LeadSearchSettings" SET "UserId" = COALESCE({owner}, '') WHERE "UserId" = '';""");
            migrationBuilder.Sql("""DELETE FROM "JobLeads" WHERE "UserId" = '';""");
            migrationBuilder.Sql("""DELETE FROM "LeadSearchSettings" WHERE "UserId" = '';""");

            migrationBuilder.AddPrimaryKey(
                name: "PK_LeadSearchSettings",
                table: "LeadSearchSettings",
                column: "UserId");

            migrationBuilder.CreateTable(
                name: "JobMailboxes",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "text", nullable: false),
                    Address = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    PasswordCipher = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Enabled = table.Column<bool>(type: "boolean", nullable: false),
                    LastUid = table.Column<long>(type: "bigint", nullable: true),
                    UidValidity = table.Column<long>(type: "bigint", nullable: true),
                    LastCheckedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastResult = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    LastError = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobMailboxes", x => x.UserId);
                    table.ForeignKey(
                        name: "FK_JobMailboxes_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Projects_OwnerId_UpdatedAt",
                table: "Projects",
                columns: new[] { "OwnerId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_JobLeads_UserId_Source_ExternalId",
                table: "JobLeads",
                columns: new[] { "UserId", "Source", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobLeads_UserId_Status_FoundAt",
                table: "JobLeads",
                columns: new[] { "UserId", "Status", "FoundAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_JobLeads_Users_UserId",
                table: "JobLeads",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_LeadSearchSettings_Users_UserId",
                table: "LeadSearchSettings",
                column: "UserId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Projects_Users_OwnerId",
                table: "Projects",
                column: "OwnerId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_JobLeads_Users_UserId",
                table: "JobLeads");

            migrationBuilder.DropForeignKey(
                name: "FK_LeadSearchSettings_Users_UserId",
                table: "LeadSearchSettings");

            migrationBuilder.DropForeignKey(
                name: "FK_Projects_Users_OwnerId",
                table: "Projects");

            migrationBuilder.DropTable(
                name: "JobMailboxes");

            migrationBuilder.DropIndex(
                name: "IX_Projects_OwnerId_UpdatedAt",
                table: "Projects");

            migrationBuilder.DropPrimaryKey(
                name: "PK_LeadSearchSettings",
                table: "LeadSearchSettings");

            migrationBuilder.DropIndex(
                name: "IX_JobLeads_UserId_Source_ExternalId",
                table: "JobLeads");

            migrationBuilder.DropIndex(
                name: "IX_JobLeads_UserId_Status_FoundAt",
                table: "JobLeads");

            migrationBuilder.DropColumn(
                name: "OwnerId",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "LeadSearchSettings");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "JobLeads");

            migrationBuilder.AddColumn<int>(
                name: "Id",
                table: "LeadSearchSettings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddPrimaryKey(
                name: "PK_LeadSearchSettings",
                table: "LeadSearchSettings",
                column: "Id");

            migrationBuilder.CreateIndex(
                name: "IX_JobLeads_Source_ExternalId",
                table: "JobLeads",
                columns: new[] { "Source", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobLeads_Status_FoundAt",
                table: "JobLeads",
                columns: new[] { "Status", "FoundAt" });
        }
    }
}
