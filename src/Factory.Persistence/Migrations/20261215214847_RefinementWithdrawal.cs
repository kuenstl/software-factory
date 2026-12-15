using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RefinementWithdrawal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "WithdrawnAt",
                table: "Refinements",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WithdrawnBy",
                table: "Refinements",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // SQLite's own DROP COLUMN (3.35+), as in NewFeatureIssueType: EF's DropColumn rebuilds the table from the
            // earlier model and loses the defaults of columns added since (FeatureDescription).
            migrationBuilder.Sql("ALTER TABLE \"Refinements\" DROP COLUMN \"WithdrawnAt\";");
            migrationBuilder.Sql("ALTER TABLE \"Refinements\" DROP COLUMN \"WithdrawnBy\";");
        }
    }
}
