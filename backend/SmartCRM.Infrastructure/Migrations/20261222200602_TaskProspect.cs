using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TaskProspect : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RelatedProspectId",
                table: "Tasks",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tasks_RelatedProspectId",
                table: "Tasks",
                column: "RelatedProspectId");

            migrationBuilder.AddForeignKey(
                name: "FK_Tasks_Prospects_RelatedProspectId",
                table: "Tasks",
                column: "RelatedProspectId",
                principalTable: "Prospects",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            // Next-step tasks made from meetings are about that meeting's business
            migrationBuilder.Sql("""
                UPDATE "Tasks" t SET "RelatedProspectId" = m."ProspectId"
                FROM "ProspectMeetings" m
                WHERE m."NextStepTaskId" = t."Id" AND t."RelatedProspectId" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tasks_Prospects_RelatedProspectId",
                table: "Tasks");

            migrationBuilder.DropIndex(
                name: "IX_Tasks_RelatedProspectId",
                table: "Tasks");

            migrationBuilder.DropColumn(
                name: "RelatedProspectId",
                table: "Tasks");
        }
    }
}
