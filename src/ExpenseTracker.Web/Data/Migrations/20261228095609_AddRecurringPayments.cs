using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseTracker.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261228095609_AddRecurringPayments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateOnly>(
            name: "RecurringDueDate",
            table: "Payments",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "RecurringPaymentId",
            table: "Payments",
            type: "INTEGER",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "RecurringPayments",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Merchant = table.Column<string>(type: "TEXT", nullable: false),
                AmountCents = table.Column<long>(type: "INTEGER", nullable: false),
                CategoryId = table.Column<int>(type: "INTEGER", nullable: false),
                PaidWith = table.Column<string>(type: "TEXT", nullable: true),
                Note = table.Column<string>(type: "TEXT", nullable: true),
                Frequency = table.Column<string>(type: "TEXT", nullable: false),
                StartDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                EndDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                IsPaused = table.Column<bool>(type: "INTEGER", nullable: false),
                NextDueDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                DeletedUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RecurringPayments", x => x.Id);
                table.ForeignKey(
                    name: "FK_RecurringPayments_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Payments_RecurringPaymentId_RecurringDueDate",
            table: "Payments",
            columns: new[] { "RecurringPaymentId", "RecurringDueDate" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RecurringPayments_CategoryId",
            table: "RecurringPayments",
            column: "CategoryId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RecurringPayments");

        migrationBuilder.DropIndex(
            name: "IX_Payments_RecurringPaymentId_RecurringDueDate",
            table: "Payments");

        migrationBuilder.DropColumn(
            name: "RecurringDueDate",
            table: "Payments");

        migrationBuilder.DropColumn(
            name: "RecurringPaymentId",
            table: "Payments");
    }
}
