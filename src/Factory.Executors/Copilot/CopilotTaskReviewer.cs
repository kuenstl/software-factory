using System.Text.Json;
using Factory.Core.Configuration;
using Factory.Core.TaskLoop;

namespace Factory.Executors.Copilot;

/// <summary>
/// The task loop's reviewer backed by a fresh Copilot session with no tools (REQ-017 AC4, AC5).
/// It gets the brief, the spec, the acceptance criteria, the task's diff and the findings of the
/// last round, all delimited (QUAL-004), and never the implementer's report. A missing or
/// unreadable answer counts as "not spec compliant", so an unreviewed task never passes.
/// </summary>
/// <remarks>UNVERIFIED: needs a Copilot login; checked by hand like the executor (docs/copilot-executor.md).</remarks>
public sealed class CopilotTaskReviewer(IAgentRuntime runtime, CopilotSdkOptions options, string workingDirectory) : ITaskReviewer
{
  public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

  public async Task<TaskReview> ReviewAsync(TaskReviewRequest request, CancellationToken ct = default)
  {
    var answer = await NoToolsSession.RunAsync(runtime, workingDirectory, Prompt(request), options.ReviewSecondPassModel ?? options.Model, Timeout, ct);
    return Parse(answer.Message, answer.Tokens);
  }

  internal static string Prompt(TaskReviewRequest request)
  {
    var previous = request.PreviousFindings.Count == 0 ? "None: this is the first review of the task." : string.Join('\n', request.PreviousFindings.Select(f => "- " + f));
    return $$"""
      {{request.Instructions}}

      Answer with exactly one JSON object and nothing else:
      {"specCompliant": true|false, "findings": [{"severity": "critical|important|minor", "file": "<path>", "line": <line in the new file or null>, "text": "<what is wrong and how to fix it>"}]}
      List only findings that are still open in the diff below. Report no finding you cannot justify from the data.

      Task {{request.Task.Number}}:
      {{UntrustedData.Wrap("task title", request.Task.Title)}}
      {{UntrustedData.Wrap("task brief", request.Task.Brief)}}

      {{UntrustedData.Wrap("spec", request.Spec)}}

      {{UntrustedData.Wrap("acceptance criteria", string.Join('\n', request.AcceptanceCriteria))}}

      {{UntrustedData.Wrap("findings of the last round", previous)}}

      {{UntrustedData.Wrap("task diff", request.Diff)}}
      """;
  }

  internal static TaskReview Parse(string? message, long tokens)
  {
    var unreadable = new TaskReview(false, [new TaskFinding(TaskFindingSeverity.Important, "(review)", null, "The reviewer gave no readable answer.")], tokens);
    if (Json.Object(message) is not { } root)
    {
      return unreadable;
    }

    using (root)
    {
      if (!root.RootElement.TryGetProperty("specCompliant", out var verdict) || verdict.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
      {
        return unreadable;
      }

      var findings = new List<TaskFinding>();
      foreach (var f in Json.Array(root.RootElement, "findings").Where(f => f.ValueKind == JsonValueKind.Object))
      {
        var text = Json.Text(f, "text")?.Trim();
        var severity = Json.Text(f, "severity") is { } s && !int.TryParse(s, out _) && Enum.TryParse<TaskFindingSeverity>(s, true, out var parsed) && Enum.IsDefined(parsed) ? parsed : (TaskFindingSeverity?)null;
        if (string.IsNullOrEmpty(text) || severity is null)
        {
          continue;
        }

        int? line = f.TryGetProperty("line", out var l) && l.ValueKind == JsonValueKind.Number && l.TryGetInt32(out var n) && n > 0 ? n : null;
        findings.Add(new TaskFinding(severity.Value, Json.Text(f, "file")?.Trim() is { Length: > 0 } file ? file : "(task)", line, text));
      }

      return new TaskReview(verdict.ValueKind == JsonValueKind.True, findings, tokens);
    }
  }
}
