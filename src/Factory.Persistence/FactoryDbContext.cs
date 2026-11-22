using Factory.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Factory.Persistence;

/// <summary>
/// The orchestrator's store (ADR-0004): tickets, refinements (including the
/// hidden scenarios), runs and their results, review findings and the audit log.
/// </summary>
public class FactoryDbContext(DbContextOptions<FactoryDbContext> options) : DbContext(options)
{
  public DbSet<Ticket> Tickets => Set<Ticket>();

  public DbSet<Refinement> Refinements => Set<Refinement>();

  public DbSet<Run> Runs => Set<Run>();

  public DbSet<RunResult> RunResults => Set<RunResult>();

  public DbSet<ReviewFinding> ReviewFindings => Set<ReviewFinding>();

  public DbSet<PullRequestReview> PullRequestReviews => Set<PullRequestReview>();

  public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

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
      refinement.OwnsMany(r => r.SubTasks, b => b.ToJson());
      refinement.OwnsOne(r => r.Answers, b =>
      {
        b.ToJson();
        b.OwnsMany(a => a.Rules);
      });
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
