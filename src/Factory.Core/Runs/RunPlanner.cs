using Factory.Core.Configuration;
using Factory.Core.Domain;

namespace Factory.Core.Runs;

/// <summary>What the user asks for when starting runs (REQ-003 AC1). Every run starts now (ADR-0040).</summary>
/// <param name="Executor">The executor's name; <c>null</c> for the first configured one (REQ-003 AC2).</param>
/// <param name="Night">The night the runs count toward (REQ-003 AC5).</param>
public sealed record PlanRequest(
  IReadOnlyList<string> TicketKeys,
  string RunType,
  IReadOnlyList<string> PromptVersions,
  string? Executor,
  DateOnly Night,
  string PlannedBy,
  DateTimeOffset Now);

/// <summary>The approved plan of a ticket and the refinement it was written from (REQ-034).</summary>
public sealed record ApprovedPlan(int RefinementId, int PlanId);

/// <summary>The started runs, or every reason starting them was refused.</summary>
public sealed record PlanOutcome(IReadOnlyList<Run> Runs, IReadOnlyList<string> Problems)
{
  public bool Accepted => Problems.Count == 0;
}

/// <summary>Planned runs of a night against its limits (REQ-003 AC3, AC7).</summary>
public sealed record NightBudget(DateOnly Night, int Runs, int MaxRuns, long Tokens);

/// <summary>Turns a request into runs that start now, or refuses it (REQ-003). Pure.</summary>
public static class RunPlanner
{
  /// <param name="approvedPlans">The approved plan by ticket key.</param>
  /// <param name="executors">Names of the configured executors.</param>
  /// <param name="alreadyPlanned">Runs already planned for the same night.</param>
  public static PlanOutcome Plan(
    PlanRequest request,
    IReadOnlyDictionary<string, ApprovedPlan> approvedPlans,
    FactoryConfig config,
    IReadOnlyCollection<string> executors,
    int alreadyPlanned)
  {
    var problems = new List<string>();
    if (request.TicketKeys.Count == 0)
    {
      problems.Add("Choose at least one ticket");
    }

    if (request.PromptVersions.Count == 0)
    {
      problems.Add("Choose at least one prompt version");
    }

    // Each would be planned twice and count twice against the night's limit.
    problems.AddRange(request.TicketKeys.GroupBy(k => k, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => $"{g.Key} is chosen more than once"));
    problems.AddRange(request.PromptVersions.GroupBy(v => v, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => $"Prompt version {g.Key} is chosen more than once"));

    if (!config.RunTypes.TryGetValue(request.RunType, out var runType))
    {
      problems.Add($"Run type {request.RunType} is not in run-types.yaml");
    }
    else if (runType.Name == config.ReviewFixRunType)
    {
      problems.Add($"{request.RunType} starts only from the review board, for a pull request's accepted findings");
    }
    else
    {
      problems.AddRange(request.PromptVersions.Where(v => !runType.PromptTemplates.ContainsKey(v))
        .Select(v => $"{request.RunType} has no prompt version {v}"));
    }

    var executor = request.Executor ?? executors.FirstOrDefault();
    if (executor is null)
    {
      problems.Add("No executor is configured");
    }
    else if (!executors.Contains(executor))
    {
      problems.Add($"Executor {executor} is not configured");
    }

    // A report-level run changes nothing, so it needs no approved plan (REQ-024 AC4).
    if (runType?.Autonomy != Autonomy.Report)
    {
      problems.AddRange(request.TicketKeys.Where(k => !approvedPlans.ContainsKey(k))
        .Select(k => $"{k} has no approved plan"));
    }

    var count = request.TicketKeys.Count * request.PromptVersions.Count;
    var max = config.Budgets.Night.MaxRunsPerNight;
    if (alreadyPlanned + count > max)
    {
      problems.Add($"The night of {request.Night:yyyy-MM-dd} would have {alreadyPlanned + count} runs; the limit is {max}");
    }

    if (problems.Count > 0)
    {
      return new PlanOutcome([], problems);
    }

    var runs = request.TicketKeys
      .SelectMany(key => request.PromptVersions.Select(version => new Run
      {
        TicketKey = key,
        RefinementId = approvedPlans.GetValueOrDefault(key)?.RefinementId,
        PlanId = approvedPlans.GetValueOrDefault(key)?.PlanId,
        RunType = request.RunType,
        PromptVersion = version,
        Executor = executor!,
        Status = RunStatus.Planned,
        Night = request.Night,
        FactoryConfigCommit = config.Version,
        PlannedBy = request.PlannedBy,
        CreatedAt = request.Now,
      }))
      .ToList();
    return new PlanOutcome(runs, []);
  }

  /// <summary>
  /// Names the experiment groups once the runs have ids: two or more versions of one ticket (REQ-003 business rule).
  /// <paramref name="earlier"/> are runs started before of the same run type and night, not in a group yet: a new
  /// version joins them, so the Prompt lab compares a version with the run a plan's approval started (ADR-0051).
  /// </summary>
  public static void GroupExperiments(IReadOnlyList<Run> runs, IReadOnlyList<Run>? earlier = null)
  {
    var candidates = runs.Concat((earlier ?? []).Where(e => e.ExperimentGroup is null && runs.Any(r =>
      r.TicketKey == e.TicketKey && r.RunType == e.RunType && r.Night == e.Night && r.PromptVersion != e.PromptVersion)));
    foreach (var ticket in candidates.GroupBy(r => r.TicketKey).Where(g => g.Count() > 1))
    {
      var group = $"ab-{ticket.Key}-{ticket.Min(r => r.Id)}";
      foreach (var run in ticket)
      {
        run.ExperimentGroup = group;
      }
    }
  }

  /// <summary>Runs and token budget of a night (REQ-003 AC7).</summary>
  public static NightBudget Budget(DateOnly night, IEnumerable<Run> runsOfNight, FactoryConfig config) =>
    runsOfNight.Aggregate(
      new NightBudget(night, 0, config.Budgets.Night.MaxRunsPerNight, 0),
      (budget, run) => budget with
      {
        Runs = budget.Runs + 1,
        Tokens = budget.Tokens + (config.RunTypes.TryGetValue(run.RunType, out var t) ? t.Budget.MaxTokens ?? 0 : 0),
      });
}
