using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseTracker.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261228101043_AddDuplicateDismissals : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DuplicateDismissals",
            columns: table => new
            {
                FirstId = table.Column<Guid>(type: "TEXT", nullable: false),
                SecondId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DuplicateDismissals", x => new { x.FirstId, x.SecondId });
                table.ForeignKey(
                    name: "FK_DuplicateDismissals_Payments_FirstId",
                    column: x => x.FirstId,
                    principalTable: "Payments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_DuplicateDismissals_Payments_SecondId",
                    column: x => x.SecondId,
                    principalTable: "Payments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_DuplicateDismissals_SecondId",
            table: "DuplicateDismissals",
            column: "SecondId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DuplicateDismissals");
    }
}
