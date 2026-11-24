using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Recipes.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddLeftoversTarget : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LeftoversDayIndex",
                table: "PlanEntries",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LeftoversSlot",
                table: "PlanEntries",
                type: "TEXT",
                maxLength: 10,
                nullable: true);

            // Before this migration, leftovers always meant "lunch the next day".
            // (A dinner on the plan's last day pointed past the end; drop those.)
            migrationBuilder.Sql("""
                UPDATE PlanEntries
                SET LeftoversDayIndex = DayIndex + 1, LeftoversSlot = 'Lunch'
                WHERE Leftovers = 1
                  AND DayIndex + 1 < (SELECT Days FROM MealPlans WHERE MealPlans.Id = PlanEntries.MealPlanId);
                """);

            migrationBuilder.DropColumn(
                name: "Leftovers",
                table: "PlanEntries");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "Leftovers",
                table: "PlanEntries",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("UPDATE PlanEntries SET Leftovers = 1 WHERE LeftoversDayIndex IS NOT NULL;");

            migrationBuilder.DropColumn(
                name: "LeftoversDayIndex",
                table: "PlanEntries");

            migrationBuilder.DropColumn(
                name: "LeftoversSlot",
                table: "PlanEntries");
        }
    }
}
