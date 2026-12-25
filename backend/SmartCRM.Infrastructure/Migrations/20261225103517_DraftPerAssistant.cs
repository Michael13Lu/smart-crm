using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DraftPerAssistant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProspectDrafts_ProspectId_Channel",
                table: "ProspectDrafts");

            migrationBuilder.CreateIndex(
                name: "IX_ProspectDrafts_ProspectId_Channel_AuthorName",
                table: "ProspectDrafts",
                columns: new[] { "ProspectId", "Channel", "AuthorName" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProspectDrafts_ProspectId_Channel_AuthorName",
                table: "ProspectDrafts");

            migrationBuilder.CreateIndex(
                name: "IX_ProspectDrafts_ProspectId_Channel",
                table: "ProspectDrafts",
                columns: new[] { "ProspectId", "Channel" },
                unique: true);
        }
    }
}
