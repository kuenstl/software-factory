using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CriticRounds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CriticRounds",
                table: "RunResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Escalations",
                table: "RunResults",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ActedOnAt",
                table: "ReviewFindings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Escalation",
                table: "ReviewFindings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Snippet",
                table: "ReviewFindings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CriticRounds",
                table: "RunResults");

            migrationBuilder.DropColumn(
                name: "Escalations",
                table: "RunResults");

            migrationBuilder.DropColumn(
                name: "ActedOnAt",
                table: "ReviewFindings");

            migrationBuilder.DropColumn(
                name: "Escalation",
                table: "ReviewFindings");

            migrationBuilder.DropColumn(
                name: "Snippet",
                table: "ReviewFindings");
        }
    }
}
