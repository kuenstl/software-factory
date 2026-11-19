using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Factory.Persistence.Migrations
{
  /// <inheritdoc />
  public partial class InitialCreate : Migration
  {
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.CreateTable(
        name: "AuditEntries",
        columns: table => new
        {
          Id = table.Column<long>(type: "INTEGER", nullable: false)
            .Annotation("Sqlite:Autoincrement", true),
          At = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
          Actor = table.Column<string>(type: "TEXT", nullable: false),
          Action = table.Column<string>(type: "TEXT", nullable: false),
          Target = table.Column<string>(type: "TEXT", nullable: false),
          Details = table.Column<string>(type: "TEXT", nullable: false)
        },
        constraints: table =>
        {
          table.PrimaryKey("PK_AuditEntries", x => x.Id);
        });

      migrationBuilder.CreateTable(
        name: "Refinements",
        columns: table => new
        {
          Id = table.Column<int>(type: "INTEGER", nullable: false)
            .Annotation("Sqlite:Autoincrement", true),
          TicketKey = table.Column<string>(type: "TEXT", nullable: false),
          State = table.Column<string>(type: "TEXT", nullable: false),
          Spec = table.Column<string>(type: "TEXT", nullable: false),
          ImpactFiles = table.Column<string>(type: "TEXT", nullable: false),
          CreatedBy = table.Column<string>(type: "TEXT", nullable: false),
          CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
          ApprovedBy = table.Column<string>(type: "TEXT", nullable: true),
          ApprovedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
          HiddenScenarios = table.Column<string>(type: "TEXT", nullable: true),
          Messages = table.Column<string>(type: "TEXT", nullable: true),
          SubTasks = table.Column<string>(type: "TEXT", nullable: true)
        },
        constraints: table =>
        {
          table.PrimaryKey("PK_Refinements", x => x.Id);
        });

      migrationBuilder.CreateTable(
        name: "ReviewFindings",
        columns: table => new
        {
          Id = table.Column<int>(type: "INTEGER", nullable: false)
            .Annotation("Sqlite:Autoincrement", true),
          ProjectKey = table.Column<string>(type: "TEXT", nullable: false),
          RepositorySlug = table.Column<string>(type: "TEXT", nullable: false),
          PullRequestId = table.Column<int>(type: "INTEGER", nullable: false),
          FilePath = table.Column<string>(type: "TEXT", nullable: false),
          Line = table.Column<int>(type: "INTEGER", nullable: false),
          Tier = table.Column<string>(type: "TEXT", nullable: false),
          Severity = table.Column<string>(type: "TEXT", nullable: false),
          Reason = table.Column<string>(type: "TEXT", nullable: false),
          Status = table.Column<string>(type: "TEXT", nullable: false),
          PostedCommentId = table.Column<long>(type: "INTEGER", nullable: true),
          DecidedBy = table.Column<string>(type: "TEXT", nullable: true),
          CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
        },
        constraints: table =>
        {
          table.PrimaryKey("PK_ReviewFindings", x => x.Id);
        });

      migrationBuilder.CreateTable(
        name: "Runs",
        columns: table => new
        {
          Id = table.Column<int>(type: "INTEGER", nullable: false)
            .Annotation("Sqlite:Autoincrement", true),
          TicketKey = table.Column<string>(type: "TEXT", nullable: false),
          RefinementId = table.Column<int>(type: "INTEGER", nullable: true),
          RunType = table.Column<string>(type: "TEXT", nullable: false),
          PromptVersion = table.Column<string>(type: "TEXT", nullable: false),
          Executor = table.Column<string>(type: "TEXT", nullable: false),
          Status = table.Column<string>(type: "TEXT", nullable: false),
          NotBefore = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
          Night = table.Column<DateOnly>(type: "TEXT", nullable: false),
          ExperimentGroup = table.Column<string>(type: "TEXT", nullable: true),
          FactoryConfigCommit = table.Column<string>(type: "TEXT", nullable: true),
          BundlePath = table.Column<string>(type: "TEXT", nullable: true),
          PlannedBy = table.Column<string>(type: "TEXT", nullable: false),
          CreatedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false),
          StartedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true),
          FinishedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: true)
        },
        constraints: table =>
        {
          table.PrimaryKey("PK_Runs", x => x.Id);
        });

      migrationBuilder.CreateTable(
        name: "Tickets",
        columns: table => new
        {
          Id = table.Column<int>(type: "INTEGER", nullable: false)
            .Annotation("Sqlite:Autoincrement", true),
          Key = table.Column<string>(type: "TEXT", nullable: false),
          Summary = table.Column<string>(type: "TEXT", nullable: false),
          Description = table.Column<string>(type: "TEXT", nullable: false),
          AcceptanceCriteria = table.Column<string>(type: "TEXT", nullable: false),
          Status = table.Column<string>(type: "TEXT", nullable: false),
          SyncedAt = table.Column<DateTimeOffset>(type: "TEXT", nullable: false)
        },
        constraints: table =>
        {
          table.PrimaryKey("PK_Tickets", x => x.Id);
        });

      migrationBuilder.CreateTable(
        name: "RunResults",
        columns: table => new
        {
          Id = table.Column<int>(type: "INTEGER", nullable: false)
            .Annotation("Sqlite:Autoincrement", true),
          RunId = table.Column<int>(type: "INTEGER", nullable: false),
          Status = table.Column<string>(type: "TEXT", nullable: false),
          Patch = table.Column<string>(type: "TEXT", nullable: false),
          TestsPassed = table.Column<int>(type: "INTEGER", nullable: false),
          TestsFailed = table.Column<int>(type: "INTEGER", nullable: false),
          Summary = table.Column<string>(type: "TEXT", nullable: false),
          OpenQuestions = table.Column<string>(type: "TEXT", nullable: false),
          StepsTaken = table.Column<string>(type: "TEXT", nullable: false),
          TrajectoryPath = table.Column<string>(type: "TEXT", nullable: true),
          Duration = table.Column<TimeSpan>(type: "TEXT", nullable: false),
          ScenariosPassed = table.Column<int>(type: "INTEGER", nullable: true),
          ScenariosTotal = table.Column<int>(type: "INTEGER", nullable: true),
          FailureCategory = table.Column<string>(type: "TEXT", nullable: true),
          GuardFindings = table.Column<string>(type: "TEXT", nullable: false),
          Branch = table.Column<string>(type: "TEXT", nullable: true),
          PullRequestId = table.Column<int>(type: "INTEGER", nullable: true),
          TokenUsage = table.Column<string>(type: "TEXT", nullable: true)
        },
        constraints: table =>
        {
          table.PrimaryKey("PK_RunResults", x => x.Id);
          table.ForeignKey(
            name: "FK_RunResults_Runs_RunId",
            column: x => x.RunId,
            principalTable: "Runs",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);
        });

      migrationBuilder.CreateIndex(
        name: "IX_Refinements_TicketKey",
        table: "Refinements",
        column: "TicketKey");

      migrationBuilder.CreateIndex(
        name: "IX_ReviewFindings_ProjectKey_RepositorySlug_PullRequestId",
        table: "ReviewFindings",
        columns: new[] { "ProjectKey", "RepositorySlug", "PullRequestId" });

      migrationBuilder.CreateIndex(
        name: "IX_RunResults_RunId",
        table: "RunResults",
        column: "RunId",
        unique: true);

      migrationBuilder.CreateIndex(
        name: "IX_Runs_Night",
        table: "Runs",
        column: "Night");

      migrationBuilder.CreateIndex(
        name: "IX_Runs_TicketKey",
        table: "Runs",
        column: "TicketKey");

      migrationBuilder.CreateIndex(
        name: "IX_Tickets_Key",
        table: "Tickets",
        column: "Key",
        unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
      migrationBuilder.DropTable(
        name: "AuditEntries");

      migrationBuilder.DropTable(
        name: "Refinements");

      migrationBuilder.DropTable(
        name: "ReviewFindings");

      migrationBuilder.DropTable(
        name: "RunResults");

      migrationBuilder.DropTable(
        name: "Tickets");

      migrationBuilder.DropTable(
        name: "Runs");
    }
  }
}
