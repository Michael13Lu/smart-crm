using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class JobAnalysisModels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AnalysisFallbackModel",
                table: "LeadSearchSettings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AnalysisModel",
                table: "LeadSearchSettings",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AnalysisUseFallback",
                table: "LeadSearchSettings",
                type: "boolean",
                nullable: false,
                defaultValue: true); // existing users get the fallback on, as new ones do
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnalysisFallbackModel",
                table: "LeadSearchSettings");

            migrationBuilder.DropColumn(
                name: "AnalysisModel",
                table: "LeadSearchSettings");

            migrationBuilder.DropColumn(
                name: "AnalysisUseFallback",
                table: "LeadSearchSettings");
        }
    }
}
