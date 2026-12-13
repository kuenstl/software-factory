using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MutationTesting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MutantsCounted",
                table: "RunResults",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MutantsKilled",
                table: "RunResults",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MutationFlag",
                table: "RunResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MutationSummary",
                table: "RunResults",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MutantsCounted",
                table: "RunResults");

            migrationBuilder.DropColumn(
                name: "MutantsKilled",
                table: "RunResults");

            migrationBuilder.DropColumn(
                name: "MutationFlag",
                table: "RunResults");

            migrationBuilder.DropColumn(
                name: "MutationSummary",
                table: "RunResults");
        }
    }
}
