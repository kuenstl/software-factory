using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Factory.Core.Domain;
using Factory.Core.Outbound;

namespace Factory.Core.Evidence;

/// <summary>One file of an evidence bundle, by its path in the zip.</summary>
/// <param name="Untrusted">Whether it holds text an agent, a ticket or a repository wrote (QUAL-004).</param>
public sealed record EvidenceFile(string Path, byte[] Content, bool Untrusted = false);

/// <summary>A file the run did not produce, with the reason (REQ-j3p3 AC3).</summary>
public sealed record MissingEvidence(string Path, string Reason);

/// <summary>Everything the factory knows about a run when it ends, as the evidence bundle takes it (REQ-j3p3 AC1).</summary>
/// <param name="Repository">The repository as the audit log names it, e.g. <c>ACME/thermostat</c>.</param>
/// <param name="ContextBundleZip">The bytes of the run's context bundle zip; <c>null</c> when the run has none.</param>
/// <param name="ContextBundleSha256">The SHA-256 recorded when the context bundle was built.</param>
/// <param name="Trajectory">The trajectory file's bytes; <c>null</c> when the run has none.</param>
/// <param name="Audit">The audit log up to now, in any order; <see cref="EvidenceContents.AuditOf"/> picks the run's entries.</param>
public sealed record EvidenceInput(
  Run Run,
  RunResult? Result,
  string Repository,
  string FactoryVersion,
  DateTimeOffset WrittenAt,
  byte[]? ContextBundleZip,
  string? ContextBundleSha256,
  byte[]? Trajectory,
  IReadOnlyList<AuditEntry> Audit);

/// <summary>The files of an evidence bundle and what <c>manifest.json</c> says about the run (REQ-j3p3 AC1, AC3).</summary>
public sealed record EvidenceContents(IReadOnlyList<EvidenceFile> Files, IReadOnlyList<MissingEvidence> Missing, EvidenceRun Run)
{
  public const string Manifest = "manifest.json";

  internal static readonly JsonSerializerOptions Json = new()
  {
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    Converters = { new JsonStringEnumConverter() },
  };

  private static readonly JsonSerializerOptions Line = new(Json) { WriteIndented = false };

  /// <summary>The outbound writes of <see cref="OutboundWriter"/>, failed ones included.</summary>
  private static readonly string[] OutboundActions =
  [
    OutboundWriter.JiraComment, OutboundWriter.JiraSubTask, OutboundWriter.JiraIssue, OutboundWriter.JiraTransition,
    OutboundWriter.BranchPush, OutboundWriter.PullRequest, OutboundWriter.PullRequestComment,
  ];

  /// <summary>Builds the files of a run's evidence bundle; the manifest is added when it is stored.</summary>
  public static EvidenceContents Of(EvidenceInput input)
  {
    var run = input.Run;
    var result = input.Result;
    var files = new List<EvidenceFile>();
    var missing = new List<MissingEvidence>();

    if (input.ContextBundleZip is { } bundle)
    {
      files.Add(new($"context/run-{run.Id}.zip", bundle));
      files.Add(new($"context/run-{run.Id}.zip.sha256", Utf8((input.ContextBundleSha256 ?? "") + "\n")));
    }
    else
    {
      missing.Add(new($"context/run-{run.Id}.zip", "The run ended before its context bundle was built."));
    }

    if (result is null)
    {
      missing.Add(new("result/", "The run ended without a result."));
    }
    else
    {
      AddResult(files, missing, result);
      files.Add(new("verification/verification.json", Utf8(JsonSerializer.Serialize(Verification(result), Json))));
      if (result.CriticRounds.Count > 0 || result.Escalations.Count > 0)
      {
        // The critics' findings and the agent's notes are untrusted text, so they are a file of their own (REQ-j3p3 AC1).
        files.Add(new("verification/critic-rounds.json", Utf8(JsonSerializer.Serialize(Critics(result), Json)), Untrusted: true));
      }
      if (result.TestOutput.Length > 0)
      {
        files.Add(new("verification/test-output.txt", Utf8(result.TestOutput), Untrusted: true));
      }
      else
      {
        missing.Add(new("verification/test-output.txt", result.Verified ? "The test command wrote no output." : "Verification did not run."));
      }
    }

    if (input.Trajectory is { Length: > 0 } trajectory)
    {
      files.Add(new("result/trajectory.jsonl", trajectory, Untrusted: true));
    }
    else
    {
      missing.Add(new("result/trajectory.jsonl", "The executor recorded no trajectory."));
    }

    var audit = AuditOf(input.Audit, run, result, input.Repository);
    files.Add(new("audit.jsonl", Utf8(string.Concat(audit.Select(e => JsonSerializer.Serialize(AuditLine.Of(e), Line) + "\n")))));
    files.Add(new("outbound.json", Utf8(JsonSerializer.Serialize(Outbound(result, audit), Json))));

    var described = new EvidenceRun(
      run.Id, run.TicketKey, run.RunType, run.Executor, run.PromptVersion, run.Status, run.FactoryConfigCommit, input.FactoryVersion, input.WrittenAt);
    return new(files, missing, described);
  }

  /// <summary>
  /// The audit entries of a run (REQ-j3p3 AC1, ADR-gs3c): those about the run, its ticket, its branch or its pull request,
  /// oldest first.
  /// </summary>
  public static IReadOnlyList<AuditEntry> AuditOf(IEnumerable<AuditEntry> entries, Run run, RunResult? result, string repository)
  {
    var targets = TargetsOf(run, result, repository);
    return entries.Where(e => targets.Contains(e.Target)).OrderBy(e => e.Id).ToList();
  }

  /// <summary>The audit targets of a run's entries: <c>run &lt;id&gt;</c>, its ticket key, its branch and its pull request.</summary>
  public static IReadOnlySet<string> TargetsOf(Run run, RunResult? result, string repository)
  {
    var targets = new HashSet<string>(StringComparer.Ordinal) { $"run {run.Id}", run.TicketKey };
    if (result?.Branch is { Length: > 0 } branch)
    {
      targets.Add($"{repository} {branch}");
    }

    if (result?.PullRequestId is { } pullRequest)
    {
      targets.Add($"{repository} #{pullRequest}");
    }

    return targets;
  }

  private static void AddResult(List<EvidenceFile> files, List<MissingEvidence> missing, RunResult result)
  {
    if (result.Patch.Length > 0)
    {
      files.Add(new("result/patch.diff", Utf8(result.Patch), Untrusted: true));
    }
    else
    {
      missing.Add(new("result/patch.diff", "The run produced no patch."));
    }

    files.Add(new("result/run-report.md", Utf8(RunReport(result)), Untrusted: true));
    var usage = new { model = result.Model, tokens = result.TokenUsage.Select(t => new { source = t.Source, tokens = t.Tokens }) };
    files.Add(new("result/usage.json", Utf8(JsonSerializer.Serialize(usage, Json))));
  }

  /// <summary>The run report as the agent wrote it: summary, steps, open questions and change notes (REQ-4gb8).</summary>
  private static string RunReport(RunResult result)
  {
    var text = new StringBuilder();
    text.Append("# Run report\n\n").Append(result.Summary.Trim()).Append('\n');
    Section(text, "Steps taken", result.StepsTaken);
    Section(text, "Open questions", result.OpenQuestions);
    Section(text, "Changes", result.ChangeNotes.Select(n => $"`{n.Path}`: {n.Why}"));
    return text.ToString();
  }

  private static void Section(StringBuilder text, string heading, IEnumerable<string> items)
  {
    var list = items.ToList();
    if (list.Count == 0)
    {
      return;
    }

    text.Append("\n## ").Append(heading).Append("\n\n");
    foreach (var item in list)
    {
      text.Append("- ").Append(item.ReplaceLineEndings(" ")).Append('\n');
    }
  }

  /// <summary>How the factory checked the run, as the run page shows it (REQ-j3p3 AC1, AC5): names and counts, no scenario text.</summary>
  private static object Verification(RunResult result) => new
  {
    status = result.Status,
    verified = result.Verified,
    baseCommit = result.BaseCommit,
    testCommand = result.TestCommand,
    tests = new { passed = result.TestsPassed, failed = result.TestsFailed },
    executorTests = new { passed = result.ExecutorTestsPassed, failed = result.ExecutorTestsFailed },
    hiddenScenarios = new
    {
      passed = result.ScenariosPassed,
      total = result.ScenariosTotal,
      reproducing = result.ScenariosReproducing,
      kept = result.ScenariosKept,
      failures = result.ScenarioFailures,
    },
    baseTestsPassed = result.BaseTestsPassed,
    mutation = new
    {
      killed = result.MutantsKilled,
      counted = result.MutantsCounted,
      score = result.MutationScore,
      flag = result.MutationFlag,
      summary = result.MutationSummary,
    },
    patchGuard = result.GuardFindings,
    unplannedFiles = result.UnplannedFiles,
    failureCategory = result.FailureCategory,
    durationSeconds = result.Duration.TotalSeconds,
  };

  /// <summary>The critic rounds before the pull request and what they left to a person (REQ-mj26 AC10).</summary>
  private static object Critics(RunResult result) => new
  {
    rounds = result.CriticRounds.OrderBy(r => r.Round).Select(r => new
    {
      round = r.Round,
      kept = r.Kept,
      sentToFix = r.SentToFix,
      outcome = r.Outcome,
      agentNotes = r.AgentNotes.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
    }),
    escalations = result.Escalations.Select(e => new { file = e.FilePath, line = e.Line, category = e.Category, finding = e.Finding, why = e.Why }),
  };

  private static object Outbound(RunResult? result, IReadOnlyList<AuditEntry> audit) => new
  {
    branch = result?.Branch,
    pullRequestId = result?.PullRequestId,
    writes = audit
      .Where(e => OutboundActions.Any(a => e.Action == a || e.Action == a + ".failed"))
      .Select(AuditLine.Of),
  };

  private static byte[] Utf8(string text) => new UTF8Encoding(false).GetBytes(text);

  private sealed record AuditLine(long Id, DateTimeOffset At, string Actor, string Action, string Target, string Details)
  {
    public static AuditLine Of(AuditEntry e) => new(e.Id, e.At, e.Actor, e.Action, e.Target, e.Details);
  }
}

/// <summary>The run an evidence bundle is about, as <c>manifest.json</c> names it (REQ-j3p3 AC1).</summary>
public sealed record EvidenceRun(
  int RunId,
  string TicketKey,
  string RunType,
  string Executor,
  string PromptVersion,
  RunStatus Status,
  string? FactoryConfigCommit,
  string FactoryVersion,
  DateTimeOffset WrittenAt);
