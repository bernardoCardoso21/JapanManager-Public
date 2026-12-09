using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JapanManager.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddRecurringRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "RecurringMonth",
                table: "Expenses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RecurringRuleId",
                table: "Expenses",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RecurringRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    CategoryId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Bucket = table.Column<string>(type: "TEXT", nullable: false),
                    PaymentMethod = table.Column<string>(type: "TEXT", nullable: true),
                    DayOfMonth = table.Column<int>(type: "INTEGER", nullable: false),
                    StartDate = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    Active = table.Column<bool>(type: "INTEGER", nullable: false),
                    Amount_Currency = table.Column<string>(type: "TEXT", nullable: false),
                    Amount_MinorUnits = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RecurringRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RecurringRules_Categories_CategoryId",
                        column: x => x.CategoryId,
                        principalTable: "Categories",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Expenses_RecurringRuleId_RecurringMonth",
                table: "Expenses",
                columns: new[] { "RecurringRuleId", "RecurringMonth" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RecurringRules_CategoryId",
                table: "RecurringRules",
                column: "CategoryId");

            migrationBuilder.AddForeignKey(
                name: "FK_Expenses_RecurringRules_RecurringRuleId",
                table: "Expenses",
                column: "RecurringRuleId",
                principalTable: "RecurringRules",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Expenses_RecurringRules_RecurringRuleId",
                table: "Expenses");

            migrationBuilder.DropTable(
                name: "RecurringRules");

            migrationBuilder.DropIndex(
                name: "IX_Expenses_RecurringRuleId_RecurringMonth",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "RecurringMonth",
                table: "Expenses");

            migrationBuilder.DropColumn(
                name: "RecurringRuleId",
                table: "Expenses");
        }
    }
}
