using System.Text.Json;
using Factory.Core.Configuration;
using Factory.Core.TaskLoop;

namespace Factory.Executors.Copilot;

/// <summary>
/// The task loop's planner backed by a fresh Copilot session with no tools (REQ-026 AC2).
/// Ticket, spec and impact files reach the prompt only as delimited data (QUAL-004); the
/// answer is untrusted and read field by field.
/// </summary>
/// <remarks>UNVERIFIED: needs a Copilot login; checked by hand like the executor (docs/copilot-executor.md).</remarks>
public sealed class CopilotTaskPlanner(IAgentRuntime runtime, CopilotSdkOptions options, string workingDirectory) : ITaskPlanner
{
  public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

  public async Task<TaskPlan> PlanAsync(TaskPlanRequest request, CancellationToken ct = default)
  {
    var answer = await NoToolsSession.RunAsync(runtime, workingDirectory, Prompt(request), options.Model, Timeout, ct);
    return Parse(answer.Message, answer.Tokens);
  }

  internal static string Prompt(TaskPlanRequest request) => $$"""
    {{request.Instructions}}

    Plan at most {{request.MaxTasks}} tasks for ticket {{request.TicketKey}}.
    Answer with exactly one JSON object and nothing else:
    {"tasks": [{"title": "<short name>", "brief": "<what to build and which tests prove it>", "files": ["<repository path>"]}], "openQuestions": ["<question>"]}
    Leave "tasks" empty and ask in "openQuestions" when the spec does not say enough.

    {{request.Task}}

    {{UntrustedData.Wrap("spec", request.Spec)}}

    {{UntrustedData.Wrap("impact files", string.Join('\n', request.ImpactFiles))}}
    """;

  internal static TaskPlan Parse(string? message, long tokens)
  {
    if (Json.Object(message) is not { } root)
    {
      return new TaskPlan([], ["The planner gave no readable plan."], tokens);
    }

    using (root)
    {
      var tasks = new List<PlannedTask>();
      foreach (var task in Json.Array(root.RootElement, "tasks").Where(t => t.ValueKind == JsonValueKind.Object))
      {
        var title = Json.Text(task, "title")?.Trim();
        var brief = Json.Text(task, "brief")?.Trim();
        if (!string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(brief))
        {
          tasks.Add(new PlannedTask(tasks.Count + 1, title, brief, Json.Strings(task, "files").Select(f => f.Trim()).Where(f => f.Length > 0).ToList()));
        }
      }

      var questions = Json.Strings(root.RootElement, "openQuestions").Select(q => q.Trim()).Where(q => q.Length > 0).ToList();
      return new TaskPlan(tasks, questions, tokens);
    }
  }
}
