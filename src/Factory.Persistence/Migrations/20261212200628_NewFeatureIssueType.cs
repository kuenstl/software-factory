using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class NewFeatureIssueType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FeatureIssueType",
                table: "Refinements",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // SQLite's own DROP COLUMN (3.35+): EF's DropColumn rebuilds the table from the earlier model and
            // loses the defaults of columns added since, so a row inserted afterwards would fail (FeatureDescription).
            migrationBuilder.Sql("ALTER TABLE \"Refinements\" DROP COLUMN \"FeatureIssueType\";");
        }
    }
}
