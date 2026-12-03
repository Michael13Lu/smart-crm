using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PaymentAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Amount",
                table: "ProjectLogEntries",
                type: "numeric(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            // Payments recorded before this change kept the amount only in the text
            // ("Payment received: 200 USD"): copy it into the new column.
            migrationBuilder.Sql("""
                UPDATE "ProjectLogEntries"
                SET "Amount" = CAST(REPLACE(substring("Summary" from ': ([0-9]+(?:[.,][0-9]+)?) '), ',', '.') AS numeric(12,2))
                WHERE "Type" = 'Payment' AND "Amount" IS NULL
                  AND substring("Summary" from ': ([0-9]+(?:[.,][0-9]+)?) ') IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Amount",
                table: "ProjectLogEntries");
        }
    }
}
