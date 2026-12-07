using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <summary>
    /// The first mail parser missed PeoplePerHour's tracking links, so its alerts gave no listings.
    /// Forget how far each mailbox was read: the next read looks back again (3 days) with the fixed parser.
    /// Listings already found are not doubled: they are matched by platform and job id.
    /// </summary>
    public partial class RereadJobMailboxes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""UPDATE "JobMailboxes" SET "LastUid" = NULL, "UidValidity" = NULL;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
