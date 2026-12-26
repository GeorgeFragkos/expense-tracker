using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ExpenseTracker.Web.Data.Migrations;

/// <inheritdoc />
public partial class _20261226121633_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Categories",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                IsFallback = table.Column<bool>(type: "INTEGER", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Categories", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Settings",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                TimeZoneId = table.Column<string>(type: "TEXT", nullable: false),
                LastBackupUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Settings", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Payments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                AmountCents = table.Column<long>(type: "INTEGER", nullable: true),
                Merchant = table.Column<string>(type: "TEXT", nullable: true),
                CategoryId = table.Column<int>(type: "INTEGER", nullable: false),
                Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                OccurredUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                PaidWith = table.Column<string>(type: "TEXT", nullable: true),
                Note = table.Column<string>(type: "TEXT", nullable: true),
                Source = table.Column<string>(type: "TEXT", nullable: false),
                NeedsReview = table.Column<bool>(type: "INTEGER", nullable: false),
                RawText = table.Column<string>(type: "TEXT", nullable: true),
                CaptureFingerprint = table.Column<string>(type: "TEXT", nullable: true),
                CreatedUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                DeletedUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Payments", x => x.Id);
                table.ForeignKey(
                    name: "FK_Payments_Categories_CategoryId",
                    column: x => x.CategoryId,
                    principalTable: "Categories",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            table: "Categories",
            columns: new[] { "Id", "IsFallback", "Name" },
            values: new object[,]
            {
                { 1, false, "Groceries" },
                { 2, false, "Eating out" },
                { 3, false, "Transport" },
                { 4, false, "Home" },
                { 5, false, "Bills" },
                { 6, false, "Health" },
                { 7, false, "Shopping" },
                { 8, false, "Fun" },
                { 9, true, "Other" }
            });

        migrationBuilder.InsertData(
            table: "Settings",
            columns: new[] { "Id", "LastBackupUtc", "TimeZoneId" },
            values: new object[] { 1, null, "UTC" });

        migrationBuilder.CreateIndex(
            name: "IX_Categories_Name",
            table: "Categories",
            column: "Name",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Payments_CaptureFingerprint",
            table: "Payments",
            column: "CaptureFingerprint",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Payments_CategoryId",
            table: "Payments",
            column: "CategoryId");

        migrationBuilder.CreateIndex(
            name: "IX_Payments_Date",
            table: "Payments",
            column: "Date");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Payments");

        migrationBuilder.DropTable(
            name: "Settings");

        migrationBuilder.DropTable(
            name: "Categories");
    }
}
