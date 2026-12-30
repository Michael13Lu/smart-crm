using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GlatJobsLinks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The links came from the user's emails with a code of his in them: only the vacancy's number is needed.
            // Two links of one user to the same vacancy: the key goes to the first, as it is unique.
            migrationBuilder.Sql("""
                WITH links AS (
                    SELECT "Id", "UserId", substring("Facts"->>'url' from '[?&]id=([0-9]+)') AS num, "CreatedAt"
                    FROM "Vacancies" WHERE "Facts"->>'url' ~* '^https?://([a-z0-9-]+[.])*glatjobs[.]co[.]il/Job/JobView[?]([^#]*&)?id=[0-9]+'
                ), numbered AS (
                    SELECT *, row_number() OVER (PARTITION BY "UserId", num ORDER BY "CreatedAt", "Id") AS n FROM links
                )
                UPDATE "Vacancies" v
                SET "Facts" = jsonb_set(v."Facts", '{url}', to_jsonb('https://www.glatjobs.co.il/Job/JobView?id=' || l.num)),
                    "UrlKey" = CASE WHEN l.n = 1 THEN 'glatjobs.co.il/Job/JobView?id=' || l.num END
                FROM numbered l WHERE v."Id" = l."Id" AND l.num IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The code cut out of the links is not kept
        }
    }
}
