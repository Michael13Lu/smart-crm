using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class JobAnalysisProviders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AnalysisFallbackProvider",
                table: "LeadSearchSettings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnalysisLanguage",
                table: "LeadSearchSettings",
                type: "character varying(5)",
                maxLength: 5,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnalysisProvider",
                table: "LeadSearchSettings",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnalysisFallbackProvider",
                table: "LeadSearchSettings");

            migrationBuilder.DropColumn(
                name: "AnalysisLanguage",
                table: "LeadSearchSettings");

            migrationBuilder.DropColumn(
                name: "AnalysisProvider",
                table: "LeadSearchSettings");
        }
    }
}
