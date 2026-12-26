using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PriceList : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Approved",
                table: "ServiceOffers",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "ServiceOffers",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Extras",
                table: "ServiceOffers",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FirstPrice",
                table: "ServiceOffers",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HourlyRate",
                table: "ServiceOffers",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HoursFrom",
                table: "ServiceOffers",
                type: "numeric(6,1)",
                precision: 6,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "HoursTo",
                table: "ServiceOffers",
                type: "numeric(6,1)",
                precision: 6,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyFrom",
                table: "ServiceOffers",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyTo",
                table: "ServiceOffers",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Terms",
                table: "ServiceOffers",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PriceChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OfferId = table.Column<Guid>(type: "uuid", nullable: false),
                    OfferName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    AuthorName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ByUser = table.Column<bool>(type: "boolean", nullable: false),
                    Field = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    OldValue = table.Column<string>(type: "text", nullable: true),
                    NewValue = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PriceChanges", x => x.Id);
                });

            migrationBuilder.UpdateData(
                table: "ServiceOffers",
                keyColumn: "Id",
                keyValue: new Guid("7a2b3c40-0000-4000-8000-000000000001"),
                columns: new[] { "Approved", "Category", "Extras", "FirstPrice", "HourlyRate", "HoursFrom", "HoursTo", "MonthlyFrom", "MonthlyTo", "Terms" },
                values: new object[] { false, null, null, null, null, null, null, null, null, null });

            migrationBuilder.UpdateData(
                table: "ServiceOffers",
                keyColumn: "Id",
                keyValue: new Guid("7a2b3c40-0000-4000-8000-000000000002"),
                columns: new[] { "Approved", "Category", "Extras", "FirstPrice", "HourlyRate", "HoursFrom", "HoursTo", "MonthlyFrom", "MonthlyTo", "Terms" },
                values: new object[] { false, null, null, null, null, null, null, null, null, null });

            migrationBuilder.UpdateData(
                table: "ServiceOffers",
                keyColumn: "Id",
                keyValue: new Guid("7a2b3c40-0000-4000-8000-000000000003"),
                columns: new[] { "Approved", "Category", "Extras", "FirstPrice", "HourlyRate", "HoursFrom", "HoursTo", "MonthlyFrom", "MonthlyTo", "Terms" },
                values: new object[] { false, null, null, null, null, null, null, null, null, null });

            migrationBuilder.UpdateData(
                table: "ServiceOffers",
                keyColumn: "Id",
                keyValue: new Guid("7a2b3c40-0000-4000-8000-000000000004"),
                columns: new[] { "Approved", "Category", "Extras", "FirstPrice", "HourlyRate", "HoursFrom", "HoursTo", "MonthlyFrom", "MonthlyTo", "Terms" },
                values: new object[] { false, null, null, null, null, null, null, null, null, null });

            migrationBuilder.CreateIndex(
                name: "IX_PriceChanges_CreatedAt",
                table: "PriceChanges",
                column: "CreatedAt");

            // Prices typed in before were the user's own: they stay usable in meetings and proposals
            migrationBuilder.Sql("""UPDATE "ServiceOffers" SET "Approved" = TRUE WHERE "PriceFrom" IS NOT NULL OR "PriceTo" IS NOT NULL""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PriceChanges");

            migrationBuilder.DropColumn(
                name: "Approved",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "Extras",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "FirstPrice",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "HourlyRate",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "HoursFrom",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "HoursTo",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "MonthlyFrom",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "MonthlyTo",
                table: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "Terms",
                table: "ServiceOffers");
        }
    }
}
