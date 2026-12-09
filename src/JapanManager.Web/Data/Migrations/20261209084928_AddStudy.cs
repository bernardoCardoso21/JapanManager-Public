using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace JapanManager.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddStudy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "WeeklyStudyGoalMinutes",
                table: "Settings",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StudyActivities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudyActivities", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "StudyLogs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    Date = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    Minutes = table.Column<int>(type: "INTEGER", nullable: false),
                    ActivityId = table.Column<Guid>(type: "TEXT", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudyLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudyLogs_StudyActivities_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "StudyActivities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudyActivities_Name",
                table: "StudyActivities",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudyLogs_ActivityId",
                table: "StudyLogs",
                column: "ActivityId");

            migrationBuilder.CreateIndex(
                name: "IX_StudyLogs_Date",
                table: "StudyLogs",
                column: "Date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StudyLogs");

            migrationBuilder.DropTable(
                name: "StudyActivities");

            migrationBuilder.DropColumn(
                name: "WeeklyStudyGoalMinutes",
                table: "Settings");
        }
    }
}
