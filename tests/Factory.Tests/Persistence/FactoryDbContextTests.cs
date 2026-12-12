using Factory.Core.Domain;
using Factory.Core.Execution;
using Factory.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Factory.Tests.Persistence;

/// <summary>Each test gets its own in-memory SQLite database, kept open for the test's lifetime.</summary>
public sealed class FactoryDbContextTests : IAsyncLifetime
{
  private readonly SqliteConnection _connection = new("Data Source=:memory:");

  public async Task InitializeAsync()
  {
    await _connection.OpenAsync();
    await using var db = NewContext();
    await db.Database.MigrateAsync();
  }

  public async Task DisposeAsync() => await _connection.DisposeAsync();

  [Fact]
  public void Model_WhenComparedWithTheMigrations_ShouldHaveNoPendingChanges()
  {
    using var db = NewContext();

    Assert.False(db.Database.HasPendingModelChanges(), "Run: dotnet ef migrations add <Name> --project src/Factory.Persistence");
  }

  [Fact]
  public async Task Refinement_WhenSaved_ShouldKeepHiddenScenariosMessagesAndSubTasks()
  {
    await using (var db = NewContext())
    {
      db.Refinements.Add(new Refinement
      {
        TicketKey = "ACME-101",
        State = RefinementState.Approved,
        Messages = [new ChatMessage { From = ChatAuthor.Agent, Text = "What happens at 22:00 exactly?" }],
        HiddenScenarios = [new FeatureFile { FileName = "acme-101-night.feature", Content = "Feature: Night" }],
        SubTasks = [new SubTask { Summary = "Add setback" }],
        ImpactFiles = ["src/Acme.Thermostat/Thermostat.cs"],
      });
      await db.SaveChangesAsync();
    }

    await using var read = NewContext();
    var refinement = await read.Refinements.SingleAsync();
    Assert.Equal(
      ("acme-101-night.feature", "What happens at 22:00 exactly?", "Add setback", RefinementState.Approved),
      (refinement.HiddenScenarios.Single().FileName, refinement.Messages.Single().Text, refinement.SubTasks.Single().Summary, refinement.State));
  }

  [Fact]
  public async Task Refinement_WhenSavedWithClarifications_ShouldKeepThemAndTheRound()
  {
    await using (var db = NewContext())
    {
      var refinement = new Refinement { TicketKey = "ACME-101", State = RefinementState.Grilling };
      refinement.Answers.Clarifications = [new Clarification { Step = RefinementStep.Rules, Title = "Weekends", Question = "Weekends too?", Recommendation = "Yes", Answer = "Yes" }];
      refinement.Answers.Round = [new Clarification { Step = RefinementStep.Rules, Title = "Boundary", Question = "06:00?" }];
      refinement.Answers.Rounds = 2;
      db.Refinements.Add(refinement);
      await db.SaveChangesAsync();
    }

    await using var read = NewContext();
    var answers = (await read.Refinements.SingleAsync()).Answers;
    Assert.Equal(("Yes", RefinementStep.Rules, "06:00?", 2), (answers.Clarifications.Single().Answer, answers.Clarifications.Single().Step, answers.Round.Single().Question, answers.Rounds));
  }

  [Fact]
  public async Task Migrate_WhenARefinementWasStoredBeforeGrillingRounds_ShouldLoadItWithEmptyClarifications()
  {
    await using (var db = NewContext())
    {
      var migrator = db.GetService<IMigrator>();
      await migrator.MigrateAsync("20261210050419_ImplementationPlans");
      await db.Database.ExecuteSqlRawAsync(
        "INSERT INTO Refinements (TicketKey, State, Spec, ImpactFiles, Step, Suggestion, CreatedBy, CreatedAt, Answers) " +
        "VALUES ('ACME-101', 'Drafted', '', '[]', 'Done', '', 'dev', '2026-12-01 00:00:00+00:00', {0})",
        ["{\"Idea\":\"Night\",\"RuleIndex\":0,\"Why\":\"Save\",\"Rules\":[]}"]);
      await migrator.MigrateAsync();
    }

    await using var read = NewContext();
    var answers = (await read.Refinements.SingleAsync()).Answers;
    Assert.Equal(("Night", 0, 0), (answers.Idea, answers.Clarifications.Count, answers.Round.Count));
  }

  [Fact]
  public async Task Migrate_WhenAClarificationWasStoredBeforeAlternatives_ShouldLoadItWithNone()
  {
    await using (var db = NewContext())
    {
      var migrator = db.GetService<IMigrator>();
      await migrator.MigrateAsync("20261212141746_ScenarioOutcomeUnbound");
      await db.Database.ExecuteSqlRawAsync(
        "INSERT INTO Refinements (TicketKey, State, Spec, ImpactFiles, Step, Suggestion, CreatedBy, CreatedAt, Answers) " +
        "VALUES ('ACME-101', 'Grilling', '', '[]', 'Rules', '', 'dev', '2026-12-01 00:00:00+00:00', {0})",
        ["{\"Idea\":\"Night\",\"RuleIndex\":0,\"Why\":\"Save\",\"Rules\":[],\"Rounds\":1,\"SentBack\":[],\"Feedback\":[],\"Existing\":[],\"Changes\":[]," +
         "\"Clarifications\":[{\"Step\":\"Rules\",\"Title\":\"A\",\"Question\":\"Q?\",\"Recommendation\":\"Yes\",\"Answer\":\"Yes\"}]," +
         "\"Round\":[{\"Step\":\"Rules\",\"Title\":\"B\",\"Question\":\"R?\",\"Recommendation\":\"No\",\"Answer\":\"\"}]}"]);
      await migrator.MigrateAsync();
    }

    await using var read = NewContext();
    var answers = (await read.Refinements.SingleAsync()).Answers;
    Assert.Equal(("A", 0, "B", 0), (answers.Clarifications.Single().Title, answers.Clarifications.Single().Alternatives.Count, answers.Round.Single().Title, answers.Round.Single().Alternatives.Count));
  }

  [Fact]
  public async Task Refinement_WhenAQuestionHasAlternatives_ShouldStoreThem()
  {
    await using (var db = NewContext())
    {
      var refinement = new Refinement { TicketKey = "ACME-101" };
      refinement.Answers.Round = [new Clarification { Title = "Weekends", Question = "?", Alternatives = [new() { Answer = "Only on weekdays", Consequence = "Weekends stay warm." }] }];
      db.Refinements.Add(refinement);
      await db.SaveChangesAsync();
    }

    await using var read = NewContext();
    var alternative = (await read.Refinements.SingleAsync()).Answers.Round.Single().Alternatives.Single();
    Assert.Equal(("Only on weekdays", "Weekends stay warm."), (alternative.Answer, alternative.Consequence));
  }

  [Fact]
  public async Task Refinement_WhenAScenarioCheckWasStoredBeforeUnboundSteps_ShouldLoadItAsBound()
  {
    await using (var db = NewContext())
    {
      db.Refinements.Add(new Refinement { TicketKey = "ACME-104", ScenarioCheck = new ScenarioCheck { Commit = "abc", Outcomes = [new() { Feature = "f", Ran = false }] } });
      await db.SaveChangesAsync();
      await db.Database.ExecuteSqlRawAsync(
        "UPDATE Refinements SET ScenarioCheck = {0}",
        ["{\"At\":\"2026-12-11T00:00:00+00:00\",\"Commit\":\"abc\",\"ScenariosHash\":\"\",\"Outcomes\":[{\"Feature\":\"f\",\"Message\":\"\",\"Passed\":false,\"Ran\":false,\"Scenario\":\"s\"}]}"]);
    }

    await using var read = NewContext();
    var outcome = (await read.Refinements.SingleAsync()).ScenarioCheck!.Outcomes.Single();
    Assert.Equal(("f", false, false), (outcome.Feature, outcome.Ran, outcome.Unbound));
  }

  [Fact]
  public async Task Refinement_WhenSavedWithAnUnboundScenario_ShouldLoadTheFlag()
  {
    await using (var db = NewContext())
    {
      db.Refinements.Add(new Refinement { TicketKey = "ACME-104", ScenarioCheck = new ScenarioCheck { Commit = "abc", Outcomes = [new() { Feature = "f", Unbound = true }] } });
      await db.SaveChangesAsync();
    }

    await using var read = NewContext();
    Assert.True((await read.Refinements.SingleAsync()).ScenarioCheck!.Outcomes.Single().Unbound);
  }

  [Fact]
  public async Task Run_WhenSavedWithAResult_ShouldLoadTheResultWithTokenUsage()
  {
    await using (var db = NewContext())
    {
      db.Runs.Add(new Run
      {
        TicketKey = "ACME-101",
        RunType = "implement-ticket",
        PromptVersion = "v2",
        Executor = "fake",
        Status = RunStatus.Succeeded,
        Night = new DateOnly(2026, 11, 19),
        Result = new RunResult
        {
          Status = ExecutionStatus.Succeeded,
          TokenUsage = [new TokenUsage { Source = "spec", Tokens = 800 }],
          ScenariosPassed = 2,
          ScenariosTotal = 3,
          Duration = TimeSpan.FromMinutes(7),
        },
      });
      await db.SaveChangesAsync();
    }

    await using var read = NewContext();
    var run = await read.Runs.Include(r => r.Result).SingleAsync();
    Assert.Equal((800L, 2, TimeSpan.FromMinutes(7)), (run.Result!.TokenUsage.Single().Tokens, run.Result.ScenariosPassed!.Value, run.Result.Duration));
  }

  [Fact]
  public async Task Ticket_WhenKeyIsDuplicated_ShouldBeRejected()
  {
    await using var db = NewContext();
    db.Tickets.Add(new Ticket { Key = "ACME-101" });
    db.Tickets.Add(new Ticket { Key = "ACME-101" });

    await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
  }

  private FactoryDbContext NewContext() =>
    new(new DbContextOptionsBuilder<FactoryDbContext>().UseSqlite(_connection).Options);
}
