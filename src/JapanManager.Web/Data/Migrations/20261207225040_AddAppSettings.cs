using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JapanManager.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAppSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Settings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    TimeZoneId = table.Column<string>(type: "TEXT", nullable: false),
                    DisplayCurrency = table.Column<string>(type: "TEXT", nullable: false),
                    PlanningRateEurJpy = table.Column<decimal>(type: "TEXT", nullable: false),
                    DepartureDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    ClassStartDate = table.Column<DateOnly>(type: "TEXT", nullable: true),
                    CourseEndDate = table.Column<DateOnly>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Settings", x => x.Id);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Settings");
        }
    }
}
