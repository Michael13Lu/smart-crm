using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProspectGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.AddColumn<Guid>(
                name: "GroupId",
                table: "Prospects",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProspectGroups",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    NeedsBooking = table.Column<bool>(type: "boolean", nullable: false),
                    OfferHe = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    OfferRu = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    OfferEn = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProspectGroups", x => x.Id);
                });

            migrationBuilder.InsertData(
                table: "ProspectGroups",
                columns: new[] { "Id", "CreatedAt", "IsActive", "Name", "NeedsBooking", "OfferEn", "OfferHe", "OfferRu", "SortOrder" },
                values: new object[,]
                {
                    { new Guid("6f1c2a10-0000-4000-8000-000000000001"), new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), true, "Clinics & dentists", true, "I build simple appointment booking with automatic WhatsApp and SMS reminders, which cuts no-shows and phone calls.", "אני בונה מערכות פשוטות לקביעת תורים עם תזכורות אוטומטיות בוואטסאפ וב-SMS, שמפחיתות ביטולים ושיחות טלפון.", "Я делаю простые системы онлайн-записи с автоматическими напоминаниями в WhatsApp и SMS — меньше отмен и звонков.", 1 },
                    { new Guid("6f1c2a10-0000-4000-8000-000000000002"), new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), true, "Beauty & fitness", true, "I build simple online booking with WhatsApp reminders, plus client and membership tracking.", "אני בונה מערכות פשוטות להזמנת תורים אונליין, עם תזכורות בוואטסאפ וניהול לקוחות ומנויים.", "Я делаю простую онлайн-запись с напоминаниями в WhatsApp, учётом клиентов и абонементов.", 2 },
                    { new Guid("6f1c2a10-0000-4000-8000-000000000003"), new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), true, "Accountants & lawyers", false, "I help offices save time: client and document tracking, Excel and report automation, and an online intake form for new clients.", "אני עוזר למשרדים לחסוך זמן: ניהול לקוחות ומסמכים, אוטומציה של אקסל ודוחות, וטופס קליטה אונליין ללקוחות חדשים.", "Я помогаю офисам экономить время: учёт клиентов и документов, автоматизация Excel и отчётов, онлайн-анкета для новых клиентов.", 3 },
                    { new Guid("6f1c2a10-0000-4000-8000-000000000004"), new DateTime(2026, 12, 5, 0, 0, 0, 0, DateTimeKind.Utc), true, "Garages & workshops", true, "I build simple work-order and repair-status tracking, with an automatic message to the client when the car is ready.", "אני בונה מערכות פשוטות לניהול הזמנות עבודה ומעקב אחרי תיקונים, עם הודעה אוטומטית ללקוח כשהרכב מוכן.", "Я делаю простые системы учёта заказ-нарядов и статусов ремонта с автоматическим сообщением клиенту, когда машина готова.", 4 }
                });

            migrationBuilder.CreateIndex(
                name: "IX_Prospects_GroupId",
                table: "Prospects",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_ProspectGroups_Name",
                table: "ProspectGroups",
                column: "Name",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Prospects_ProspectGroups_GroupId",
                table: "Prospects",
                column: "GroupId",
                principalTable: "ProspectGroups",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Businesses keep their niche: each old niche goes into the matching default group.
            migrationBuilder.Sql("""
                UPDATE "Prospects" SET "GroupId" = CASE "Niche"
                    WHEN 'Clinic' THEN '6f1c2a10-0000-4000-8000-000000000001'::uuid
                    WHEN 'Beauty' THEN '6f1c2a10-0000-4000-8000-000000000002'::uuid
                    WHEN 'Professional' THEN '6f1c2a10-0000-4000-8000-000000000003'::uuid
                    WHEN 'Auto' THEN '6f1c2a10-0000-4000-8000-000000000004'::uuid
                    ELSE NULL END;
                """);

            migrationBuilder.DropColumn(
                name: "Niche",
                table: "Prospects");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Prospects_ProspectGroups_GroupId",
                table: "Prospects");

            migrationBuilder.DropTable(
                name: "ProspectGroups");

            migrationBuilder.DropIndex(
                name: "IX_Prospects_GroupId",
                table: "Prospects");

            migrationBuilder.DropColumn(
                name: "GroupId",
                table: "Prospects");

            migrationBuilder.AddColumn<string>(
                name: "Niche",
                table: "Prospects",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");
        }
    }
}
