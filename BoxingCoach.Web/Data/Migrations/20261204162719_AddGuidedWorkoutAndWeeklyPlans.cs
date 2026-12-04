using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BoxingCoach.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGuidedWorkoutAndWeeklyPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Rating",
                table: "WorkoutSessions",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AlterColumn<int>(
                name: "Effort",
                table: "WorkoutSessions",
                type: "INTEGER",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "INTEGER");

            migrationBuilder.AddColumn<int>(
                name: "CompletedRounds",
                table: "WorkoutSessions",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PlayerSessionId",
                table: "WorkoutSessions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WeeklyWorkouts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    UserId = table.Column<string>(type: "TEXT", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "TEXT", nullable: false),
                    DayOffset = table.Column<int>(type: "INTEGER", nullable: false),
                    WorkoutPlanId = table.Column<int>(type: "INTEGER", nullable: false),
                    Skipped = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeeklyWorkouts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WeeklyWorkouts_WorkoutPlans_WorkoutPlanId",
                        column: x => x.WorkoutPlanId,
                        principalTable: "WorkoutPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkoutSessions_PlayerSessionId",
                table: "WorkoutSessions",
                column: "PlayerSessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyWorkouts_UserId_WeekStart_DayOffset",
                table: "WeeklyWorkouts",
                columns: new[] { "UserId", "WeekStart", "DayOffset" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyWorkouts_WorkoutPlanId",
                table: "WeeklyWorkouts",
                column: "WorkoutPlanId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WeeklyWorkouts");

            migrationBuilder.DropIndex(
                name: "IX_WorkoutSessions_PlayerSessionId",
                table: "WorkoutSessions");

            migrationBuilder.DropColumn(
                name: "CompletedRounds",
                table: "WorkoutSessions");

            migrationBuilder.DropColumn(
                name: "PlayerSessionId",
                table: "WorkoutSessions");

            migrationBuilder.AlterColumn<int>(
                name: "Rating",
                table: "WorkoutSessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);

            migrationBuilder.AlterColumn<int>(
                name: "Effort",
                table: "WorkoutSessions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "INTEGER",
                oldNullable: true);
        }
    }
}
