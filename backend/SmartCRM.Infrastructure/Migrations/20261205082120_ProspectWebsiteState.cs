using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProspectWebsiteState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WebsiteSearchNote",
                table: "Prospects",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WebsiteSearchedAt",
                table: "Prospects",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WebsiteState",
                table: "Prospects",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "Unknown");

            // A business with a site address has a site; for the others nobody has confirmed anything yet.
            migrationBuilder.Sql("""UPDATE "Prospects" SET "WebsiteState" = 'Listed' WHERE "Website" IS NOT NULL AND "Website" <> '';""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WebsiteSearchNote",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "WebsiteSearchedAt",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "WebsiteState",
                table: "Prospects");
        }
    }
}
