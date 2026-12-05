using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProspectOutreachLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DoNotContact",
                table: "Prospects",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "DoNotContactAt",
                table: "Prospects",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DoNotContactReason",
                table: "Prospects",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Rating",
                table: "Prospects",
                type: "numeric(2,1)",
                precision: 2,
                scale: 1,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReviewCount",
                table: "Prospects",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScoreNeed",
                table: "Prospects",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScoreReach",
                table: "Prospects",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScoreValue",
                table: "Prospects",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "TypicalValue",
                table: "ProspectGroups",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProspectContacts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProspectId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Outcome = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Text = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Automatic = table.Column<bool>(type: "boolean", nullable: false),
                    MeetingId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedById = table.Column<string>(type: "text", nullable: true),
                    CreatedByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EditedByName = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: true),
                    EditedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProspectContacts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProspectContacts_Prospects_ProspectId",
                        column: x => x.ProspectId,
                        principalTable: "Prospects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProspectMeetings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProspectId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    StartsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FirstStartsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RescheduleCount = table.Column<int>(type: "integer", nullable: false),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    Location = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Participants = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Language = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    Goal = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Facts = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Assumptions = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Intro = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Questions = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Offers = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Summary = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Agreements = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    OpenQuestions = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Impressions = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    NextStep = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    NextStepAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextStepTaskId = table.Column<Guid>(type: "uuid", nullable: true),
                    HeldAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedById = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProspectMeetings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProspectMeetings_Prospects_ProspectId",
                        column: x => x.ProspectId,
                        principalTable: "Prospects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ServiceOffers",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Description = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PriceFrom = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    PriceTo = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Days = table.Column<int>(type: "integer", nullable: true),
                    Solves = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceOffers", x => x.Id);
                });

            migrationBuilder.UpdateData(
                table: "ProspectGroups",
                keyColumn: "Id",
                keyValue: new Guid("6f1c2a10-0000-4000-8000-000000000001"),
                column: "TypicalValue",
                value: 80);

            migrationBuilder.UpdateData(
                table: "ProspectGroups",
                keyColumn: "Id",
                keyValue: new Guid("6f1c2a10-0000-4000-8000-000000000002"),
                column: "TypicalValue",
                value: 50);

            migrationBuilder.UpdateData(
                table: "ProspectGroups",
                keyColumn: "Id",
                keyValue: new Guid("6f1c2a10-0000-4000-8000-000000000003"),
                column: "TypicalValue",
                value: 70);

            migrationBuilder.UpdateData(
                table: "ProspectGroups",
                keyColumn: "Id",
                keyValue: new Guid("6f1c2a10-0000-4000-8000-000000000004"),
                column: "TypicalValue",
                value: 60);

            migrationBuilder.InsertData(
                table: "ServiceOffers",
                columns: new[] { "Id", "CreatedAt", "Currency", "Days", "Description", "IsActive", "Name", "PriceFrom", "PriceTo", "Solves", "SortOrder" },
                values: new object[,]
                {
                    { new Guid("7a2b3c40-0000-4000-8000-000000000001"), new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "ILS", 7, "A fast mobile page: services, prices, photos, map, WhatsApp and call buttons, linked from the Google profile.", true, "One-page website", null, null, "NoWebsite,Unreachable", 1 },
                    { new Guid("7a2b3c40-0000-4000-8000-000000000002"), new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "ILS", 10, "Clients book a free slot themselves; automatic WhatsApp/SMS reminders cut no-shows and phone calls.", true, "Online booking with reminders", null, null, "NoBooking", 2 },
                    { new Guid("7a2b3c40-0000-4000-8000-000000000003"), new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "ILS", 2, "A WhatsApp button and a short form on the existing site, so visitors can reach the business in one tap.", true, "WhatsApp button and contact form", null, null, "NoWhatsApp,NoContactForm", 3 },
                    { new Guid("7a2b3c40-0000-4000-8000-000000000004"), new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), "ILS", 14, "The old site rebuilt for phones, with HTTPS and up-to-date content, keeping what already works.", true, "Website refresh", null, null, "NotMobile,Outdated,NoHttps", 4 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProspectContacts_ProspectId_OccurredAt",
                table: "ProspectContacts",
                columns: new[] { "ProspectId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ProspectMeetings_ProspectId",
                table: "ProspectMeetings",
                column: "ProspectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProspectMeetings_State_StartsAt",
                table: "ProspectMeetings",
                columns: new[] { "State", "StartsAt" });

            // Businesses contacted before the log existed: one entry that says so, so their history does not start empty.
            migrationBuilder.Sql("""
                INSERT INTO "ProspectContacts" ("Id", "ProspectId", "Kind", "Outcome", "OccurredAt", "Text", "Automatic", "CreatedByName", "CreatedAt")
                SELECT gen_random_uuid(), "Id", 'Message', 'None', COALESCE("LastContactAt", "UpdatedAt"),
                       'Contacted ' || "ContactCount" || CASE WHEN "ContactCount" = 1 THEN ' time' ELSE ' times' END || ' before the log was kept',
                       TRUE, '', now()
                FROM "Prospects" WHERE "ContactCount" > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProspectContacts");

            migrationBuilder.DropTable(
                name: "ProspectMeetings");

            migrationBuilder.DropTable(
                name: "ServiceOffers");

            migrationBuilder.DropColumn(
                name: "DoNotContact",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "DoNotContactAt",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "DoNotContactReason",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "Rating",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "ReviewCount",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "ScoreNeed",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "ScoreReach",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "ScoreValue",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "TypicalValue",
                table: "ProspectGroups");
        }
    }
}
