using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartCRM.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class ProspectTraits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProspectTraits",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Kind = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    Options = table.Column<List<string>>(type: "text[]", nullable: false),
                    GroupId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProspectId = table.Column<Guid>(type: "uuid", nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProspectTraits", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProspectTraits_ProspectGroups_GroupId",
                        column: x => x.GroupId,
                        principalTable: "ProspectGroups",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProspectTraits_Prospects_ProspectId",
                        column: x => x.ProspectId,
                        principalTable: "Prospects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProspectTraitValues",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProspectId = table.Column<Guid>(type: "uuid", nullable: false),
                    TraitId = table.Column<Guid>(type: "uuid", nullable: false),
                    Value = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    UpdatedByName = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProspectTraitValues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProspectTraitValues_ProspectTraits_TraitId",
                        column: x => x.TraitId,
                        principalTable: "ProspectTraits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProspectTraitValues_Prospects_ProspectId",
                        column: x => x.ProspectId,
                        principalTable: "Prospects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProspectTraits_GroupId",
                table: "ProspectTraits",
                column: "GroupId");

            migrationBuilder.CreateIndex(
                name: "IX_ProspectTraits_ProspectId",
                table: "ProspectTraits",
                column: "ProspectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProspectTraitValues_ProspectId_TraitId",
                table: "ProspectTraitValues",
                columns: new[] { "ProspectId", "TraitId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProspectTraitValues_TraitId",
                table: "ProspectTraitValues",
                column: "TraitId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProspectTraitValues");

            migrationBuilder.DropTable(
                name: "ProspectTraits");
        }
    }
}
