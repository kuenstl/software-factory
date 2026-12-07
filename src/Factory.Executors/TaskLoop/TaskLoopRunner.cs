using System.Text.Json;
using Factory.Core.Bundles;
using Factory.Core.Configuration;
using Factory.Core.Execution;
using Factory.Core.TaskLoop;
using Factory.Executors.Copilot;
using Factory.Executors.Fake;

namespace Factory.Executors.TaskLoop;

/// <summary>What one task loop run needs (REQ-026).</summary>
/// <param name="Executor">The run's executor; every task session runs on it.</param>
/// <param name="Bundle">The run's bundle; task bundles are derived from it.</param>
/// <param name="Workspace">The run's workspace; the loop keeps its checkouts and task bundles under its path.</param>
/// <param name="Spec">The approved spec as written (the bundle holds it delimited).</param>
public sealed record TaskLoopRequest(
  IExecutor Executor,
  ContextBundle Bundle,
  WorkspaceInfo Workspace,
  RunTypeConfig RunType,
  TaskLoopDocuments Documents,
  string Spec,
  IReadOnlyList<string> AcceptanceCriteria);

/// <summary>
/// Runs a ticket as small tasks, as Superpowers' subagent-driven development does (REQ-026,
/// ADR-0026): a fresh planner session splits the spec into tasks; each task gets a fresh
/// implementer session on the run's executor and then a fresh reviewer session; open findings
/// start fix rounds up to the run type's cap. Accepted task changes are committed to a local
/// loop repository, so the next session clones a checkout that already holds them and its patch
/// is its own task only. Returns one <see cref="ExecutionResult"/> for the whole loop; the night
/// pipeline then guards, verifies and publishes it as usual. Holds no token and never pushes
/// (QUAL-001): the loop repository is a local folder.
/// </summary>
public sealed class TaskLoopRunner(ITaskPlanner planner, ITaskReviewer reviewer, TimeProvider time)
{
  /// <summary>The executors that clone from <see cref="WorkspaceInfo.SourceRepository"/>, which the loop points at its own repository (REQ-026 AC10).</summary>
  public static readonly IReadOnlyList<string> SupportedExecutors = [FakeExecutor.ExecutorName, CopilotSdkExecutor.ExecutorName];

  public const string PlannerSource = "planner";
  public const string ReviewSource = "task-review";

  private const string LoopBranch = "factory-task-loop";

  public async Task<ExecutionResult> RunAsync(TaskLoopRequest request, CancellationToken ct)
  {
    var started = time.GetUtcNow();
    var manifest = request.Bundle.Manifest;
    var settings = request.RunType.TaskLoop ?? throw new ArgumentException($"Run type {request.RunType.Name} is not a task loop");
    if (!SupportedExecutors.Contains(request.Executor.Name))
    {
      throw new ArgumentException($"Executor {request.Executor.Name} cannot run a task loop");
    }

    var state = new LoopState(manifest);
    var loop = Path.Combine(Path.GetFullPath(request.Workspace.Path), "loop");
    try
    {
      return await LoopAsync(request, settings, state, loop, started, ct);
    }
    catch (OperationCanceledException)
    {
      // The run's timeout (or a shutdown, which the caller tells apart) stops the loop; the ledger and the committed tasks stay (REQ-026 AC7).
      state.Step("Stopped: the run's time is up");
      var patch = Directory.Exists(loop) ? await CumulativePatchAsync(loop, request.Workspace.BaseCommit, CancellationToken.None) : "";
      return state.Result(ExecutionStatus.TimedOut, patch, $"The task loop for {manifest.TicketKey} stopped after the run's timeout of {manifest.Budget.Timeout}.", Elapsed(started));
    }
  }

  private async Task<ExecutionResult> LoopAsync(TaskLoopRequest request, TaskLoopSettings settings, LoopState state, string loop, DateTimeOffset started, CancellationToken ct)
  {
    var manifest = request.Bundle.Manifest;
    var plan = await planner.PlanAsync(
      new TaskPlanRequest(request.Documents.Planner, manifest.TicketKey, request.Bundle.Task, request.Spec, request.Bundle.ImpactFiles, settings.MaxTasks), ct);
    state.AddTokens(PlannerSource, plan.Tokens);
    if (PlanProblem(plan, settings) is { } problem)
    {
      state.Step("Plan: blocked");
      state.Questions.AddRange(plan.OpenQuestions.Count > 0 ? plan.OpenQuestions : [problem]);
      return state.Result(ExecutionStatus.Blocked, "", $"The task plan for {manifest.TicketKey} is blocked: {problem}", Elapsed(started));
    }

    state.Step(TaskLoopRules.PlanLine(plan));
    foreach (var task in plan.Tasks)
    {
      state.Step($"Task {task.Number}: {task.Title}", ledger: false);
    }

    var root = Path.GetDirectoryName(loop)!;
    await CreateLoopRepositoryAsync(request.Workspace, loop, ct);
    async Task<ExecutionResult> OverBudget(string when) =>
      state.Result(ExecutionStatus.BudgetExceeded, await CumulativePatchAsync(loop, request.Workspace.BaseCommit, ct), $"The task loop used up the run's budget {when}.", Elapsed(started));

    if (state.OverBudget)
    {
      return await OverBudget("in the plan");
    }

    foreach (var task in plan.Tasks)
    {
      var taskBase = await HeadAsync(loop, ct);
      var open = (IReadOnlyList<TaskFinding>)[];
      TaskReview? review = null;
      for (var round = 0; round <= settings.MaxFixRounds; round++)
      {
        // Each session gets only what is left of the run's budget (REQ-026 AC9).
        var budgeted = request.Bundle with { Manifest = manifest with { Budget = state.Remaining() } };
        var directory = Path.Combine(root, $"task-{task.Number}-round-{round}");
        var bundle = TaskBundles.Write(Path.Combine(root, "bundles", $"task-{task.Number}-round-{round}"), budgeted, task, plan.Tasks.Count, round, open, request.Documents, request.RunType);
        var head = await HeadAsync(loop, ct);
        var execution = await request.Executor.ExecuteAsync(bundle, request.Workspace with { Path = directory, BaseCommit = head, SourceRepository = loop }, ct);
        state.Add(task.Number, execution);
        if (execution.Status != ExecutionStatus.Succeeded)
        {
          state.Step($"Task {task.Number}: stopped in round {round}: {execution.Status}");
          var patch = await CumulativePatchAsync(loop, request.Workspace.BaseCommit, ct);
          return state.Result(execution.Status, patch, $"Task {task.Number} of {plan.Tasks.Count} stopped ({execution.Status}): {execution.Report.Summary}", Elapsed(started));
        }

        if (!await CommitAsync(loop, root, task, round, execution.Patch, ct))
        {
          state.Step($"Task {task.Number}: the patch of round {round} does not apply");
          var patch = await CumulativePatchAsync(loop, request.Workspace.BaseCommit, ct);
          return state.Result(ExecutionStatus.Failed, patch, $"The patch of task {task.Number}, round {round}, does not apply to the loop's checkout.", Elapsed(started));
        }

        state.Step(execution.Patch.Trim().Length == 0 ? TaskLoopRules.NoChangeLine(task.Number, round) : TaskLoopRules.ImplementedLine(task.Number, round));
        if (state.OverBudget)
        {
          return await OverBudget($"in task {task.Number}");
        }

        var diff = await ProcessRunner.GitOutputAsync(loop, ct, "diff", taskBase, "HEAD");
        review = await reviewer.ReviewAsync(new TaskReviewRequest(request.Documents.Reviewer, task, request.Spec, request.AcceptanceCriteria, diff, open), ct);
        state.AddTokens(ReviewSource, review.Tokens);
        state.Step(round == 0 ? TaskLoopRules.ReviewLine(task.Number, review) : TaskLoopRules.FixRoundLine(task.Number, round, settings.MaxFixRounds, open, review));
        if (state.OverBudget)
        {
          return await OverBudget($"in task {task.Number}");
        }

        if (!TaskLoopRules.NeedsFix(review))
        {
          break;
        }

        open = OpenPoints(review);
      }

      foreach (var minor in review!.Findings.Where(f => f.Severity == TaskFindingSeverity.Minor))
      {
        state.Step(TaskLoopRules.DeferredLine(task.Number, minor));
      }

      switch (TaskLoopRules.Outcome(review))
      {
        case TaskOutcome.Failed:
          state.Questions.Add(TaskLoopRules.FailedQuestion(task.Number, settings.MaxFixRounds, review));
          state.Step($"Task {task.Number}: failed at the cap");
          return state.Result(ExecutionStatus.Failed, await CumulativePatchAsync(loop, request.Workspace.BaseCommit, ct), $"Task {task.Number} of {plan.Tasks.Count} did not pass its review.", Elapsed(started));
        case TaskOutcome.Parked:
          var parked = TaskLoopRules.Blocking(review);
          state.Questions.AddRange(parked.Select(f => TaskLoopRules.ParkedQuestion(task.Number, f)));
          state.Step(TaskLoopRules.CompleteLine(task.Number, parked.Count));
          break;
        default:
          state.Step(TaskLoopRules.CompleteLine(task.Number, 0));
          break;
      }
    }

    var final = await CumulativePatchAsync(loop, request.Workspace.BaseCommit, ct);
    var status = final.Length == 0 ? ExecutionStatus.Failed : ExecutionStatus.Succeeded;
    var summary = final.Length == 0
      ? $"The task loop for {manifest.TicketKey} ended without a change."
      : $"Implemented {manifest.TicketKey} in {plan.Tasks.Count} task{(plan.Tasks.Count == 1 ? "" : "s")}, each reviewed before the next (task loop).";
    return state.Result(status, final, summary, Elapsed(started));
  }

  private static string? PlanProblem(TaskPlan plan, TaskLoopSettings settings) =>
    plan.OpenQuestions.Count > 0 ? "the planner has open questions"
    : plan.Tasks.Count == 0 ? "the planner returned no task; the spec may not say what to build"
    : plan.Tasks.Count > settings.MaxTasks ? $"the plan has {plan.Tasks.Count} tasks and the run type allows {settings.MaxTasks}; split the ticket"
    : null;

  // The fix round addresses every blocking finding; a bare "not compliant" verdict becomes one point to address.
  private static IReadOnlyList<TaskFinding> OpenPoints(TaskReview review)
  {
    var blocking = TaskLoopRules.Blocking(review);
    return blocking.Count > 0 || review.SpecCompliant
      ? blocking
      : [new TaskFinding(TaskFindingSeverity.Important, "(task)", null, "The reviewer found the task not spec compliant; compare it with the brief and the spec.")];
  }

  private TimeSpan Elapsed(DateTimeOffset started) => time.GetUtcNow() - started;

  private static async Task CreateLoopRepositoryAsync(WorkspaceInfo workspace, string loop, CancellationToken ct)
  {
    if (string.IsNullOrWhiteSpace(workspace.SourceRepository))
    {
      throw new InvalidOperationException("The workspace has no source repository to clone from");
    }

    Directory.CreateDirectory(Path.GetDirectoryName(loop)!);
    await ProcessRunner.GitAsync(Path.GetDirectoryName(loop)!, ct, "clone", "--quiet", "--no-hardlinks", "--", workspace.SourceRepository, loop);
    await ProcessRunner.GitAsync(loop, ct, "checkout", "--quiet", "-B", LoopBranch, workspace.BaseCommit);
  }

  private static async Task<string> HeadAsync(string loop, CancellationToken ct) =>
    (await ProcessRunner.GitOutputAsync(loop, ct, "rev-parse", "HEAD")).Trim();

  /// <returns><c>false</c> when the patch does not apply; a patch that changes nothing commits nothing.</returns>
  private static async Task<bool> CommitAsync(string loop, string root, PlannedTask task, int round, string patch, CancellationToken ct)
  {
    if (patch.Trim().Length == 0)
    {
      return true;
    }

    var file = Path.Combine(root, "patches", $"task-{task.Number}-round-{round}.diff");
    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
    await File.WriteAllTextAsync(file, patch.EndsWith('\n') ? patch : patch + "\n", ct);
    var apply = await ProcessRunner.RunAsync(loop, "git", ["apply", "--index", "--whitespace=nowarn", file], TimeSpan.FromMinutes(2), ct);
    if (apply.ExitCode != 0)
    {
      return false;
    }

    // A patch can apply and still stage nothing, e.g. a line removed and added again; git commit would refuse.
    var staged = await ProcessRunner.RunAsync(loop, "git", ["diff", "--cached", "--quiet"], TimeSpan.FromMinutes(1), ct);
    if (staged.ExitCode == 0)
    {
      return true;
    }

    await ProcessRunner.GitAsync(loop, ct, "-c", "user.name=factory", "-c", "user.email=factory@localhost", "commit", "--quiet", "--no-verify", "-m", $"Task {task.Number}, round {round}");
    return true;
  }

  private static async Task<string> CumulativePatchAsync(string loop, string baseCommit, CancellationToken ct) =>
    await ProcessRunner.GitOutputAsync(loop, ct, "diff", "--binary", baseCommit, "HEAD");

  /// <summary>Ledger, questions, tokens, premium requests, trajectory and the last tests of one loop.</summary>
  private sealed class LoopState(RunManifest manifest)
  {
    private readonly List<string> _steps = [];
    private readonly List<string> _trajectory = [];
    private readonly Dictionary<string, long> _tokens = new(StringComparer.Ordinal);
    private double _premiumRequests;
    private TestResults _tests = new(manifest.TestCommand, 0, 0, 0, "Not run");

    public List<string> Questions { get; } = [];

    private RunBudget Budget => manifest.Budget;

    /// <summary>A limit is reached: the next session would have nothing left.</summary>
    public bool OverBudget =>
      Budget.MaxTokens is { } maxTokens && _tokens.Values.Sum() >= maxTokens
      || Budget.MaxPremiumRequests is { } maxRequests && _premiumRequests >= maxRequests;

    /// <summary>The run's budget minus what the loop used so far; the timeout stays, the run's timer covers the loop.</summary>
    public RunBudget Remaining() => Budget with
    {
      MaxTokens = Budget.MaxTokens is { } maxTokens ? (int)Math.Max(1, maxTokens - _tokens.Values.Sum()) : null,
      MaxPremiumRequests = Budget.MaxPremiumRequests is { } maxRequests ? (int)Math.Max(1, Math.Floor(maxRequests - _premiumRequests)) : null,
    };

    public void Step(string line, bool ledger = true)
    {
      if (ledger)
      {
        _steps.Add(line);
      }

      _trajectory.Add(JsonSerializer.Serialize(new { seq = _trajectory.Count + 1, run = manifest.RunId, source = "task-loop", step = line }));
    }

    public void AddTokens(string source, long tokens) => _tokens[source] = _tokens.GetValueOrDefault(source) + tokens;

    public void Add(int task, ExecutionResult execution)
    {
      foreach (var usage in execution.TokenUsage)
      {
        AddTokens(usage.Source, usage.Tokens);
      }

      _premiumRequests += execution.PremiumRequests;
      _trajectory.AddRange(execution.Trajectory);
      Questions.AddRange(execution.Report.OpenQuestions.Select(q => $"Task {task}: {q}"));
      _tests = execution.Tests;
    }

    public ExecutionResult Result(ExecutionStatus status, string patch, string summary, TimeSpan duration) => new(
      status,
      patch,
      _tests,
      new RunReport(summary, Questions.ToList(), _steps.ToList()),
      _tokens.Select(t => new TokenUsage { Source = t.Key, Tokens = t.Value }).ToList(),
      _trajectory.ToList(),
      duration,
      _premiumRequests);
  }
}
