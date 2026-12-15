using System.Text.Json;
using System.Text.Json.Serialization;
using Factory.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Factory.Persistence;

/// <summary>
/// The orchestrator's store (ADR-0004): tickets, refinements (including the
/// hidden scenarios), implementation plans, runs and their results, review findings and the audit log.
/// </summary>
public class FactoryDbContext(DbContextOptions<FactoryDbContext> options) : DbContext(options)
{
  public DbSet<Ticket> Tickets => Set<Ticket>();

  public DbSet<Refinement> Refinements => Set<Refinement>();

  public DbSet<ImplementationPlan> Plans => Set<ImplementationPlan>();

  public DbSet<Run> Runs => Set<Run>();

  public DbSet<RunResult> RunResults => Set<RunResult>();

  public DbSet<ReviewFinding> ReviewFindings => Set<ReviewFinding>();

  public DbSet<PullRequestReview> PullRequestReviews => Set<PullRequestReview>();

  public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

  private static readonly JsonSerializerOptions TaskJson = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

  protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
  {
    // Enums as text: the database stays readable for people debugging a night.
    configurationBuilder.Properties<Enum>().HaveConversion<string>();
  }

  protected override void OnModelCreating(ModelBuilder modelBuilder)
  {
    modelBuilder.Entity<Ticket>(ticket =>
    {
      ticket.HasIndex(t => t.Key).IsUnique();
    });

    modelBuilder.Entity<Refinement>(refinement =>
    {
      refinement.HasIndex(r => r.TicketKey);
      refinement.OwnsMany(r => r.Messages, b => b.ToJson());
      refinement.OwnsMany(r => r.HiddenScenarios, b => b.ToJson());
      refinement.OwnsMany(r => r.VisibleScenarios, b => b.ToJson());
      refinement.OwnsMany(r => r.SubTasks, b => b.ToJson());
      refinement.OwnsMany(r => r.Context, b => b.ToJson());
      refinement.OwnsOne(r => r.ScenarioCheck, b =>
      {
        b.ToJson();
        b.OwnsMany(c => c.Outcomes);
      });
      refinement.OwnsOne(r => r.AcceptanceSteps, b =>
      {
        b.ToJson();
        b.OwnsMany(a => a.Files);
        b.OwnsMany(a => a.Unwritten);
      });
      refinement.OwnsOne(r => r.Answers, b =>
      {
        b.ToJson();
        b.OwnsMany(a => a.Rules);
        b.OwnsMany(a => a.Clarifications, c => c.OwnsMany(q => q.Alternatives));
        b.OwnsMany(a => a.Round, c => c.OwnsMany(q => q.Alternatives));
        b.OwnsOne(a => a.FirstRead);
      });
    });

    modelBuilder.Entity<ImplementationPlan>(plan =>
    {
      plan.HasIndex(p => p.TicketKey);
      // The tasks are a value of the plan, replaced as a whole on every edit: one JSON column,
      // not owned entities, whose tracked instances clash with a replaced list.
      plan.Property(p => p.Tasks).HasConversion(
        tasks => JsonSerializer.Serialize(tasks, TaskJson),
        json => JsonSerializer.Deserialize<List<PlanTask>>(json, TaskJson) ?? new List<PlanTask>(),
        new ValueComparer<List<PlanTask>>(
          (a, b) => JsonSerializer.Serialize(a, TaskJson) == JsonSerializer.Serialize(b, TaskJson),
          tasks => JsonSerializer.Serialize(tasks, TaskJson).GetHashCode(),
          tasks => JsonSerializer.Deserialize<List<PlanTask>>(JsonSerializer.Serialize(tasks, TaskJson), TaskJson)!));
      // The same for the sub-issues approval writes (REQ-034 AC16): a key is set by replacing the list.
      plan.Property(p => p.SubIssues).HasConversion(
        issues => JsonSerializer.Serialize(issues, TaskJson),
        json => JsonSerializer.Deserialize<List<PlanSubIssue>>(json, TaskJson) ?? new List<PlanSubIssue>(),
        new ValueComparer<List<PlanSubIssue>>(
          (a, b) => JsonSerializer.Serialize(a, TaskJson) == JsonSerializer.Serialize(b, TaskJson),
          issues => JsonSerializer.Serialize(issues, TaskJson).GetHashCode(),
          issues => JsonSerializer.Deserialize<List<PlanSubIssue>>(JsonSerializer.Serialize(issues, TaskJson), TaskJson)!));
      // And for the answered open questions (REQ-034 AC7).
      plan.Property(p => p.Decisions).HasConversion(
        decisions => JsonSerializer.Serialize(decisions, TaskJson),
        json => JsonSerializer.Deserialize<List<PlanDecision>>(json, TaskJson) ?? new List<PlanDecision>(),
        new ValueComparer<List<PlanDecision>>(
          (a, b) => JsonSerializer.Serialize(a, TaskJson) == JsonSerializer.Serialize(b, TaskJson),
          decisions => JsonSerializer.Serialize(decisions, TaskJson).GetHashCode(),
          decisions => JsonSerializer.Deserialize<List<PlanDecision>>(JsonSerializer.Serialize(decisions, TaskJson), TaskJson)!));
      plan.Ignore(p => p.WroteToTracker);
      plan.Ignore(p => p.ApprovalUnfinished);
    });

    modelBuilder.Entity<Run>(run =>
    {
      run.HasIndex(r => r.Night);
      run.HasIndex(r => r.TicketKey);
      run.HasOne(r => r.Result).WithOne().HasForeignKey<RunResult>(r => r.RunId);
    });

    modelBuilder.Entity<RunResult>(result =>
    {
      result.OwnsMany(r => r.TokenUsage, b => b.ToJson());
      result.OwnsMany(r => r.ChangeNotes, b => b.ToJson());
      result.OwnsMany(r => r.CriticRounds, b => b.ToJson());
      result.OwnsMany(r => r.Escalations, b => b.ToJson());
    });

    modelBuilder.Entity<ReviewFinding>(finding =>
    {
      finding.HasIndex(f => new { f.ProjectKey, f.RepositorySlug, f.PullRequestId });
    });

    modelBuilder.Entity<PullRequestReview>(review =>
    {
      review.HasIndex(r => new { r.ProjectKey, r.RepositorySlug, r.PullRequestId }).IsUnique();
      review.OwnsMany(r => r.Hunks, b => b.ToJson());
    });
  }
}
