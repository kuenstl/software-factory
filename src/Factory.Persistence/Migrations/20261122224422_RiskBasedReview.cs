using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class RiskBasedReview : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.AddColumn<string>(
          name: "Category",
          table: "ReviewFindings",
          type: "TEXT",
          nullable: false,
          defaultValue: "");

      migrationBuilder.AddColumn<int>(
          name: "HunkIndex",
          table: "ReviewFindings",
          type: "INTEGER",
          nullable: false,
          defaultValue: 0);

      migrationBuilder.AddColumn<string>(
          name: "PostedBy",
          table: "ReviewFindings",
          type: "TEXT",
          nullable: true);

      migrationBuilder.CreateTable(
          name: "PullRequestReviews",
          columns: table => new
          {
            Id = table.Column<int>(type: "INTEGER", nullable: false)
                  .Annotation("Sqlite:Autoincrement", true),
            ProjectKey = table.Column<string>(type: "TEXT", nullable: false),
            RepositorySlug = table.Column<string>(type: "TEXT", nullable: false),
            PullRequestId = table.Column<int>(type: "INTEGER", nullable: false),
            Title = table.Column<string>(type: "TEXT", nullable: false),
            FromBranch = table.Column<string>(type: "TEXT", nullable: false),
            RunId = table.Column<int>(type: "INTEGER", nullable: true),
            TicketKey = table.Column<string>(type: "TEXT", nullable: false),
            DroppedFindings = table.Column<int>(type: "INTEGER", nullable: false),
            ReviewedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
            Hunks = table.Column<string>(type: "TEXT", nullable: true)
          },
          constraints: table =>
          {
            table.PrimaryKey("PK_PullRequestReviews", x => x.Id);
          });

      migrationBuilder.CreateIndex(
          name: "IX_PullRequestReviews_ProjectKey_RepositorySlug_PullRequestId",
          table: "PullRequestReviews",
          columns: new[] { "ProjectKey", "RepositorySlug", "PullRequestId" },
          unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
          name: "PullRequestReviews");

      migrationBuilder.DropColumn(
          name: "Category",
          table: "ReviewFindings");

      migrationBuilder.DropColumn(
          name: "HunkIndex",
          table: "ReviewFindings");

      migrationBuilder.DropColumn(
          name: "PostedBy",
          table: "ReviewFindings");
    }
  }
}
