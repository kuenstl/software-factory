using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EarsAndVisibleScenarios : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "VisibleScenarios",
                table: "Refinements",
                type: "TEXT",
                nullable: true,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "VisibleScenarios",
                table: "Refinements");
        }
    }
}
