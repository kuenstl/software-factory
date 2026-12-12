using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AcceptanceSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AcceptanceSteps",
                table: "Refinements",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // SQLite drops the column in place (3.35+); EF's table rebuild would lose the defaults of older columns.
            migrationBuilder.Sql("ALTER TABLE \"Refinements\" DROP COLUMN \"AcceptanceSteps\";");
        }
    }
}
