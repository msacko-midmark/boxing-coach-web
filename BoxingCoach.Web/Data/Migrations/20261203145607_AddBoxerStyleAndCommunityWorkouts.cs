using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BoxingCoach.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddBoxerStyleAndCommunityWorkouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BoxerStyle",
                table: "WorkoutPlans",
                type: "TEXT",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsCommunityCreated",
                table: "WorkoutPlans",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BoxerStyle",
                table: "WorkoutPlans");

            migrationBuilder.DropColumn(
                name: "IsCommunityCreated",
                table: "WorkoutPlans");
        }
    }
}
