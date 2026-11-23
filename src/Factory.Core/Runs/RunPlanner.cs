using Factory.Core.Configuration;
using Factory.Core.Domain;

namespace Factory.Core.Runs;

/// <summary>What the user asks for in the run planner (REQ-003 AC1).</summary>
/// <param name="StartNow">Run as soon as a slot is free instead of waiting for the night window.</param>
public sealed record PlanRequest(
  IReadOnlyList<string> TicketKeys,
  string RunType,
  IReadOnlyList<string> PromptVersions,
  string Executor,
  bool StartNow,
  DateOnly Night,
  string PlannedBy,
  DateTimeOffset Now);

/// <summary>The planned runs, or every reason the plan was refused.</summary>
public sealed record PlanOutcome(IReadOnlyList<Run> Runs, IReadOnlyList<string> Problems)
{
  public bool Accepted => Problems.Count == 0;
}

/// <summary>Planned runs of a night against its limits (REQ-003 AC3, AC7).</summary>
public sealed record NightBudget(DateOnly Night, int Runs, int MaxRuns, long Tokens);

/// <summary>Turns a plan request into runs, or refuses it (REQ-003). Pure.</summary>
public static class RunPlanner
{
  /// <summary>Why a task loop run type cannot run on an executor (REQ-017 AC10); also the reason a run started that way fails.</summary>
  public static string TaskLoopNotSupported(string runType, string executor) =>
    $"Run type {runType} runs as a task loop, which executor {executor} does not support";

  /// <param name="approvedRefinements">Approved refinement id by ticket key.</param>
  /// <param name="executors">Names of the configured executors.</param>
  /// <param name="alreadyPlanned">Runs already planned for the same night.</param>
  /// <param name="taskLoopExecutors">Executors that can run a task loop run type (REQ-017 AC10); <c>null</c>: all.</param>
  public static PlanOutcome Plan(
    PlanRequest request,
    IReadOnlyDictionary<string, int> approvedRefinements,
    FactoryConfig config,
    IReadOnlyCollection<string> executors,
    int alreadyPlanned,
    IReadOnlyCollection<string>? taskLoopExecutors = null)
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

    if (!config.RunTypes.TryGetValue(request.RunType, out var runType))
    {
      problems.Add($"Run type {request.RunType} is not in run-types.yaml");
    }
    else
    {
      problems.AddRange(request.PromptVersions.Where(v => !runType.PromptTemplates.ContainsKey(v))
        .Select(v => $"{request.RunType} has no prompt version {v}"));
      if (runType.TaskLoop is not null && taskLoopExecutors is not null && !taskLoopExecutors.Contains(request.Executor))
      {
        problems.Add(TaskLoopNotSupported(request.RunType, request.Executor));
      }
    }

    if (!executors.Contains(request.Executor))
    {
      problems.Add($"Executor {request.Executor} is not configured");
    }

    problems.AddRange(request.TicketKeys.Where(k => !approvedRefinements.ContainsKey(k))
      .Select(k => $"{k} has no approved refinement"));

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

    var notBefore = request.StartNow ? (DateTimeOffset?)null : request.Now;
    var runs = request.TicketKeys
      .SelectMany(key => request.PromptVersions.Select(version => new Run
      {
        TicketKey = key,
        RefinementId = approvedRefinements[key],
        RunType = request.RunType,
        PromptVersion = version,
        Executor = request.Executor,
        Status = RunStatus.Planned,
        NotBefore = notBefore,
        Night = request.Night,
        FactoryConfigCommit = config.Version,
        PlannedBy = request.PlannedBy,
        CreatedAt = request.Now,
      }))
      .ToList();
    return new PlanOutcome(runs, []);
  }

  /// <summary>Names the experiment groups once the runs have ids: two or more versions of one ticket (REQ-003 business rule).</summary>
  public static void GroupExperiments(IReadOnlyList<Run> runs)
  {
    foreach (var ticket in runs.GroupBy(r => r.TicketKey).Where(g => g.Count() > 1))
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
