using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TraitValueSource : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ByAssistant",
                table: "ProspectTraitValues",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "ProspectTraitValues",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            // What assistants marked before: their signature is "{key} (AI assistant)"
            migrationBuilder.Sql("""UPDATE "ProspectTraitValues" SET "ByAssistant" = TRUE WHERE "UpdatedByName" LIKE '% (AI assistant)'""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ByAssistant",
                table: "ProspectTraitValues");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "ProspectTraitValues");
        }
    }
}
