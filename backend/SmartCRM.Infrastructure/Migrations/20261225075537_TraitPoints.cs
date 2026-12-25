using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TraitPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "PointsFor",
                table: "TraitIdeas",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'"); // rows that exist already get no answers

            migrationBuilder.AddColumn<int>(
                name: "Weight",
                table: "TraitIdeas",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<List<string>>(
                name: "PointsFor",
                table: "ProspectTraits",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'"); // rows that exist already get no answers

            migrationBuilder.AddColumn<int>(
                name: "Weight",
                table: "ProspectTraits",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PointsNeed",
                table: "Prospects",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScoreByHand",
                table: "Prospects",
                type: "integer",
                nullable: true);

            // Until now every score was set by hand
            migrationBuilder.Sql("UPDATE \"Prospects\" SET \"ScoreByHand\" = \"Score\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PointsFor",
                table: "TraitIdeas");

            migrationBuilder.DropColumn(
                name: "Weight",
                table: "TraitIdeas");

            migrationBuilder.DropColumn(
                name: "PointsFor",
                table: "ProspectTraits");

            migrationBuilder.DropColumn(
                name: "Weight",
                table: "ProspectTraits");

            migrationBuilder.DropColumn(
                name: "PointsNeed",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "ScoreByHand",
                table: "Prospects");
        }
    }
}
