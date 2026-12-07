using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class JobLeadLetter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Letter",
                table: "JobLeads",
                type: "character varying(10000)",
                maxLength: 10000,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LetterAt",
                table: "JobLeads",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Letter",
                table: "JobLeads");

            migrationBuilder.DropColumn(
                name: "LetterAt",
                table: "JobLeads");
        }
    }
}
