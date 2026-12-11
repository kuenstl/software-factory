using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RunTypeFromIssueType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "IssueType",
                table: "Tickets",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RunType",
                table: "Plans",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IssueType",
                table: "Tickets");

            migrationBuilder.DropColumn(
                name: "RunType",
                table: "Plans");
        }
    }
}
