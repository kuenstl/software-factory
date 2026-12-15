using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EvidenceBundle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EvidenceMissing",
                table: "Runs",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "EvidenceRefusal",
                table: "Runs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvidenceSha256",
                table: "Runs",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "EvidenceSize",
                table: "Runs",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EvidenceWrittenAt",
                table: "Runs",
                type: "TEXT",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EvidenceMissing",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "EvidenceRefusal",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "EvidenceSha256",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "EvidenceSize",
                table: "Runs");

            migrationBuilder.DropColumn(
                name: "EvidenceWrittenAt",
                table: "Runs");
        }
    }
}
