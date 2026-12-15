using Factory.Core.Configuration;
using Factory.Core.Domain;

namespace Factory.Core.Planning;

/// <summary>
/// What the planning agent may know (REQ-034 AC1): the ticket, the approved spec, its rules
/// (name and EARS sentence, REQ-038) and the visible feature files. Research finds the files itself (ADR-0048). Deliberately no <see cref="Domain.Refinement"/>:
/// the agent never sees a hidden scenario.
/// </summary>
/// <param name="Instructions">The step's prompt from <c>factory/planning/</c>: <c>research.md</c>, <c>plan.md</c> or <c>split.md</c>.</param>
/// <param name="Features">The visible feature files, each after its <c>features/&lt;name&gt;:</c> line; empty for older refinements.</param>
/// <param name="AcceptanceFiles">The paths the factory writes and the patch guard protects as grading the run (REQ-qj87
/// AC9, AC24): files, or folders ending in <c>/</c>. No task may change them; empty without hidden scenarios.</param>
/// <param name="Tools">The tools the step's session may use, from <c>factory/planning-tools.yaml</c> (REQ-034 AC17, ADR-zw5m);
/// <c>null</c> reads only (<see cref="PlanningToolsConfig.Default"/>).</param>
/// <param name="Decisions">The open questions a person answered on the draft (REQ-034 AC7), for "Write plan again":
/// the agent plans with the answers and does not ask again. Empty for a first write.</param>
public sealed record PlanningPrompt(
  Ticket Ticket,
  string Spec,
  IReadOnlyList<string> Rules,
  string Instructions,
  string Features = "",
  IReadOnlyList<string>? AcceptanceFiles = null,
  PlanningToolsConfig? Tools = null,
  IReadOnlyList<PlanDecision>? Decisions = null);

/// <summary>The plan the agent proposes; a person edits and approves it.</summary>
public sealed record PlanProposal(
  IReadOnlyList<PlanTask> Tasks,
  string Risks,
  string Rollback,
  string OutOfScope,
  IReadOnlyList<string> OpenQuestions);

/// <summary>
/// Extension point: the planning agent of Station 2 (REQ-034, ADR-0040). Each call is one
/// fresh session, so research, plan and split do not share a long context. Implementations:
/// the demo agent with fixed plans, and the Copilot agent, which may read the repository and run the
/// commands <see cref="PlanningPrompt.Tools"/> allows, and has no network or write tools.
/// </summary>
public interface IPlanningAgent
{
  /// <summary>Researches the code for the spec; returns the findings as Markdown (files, patterns, risks).</summary>
  Task<string> ResearchAsync(PlanningPrompt prompt, CancellationToken ct = default);

  /// <summary>Writes a plan from the spec and the research findings.</summary>
  Task<PlanProposal> PlanAsync(PlanningPrompt prompt, string research, CancellationToken ct = default);

  /// <summary>Splits one task into smaller tasks that keep its rules and its check.</summary>
  Task<IReadOnlyList<PlanTask>> SplitAsync(PlanningPrompt prompt, PlanTask task, CancellationToken ct = default);
}
