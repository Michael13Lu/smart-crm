using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GooglePlaces : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PlaceId",
                table: "Prospects",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PlaceLinkedAt",
                table: "Prospects",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlacesUsage",
                columns: table => new
                {
                    Day = table.Column<DateOnly>(type: "date", nullable: false),
                    Requests = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlacesUsage", x => x.Day);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Prospects_PlaceId",
                table: "Prospects",
                column: "PlaceId",
                unique: true,
                filter: "\"PlaceId\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlacesUsage");

            migrationBuilder.DropIndex(
                name: "IX_Prospects_PlaceId",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "PlaceId",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "PlaceLinkedAt",
                table: "Prospects");
        }
    }
}
