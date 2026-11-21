using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class RunResultVerification : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.AddColumn<string>(
          name: "BaseCommit",
          table: "RunResults",
          type: "TEXT",
          nullable: false,
          defaultValue: "");

      migrationBuilder.AddColumn<int>(
          name: "ExecutorTestsFailed",
          table: "RunResults",
          type: "INTEGER",
          nullable: false,
          defaultValue: 0);

      migrationBuilder.AddColumn<int>(
          name: "ExecutorTestsPassed",
          table: "RunResults",
          type: "INTEGER",
          nullable: false,
          defaultValue: 0);

      migrationBuilder.AddColumn<string>(
          name: "ScenarioFailures",
          table: "RunResults",
          type: "TEXT",
          nullable: false,
          defaultValue: "[]");

      migrationBuilder.AddColumn<bool>(
          name: "Verified",
          table: "RunResults",
          type: "INTEGER",
          nullable: false,
          defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropColumn(
          name: "BaseCommit",
          table: "RunResults");

      migrationBuilder.DropColumn(
          name: "ExecutorTestsFailed",
          table: "RunResults");

      migrationBuilder.DropColumn(
          name: "ExecutorTestsPassed",
          table: "RunResults");

      migrationBuilder.DropColumn(
          name: "ScenarioFailures",
          table: "RunResults");

      migrationBuilder.DropColumn(
          name: "Verified",
          table: "RunResults");
    }
  }
}
