using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ReviewFixAndChangeNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FixHeadCommit",
                table: "Runs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FixOfRunId",
                table: "Runs",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChangeNotes",
                table: "RunResults",
                type: "TEXT",
                nullable: true,
                defaultValue: "[]");

            migrationBuilder.AddColumn<int>(
                name: "FixRunId",
                table: "ReviewFindings",
                type: "INTEGER",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FixHeadCommit",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "FixOfRunId",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "ChangeNotes",
                table: "RunResults");

            migrationBuilder.DropColumn(
                name: "FixRunId",
                table: "ReviewFindings");
        }
    }
}
