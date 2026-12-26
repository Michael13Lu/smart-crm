using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class VacancyAnalysis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Analysis",
                table: "Vacancies",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Analysis",
                table: "Vacancies");
        }
    }
}
